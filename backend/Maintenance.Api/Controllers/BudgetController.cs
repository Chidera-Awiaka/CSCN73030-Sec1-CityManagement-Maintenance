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

    /// <summary>Saves the repair, material, and equipment cost estimate (BUD-01).</summary>
    [HttpPut("api/interventions/{id:int}/budget/estimate")]
    public IActionResult Estimate(int id, CostEstimateDto request)
    {
        var outcome = _service.Estimate(id, request, RequestContext.Actor(Request));
        return this.ToResult(outcome, Summary);
    }

    /// <summary>Submits the estimate to Budget and returns its request reference (BUD-02).</summary>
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
    [HttpPost("api/interventions/{id:int}/budget/refresh")]
    public async Task<IActionResult> Refresh(int id, CancellationToken cancellation)
    {
        var outcome = await _service.RefreshAsync(id, cancellation);
        return this.ToResult(outcome, Summary);
    }

    /// <summary>Returns the cost comparison and approval policy for an intervention.</summary>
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

    /// <summary>Compares estimated and actual intervention costs (BUD-05).</summary>
    [HttpGet("api/interventions/{id:int}/budget/comparison")]
    public IActionResult Compare(int id) => this.ToResult(_service.Compare(id));

    /// <summary>Receives a decision delivered by the Budget service (BUD-03).</summary>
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

    /// <summary>Returns the budget approval policy (BUD-04).</summary>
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