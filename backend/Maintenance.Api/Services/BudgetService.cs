using System.Text.Json;
using Maintenance.Api.DTOs;
using Maintenance.Api.Infrastructure;
using Maintenance.Api.Integration;
using Maintenance.Api.Models;

namespace Maintenance.Api.Services;

/// <summary>Estimated vs actual cost (BUD-05).</summary>
/// <param name="InterventionId">Intervention.</param>
/// <param name="EstimatedTotal">Estimated total, when an estimate exists.</param>
/// <param name="ActualCost">Actual cost, when recorded (MNT-08).</param>
/// <param name="Difference">Actual minus estimated, when both exist.</param>
/// <param name="DifferencePercent">Difference as a percentage of the estimate.</param>
/// <param name="Available">True when both amounts exist.</param>
/// <param name="Message">Explanation when the comparison is unavailable.</param>
public record CostComparison(
    int InterventionId,
    decimal? EstimatedTotal,
    decimal? ActualCost,
    decimal? Difference,
    decimal? DifferencePercent,
    bool Available,
    string? Message);

/// <summary>
/// Manages cost estimates, funding requests, budget decisions, and cost comparisons.
/// BUD-04 is enforced through <see cref="BudgetPolicy"/>.
/// </summary>
public class BudgetService
{
    private const string Operation = "BudgetRequest";

    private readonly InterventionService _interventions;
    private readonly ExchangeService _exchanges;
    private readonly AuditService _audit;
    private readonly FinanceBudgetClient? _finance;

    /// <summary>Creates the service and listens for successful funding request exchanges.</summary>
    /// <param name="interventions">Intervention storage and updates.</param>
    /// <param name="exchanges">Exchange log and retries (TEC-04).</param>
    /// <param name="audit">Audit history (TEC-05).</param>
    /// <param name="finance">Live Finance client when configured.</param>
    public BudgetService(
        InterventionService interventions,
        ExchangeService exchanges,
        AuditService audit,
        FinanceBudgetClient? finance = null)
    {
        _interventions = interventions;
        _exchanges = exchanges;
        _audit = audit;
        _finance = finance;
        _exchanges.Succeeded += OnExchangeSucceeded;
    }

    /// <summary>Enters or replaces the cost estimate (BUD-01).</summary>
    public ServiceOutcome<Intervention> Estimate(int id, CostEstimateDto request, string actor)
    {
        if (request is null)
            return ServiceOutcome<Intervention>.Fail(
                OutcomeKind.Invalid, "Request body is required.");

        var errors = new List<string>();

        if (request.RepairCost < 0)
            errors.Add("Repair cost cannot be negative.");
        if (request.MaterialCost < 0)
            errors.Add("Material cost cannot be negative.");
        if (request.EquipmentCost < 0)
            errors.Add("Equipment cost cannot be negative.");
        if (request.RepairCost + request.MaterialCost + request.EquipmentCost <= 0)
            errors.Add("The estimate total must be greater than zero.");

        if (errors.Count > 0)
            return ServiceOutcome<Intervention>.Fail(OutcomeKind.Invalid, errors);

        var intervention = _interventions.GetById(id);
        if (intervention is null)
            return ServiceOutcome<Intervention>.Fail(
                OutcomeKind.NotFound, "Intervention not found.");

        if (intervention.BudgetStatus is BudgetRules.Pending or BudgetRules.Approved)
            return ServiceOutcome<Intervention>.Fail(
                OutcomeKind.Conflict,
                $"The estimate cannot be changed while the budget status is {intervention.BudgetStatus}.");

        var estimate = new CostEstimate
        {
            RepairCost = request.RepairCost,
            MaterialCost = request.MaterialCost,
            EquipmentCost = request.EquipmentCost,
            EstimatedBy = actor,
            EstimatedAt = DateTime.UtcNow
        };

        _interventions.Update(id, i => i.CostEstimate = estimate);
        _audit.Record("Intervention", id, AuditActions.CostEstimated, actor,
            $"Repair {estimate.RepairCost:0.00} + material {estimate.MaterialCost:0.00} " +
            $"+ equipment {estimate.EquipmentCost:0.00} = {estimate.Total:0.00}");

        return ServiceOutcome<Intervention>.Ok(_interventions.GetById(id)!);
    }

    /// <summary>Submits the estimate through the exchange log and stores the Budget reference (BUD-02).</summary>
    public ServiceOutcome<Intervention> Submit(int id, string actor)
    {
        var intervention = _interventions.GetById(id);
        if (intervention is null)
            return ServiceOutcome<Intervention>.Fail(
                OutcomeKind.NotFound, "Intervention not found.");

        var estimate = intervention.CostEstimate;
        if (estimate is null)
            return ServiceOutcome<Intervention>.Fail(
                OutcomeKind.Invalid, "Enter a cost estimate before submitting it to Budget.");

        if (intervention.BudgetStatus == BudgetRules.Approved)
            return ServiceOutcome<Intervention>.Fail(
                OutcomeKind.Conflict, "The budget is already approved.");

        if (intervention.BudgetStatus == BudgetRules.Rejected
            && intervention.BudgetDecision is not null
            && estimate.EstimatedAt <= intervention.BudgetDecision.ReceivedAt)
            return ServiceOutcome<Intervention>.Fail(
                OutcomeKind.Conflict,
                "The previous estimate was rejected. Enter a revised estimate before submitting again.");

        var payload = JsonSerializer.Serialize(new
        {
            interventionId = id,
            description = intervention.Description,
            costBreakdown = new
            {
                repair = estimate.RepairCost,
                material = estimate.MaterialCost,
                equipment = estimate.EquipmentCost
            },
            total = estimate.Total,
            urgent = intervention.Priority == "Critical",
            requestedBy = actor
        });

        var key = $"budget-request:{id}:{estimate.EstimatedAt:O}";
        var sent = _exchanges.Send(ExternalServiceNames.Budget, Operation, key, payload, id);

        if (!sent.Succeeded)
            return ServiceOutcome<Intervention>.Fail(
                OutcomeKind.ExternalFailure,
                $"Budget submission could not be confirmed. Exchange #{sent.Exchange.Id}: {sent.Exchange.LastError}");

        var reference = sent.Exchange.ExternalReference!;
        if (intervention.BudgetRequestReference != reference)
            ApplySubmitted(id, reference);

        if (!sent.AlreadySent)
            _audit.Record("Intervention", id, AuditActions.BudgetSubmitted, actor,
                $"Estimate {estimate.Total:0.00} submitted, reference {reference}");

        return ServiceOutcome<Intervention>.Ok(
            _interventions.GetById(id)!, duplicate: sent.AlreadySent);
    }

    /// <summary>Reads Finance's current status for a pending funding request (BUD-03).</summary>
    public async Task<ServiceOutcome<Intervention>> RefreshAsync(
        int id, CancellationToken cancellation)
    {
        var intervention = _interventions.GetById(id);
        if (intervention is null)
            return ServiceOutcome<Intervention>.Fail(
                OutcomeKind.NotFound, "Intervention not found.");

        if (intervention.BudgetStatus != BudgetRules.Pending)
            return ServiceOutcome<Intervention>.Ok(intervention);

        var reference = intervention.BudgetRequestReference;
        if (_finance is null || !Guid.TryParse(reference, out var requestId))
            return ServiceOutcome<Intervention>.Fail(
                OutcomeKind.Conflict, "This intervention has no live Finance request to refresh.");

        try
        {
            var remote = await _finance.FindAsync(requestId, cancellation);

            if (remote is null)
                return ServiceOutcome<Intervention>.Fail(
                    OutcomeKind.ExternalFailure, "Finance could not find this funding request.");

            if (remote.Status == 0)
                return ServiceOutcome<Intervention>.Ok(intervention);

            if (remote.Status is not (1 or 2))
                return ServiceOutcome<Intervention>.Fail(
                    OutcomeKind.ExternalFailure, "Finance returned an unknown funding status.");

            var decision = new BudgetDecisionDto
            {
                DecisionId = $"finance:{requestId}:{remote.Status}",
                RequestReference = reference!,
                Decision = remote.Status == 1 ? BudgetRules.Approved : BudgetRules.Rejected,
                ApprovedAmount = remote.Status == 1 ? remote.Amount : null
            };

            return ReceiveDecision(decision, ExternalServiceNames.Budget);
        }
        catch (Exception ex) when (
            ex is HttpRequestException or JsonException or NotSupportedException ||
            ex is OperationCanceledException && !cancellation.IsCancellationRequested)
        {
            return ServiceOutcome<Intervention>.Fail(
                OutcomeKind.ExternalFailure, $"Could not refresh the Finance decision: {ex.Message}");
        }
    }

    /// <summary>Records a Budget decision linked to its funding request (BUD-03).</summary>
    public ServiceOutcome<Intervention> ReceiveDecision(
        BudgetDecisionDto request, string? sourceService)
    {
        if (!string.Equals(sourceService, ExternalServiceNames.Budget,
                StringComparison.OrdinalIgnoreCase))
            return ServiceOutcome<Intervention>.Fail(
                OutcomeKind.Forbidden,
                "Only the Budget service can send budget decisions (X-Source-Service: Budget).");

        if (request is null)
            return ServiceOutcome<Intervention>.Fail(
                OutcomeKind.Invalid, "Request body is required.");

        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(request.DecisionId))
            errors.Add("Decision ID is required.");
        if (string.IsNullOrWhiteSpace(request.RequestReference))
            errors.Add("Request reference is required.");

        var decision = BudgetRules.Decisions.FirstOrDefault(d =>
            d.Equals(request.Decision?.Trim(), StringComparison.OrdinalIgnoreCase));

        if (decision is null)
            errors.Add("Decision must be Approved or Rejected.");
        if (request.ApprovedAmount is < 0)
            errors.Add("Approved amount cannot be negative.");
        if (errors.Count > 0)
            return ServiceOutcome<Intervention>.Fail(OutcomeKind.Invalid, errors);

        var reference = request.RequestReference.Trim();
        var intervention = _interventions.GetAll()
            .FirstOrDefault(i => i.BudgetRequestReference == reference);

        if (intervention is null)
            return ServiceOutcome<Intervention>.Fail(
                OutcomeKind.NotFound, $"No budget request with reference {reference}.");

        var decisionId = request.DecisionId.Trim();
        var (_, duplicate) = _exchanges.RecordInbound(
            ExternalServiceNames.Budget, "BudgetDecision", decisionId,
            JsonSerializer.Serialize(request), intervention.Id);

        if (duplicate)
            return ServiceOutcome<Intervention>.Ok(intervention, duplicate: true);

        if (intervention.BudgetStatus != BudgetRules.Pending)
            return ServiceOutcome<Intervention>.Fail(
                OutcomeKind.Conflict,
                $"Intervention {intervention.Id} is not waiting for a budget decision " +
                $"(status {intervention.BudgetStatus}).");

        _interventions.Update(intervention.Id, i =>
        {
            i.BudgetStatus = decision!;
            i.BudgetDecision = new BudgetDecision
            {
                Decision = decision!,
                ApprovedAmount = request.ApprovedAmount,
                Comments = request.Comments?.Trim(),
                DecidedBy = request.DecidedBy?.Trim(),
                DecisionId = decisionId,
                ReceivedAt = DateTime.UtcNow
            };
        });

        _audit.RecordFromService("Intervention", intervention.Id,
            AuditActions.BudgetDecisionReceived, ExternalServiceNames.Budget,
            $"{decision}{(request.ApprovedAmount is null ? "" : $" ({request.ApprovedAmount:0.00})")}" +
            $"{(string.IsNullOrWhiteSpace(request.DecidedBy) ? "" : $" by {request.DecidedBy}")}: {request.Comments}");

        return ServiceOutcome<Intervention>.Ok(_interventions.GetById(intervention.Id)!);
    }

    /// <summary>Compares estimated and actual cost (BUD-05).</summary>
    public ServiceOutcome<CostComparison> Compare(int id)
    {
        var intervention = _interventions.GetById(id);
        if (intervention is null)
            return ServiceOutcome<CostComparison>.Fail(
                OutcomeKind.NotFound, "Intervention not found.");

        var estimated = intervention.CostEstimate?.Total;
        var actual = intervention.ActualCost;

        if (estimated is null || actual is null)
        {
            var missing = estimated is null && actual is null
                ? "there is no estimate and no actual cost yet"
                : estimated is null
                    ? "there is no estimate yet"
                    : "there is no actual cost yet (it is recorded when the intervention is closed)";

            return ServiceOutcome<CostComparison>.Ok(new CostComparison(
                id, estimated, actual, null, null, false,
                $"Comparison not available: {missing}."));
        }

        var difference = actual.Value - estimated.Value;
        decimal? percent = estimated.Value == 0
            ? null
            : Math.Round(difference / estimated.Value * 100, 1);

        return ServiceOutcome<CostComparison>.Ok(new CostComparison(
            id, estimated, actual, difference, percent, true, null));
    }

    private void ApplySubmitted(int id, string reference)
    {
        _interventions.Update(id, i =>
        {
            i.BudgetStatus = BudgetRules.Pending;
            i.BudgetRequestReference = reference;
            i.BudgetDecision = null;
        });
    }

    private void OnExchangeSucceeded(ExternalExchange exchange)
    {
        // Submit handles the first send. This handler updates the intervention on retry.
        if (exchange.Operation != Operation || exchange.InterventionId is null ||
            exchange.Attempts <= 1 || string.IsNullOrWhiteSpace(exchange.ExternalReference))
            return;

        var intervention = _interventions.GetById(exchange.InterventionId.Value);
        if (intervention is null ||
            intervention.BudgetStatus is not (BudgetRules.NotSubmitted or BudgetRules.Rejected) ||
            intervention.BudgetRequestReference == exchange.ExternalReference)
            return;

        ApplySubmitted(intervention.Id, exchange.ExternalReference);
        _audit.Record("Intervention", intervention.Id, AuditActions.BudgetSubmitted,
            "exchange retry",
            $"Estimate {intervention.CostEstimate?.Total:0.00} submitted on retry " +
            $"(exchange #{exchange.Id}), reference {exchange.ExternalReference}");
    }
}