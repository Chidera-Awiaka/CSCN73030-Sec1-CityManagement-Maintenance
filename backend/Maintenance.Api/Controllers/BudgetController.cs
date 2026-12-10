using Maintenance.Api.Auth;
using Maintenance.Security;
using Microsoft.AspNetCore.Authorization;
using Maintenance.Api.DTOs;
using Maintenance.Api.Infrastructure;
using Maintenance.Api.Models;
using Maintenance.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace Maintenance.Api.Controllers;

/// <summary>
/// Budget endpoints for estimates, funding requests, decisions, and cost comparisons.
/// BUD-04 is enforced on the intervention status endpoint.
/// </summary>
[ApiController]
[Authorize(Policy = AuthSetup.MaintenanceUserPolicy)]
public class BudgetController : ControllerBase
{
    private readonly BudgetService _service;
    private readonly BudgetPolicy _policy;

    /// <summary>Creates the controller.</summary>
    /// <param name="service">Service that implements budget operations.</param>
    /// <param name="policy">Budget approval policy for starting work.</param>
    public BudgetController(BudgetService service, BudgetPolicy policy)
    {
        _service = service;
        _policy = policy;
    }

    /// <summary>Enters the cost estimate: repair, material and equipment; total calculated (BUD-01).</summary>
    /// <param name="id">Intervention ID.</param>
    /// <param name="request">Repair, material and equipment costs.</param>
    /// <returns>The HTTP result (status codes described above).</returns>
    [Authorize(Policy = nameof(MaintenancePermission.ManageInterventions))]
    [HttpPut("api/interventions/{id:int}/budget/estimate")]
    public IActionResult Estimate(int id, CostEstimateDto request)
    {
        var outcome = _service.Estimate(id, request, RequestContext.Actor(Request));
        return this.ToResult(outcome, Summary);
    }

    /// <summary>Submits the estimate to Budget; status becomes Pending (BUD-02). 502 when Budget is unavailable (retry later).</summary>
    /// <param name="id">Intervention ID.</param>
    /// <returns>The HTTP result (status codes described above).</returns>
    [Authorize(Policy = nameof(MaintenancePermission.ManageInterventions))]
    [HttpPost("api/interventions/{id:int}/budget/submit")]
    public IActionResult Submit(int id)
    {
        var outcome = _service.Submit(id, RequestContext.Actor(Request));

        return this.ToResult(outcome, i => Ok(new
        {
            alreadySubmitted = outcome.Duplicate,
            budget = SummaryOf(i)
        }));
    }

    /// <summary>Checks Finance for the latest decision on an existing funding request (BUD-03).</summary>
    /// <param name="id">Maintenance intervention ID.</param>
    /// <param name="cancellation">Cancellation token for the Finance lookup.</param>
    /// <returns>The updated budget summary or the service error.</returns>
    [Authorize(Policy = nameof(MaintenancePermission.ManageInterventions))]
    [HttpPost("api/interventions/{id:int}/budget/refresh")]
    public async Task<IActionResult> Refresh(int id, CancellationToken cancellation)
    {
        var outcome = await _service.RefreshAsync(id, cancellation);
        return this.ToResult(outcome, Summary);
    }

    /// <summary>Budget summary for an intervention: estimate, status, reference, decision, comparison.</summary>
    /// <param name="id">Intervention ID.</param>
    /// <returns>The HTTP result (status codes described above).</returns>
    [Authorize(Policy = nameof(MaintenancePermission.ViewOperations))]
    [HttpGet("api/interventions/{id:int}/budget")]
    public IActionResult Get(int id)
    {
        var comparison = _service.Compare(id);

        return this.ToResult(comparison, c => Ok(new
        {
            comparison = c,
            requireApprovalToStart = _policy.RequireApprovalToStart
        }));
    }

    /// <summary>Estimated vs actual cost and the difference (BUD-05).</summary>
    /// <param name="id">Intervention ID.</param>
    /// <returns>The HTTP result (status codes described above).</returns>
    [Authorize(Policy = nameof(MaintenancePermission.ViewOperations))]
    [HttpGet("api/interventions/{id:int}/budget/comparison")]
    public IActionResult Compare(int id) => this.ToResult(_service.Compare(id));

    /// <summary>
    /// Receives a decision from the Budget service (BUD-03). Requires header X-Source-Service: Budget.
    /// 200 with the updated budget; { duplicate: true } when already received.
    /// </summary>
    /// <param name="request">Decision message sent by Budget.</param>
    /// <returns>The HTTP result (status codes described above).</returns>
    [AllowAnonymous] // called by a partner service (X-Source-Service)
    [HttpPost("api/budget/decisions")]
    public IActionResult ReceiveDecision(BudgetDecisionDto request)
    {
        var outcome = _service.ReceiveDecision(request, RequestContext.SourceService(Request));

        return this.ToResult(outcome, i => Ok(new
        {
            duplicate = outcome.Duplicate,
            budget = SummaryOf(i)
        }));
    }

    /// <summary>Budget policy (BUD-04 setting).</summary>
    /// <returns>The HTTP result (status codes described above).</returns>
    [Authorize(Policy = nameof(MaintenancePermission.ViewOperations))]
    [HttpGet("api/budget/policy")]
    public IActionResult Policy() =>
        Ok(new { requireApprovalToStart = _policy.RequireApprovalToStart });

    private IActionResult Summary(Intervention i) => Ok(SummaryOf(i));

    private static object SummaryOf(Intervention i) => new
    {
        interventionId = i.Id,
        costEstimate = i.CostEstimate is null ? null : new
        {
            i.CostEstimate.RepairCost,
            i.CostEstimate.MaterialCost,
            i.CostEstimate.EquipmentCost,
            i.CostEstimate.Total,
            i.CostEstimate.EstimatedBy,
            i.CostEstimate.EstimatedAt
        },
        budgetStatus = i.BudgetStatus,
        budgetRequestReference = i.BudgetRequestReference,
        budgetDecision = i.BudgetDecision
    };
}
