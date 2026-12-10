using System.Net;
using Maintenance.Api.Auth;
using Maintenance.Security;
using Microsoft.AspNetCore.Authorization;
using Maintenance.Api.Integration;
using Microsoft.AspNetCore.Mvc;

namespace Maintenance.Api.Controllers;

/// <summary>Read-only Staff/HR integration. Staff numbers remain strings; Maintenance's mock IDs remain separate.</summary>
[ApiController]
[Authorize(Policy = AuthSetup.MaintenanceUserPolicy)]
[Authorize(Policy = nameof(MaintenancePermission.ViewOperations))]
[Route("api/staff/hr")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class StaffHrController(StaffHrClient client) : ControllerBase
{
    /// <summary>Search the Staff/HR directory by text and department.</summary>
    [HttpGet]
    public Task<IActionResult> Search([FromQuery] string? q, [FromQuery] string? department,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken cancellation = default)
    {
        if (page < 1 || pageSize is < 1 or > 100)
            return Task.FromResult<IActionResult>(BadRequest(new { errors = new[] { "Page must be positive and pageSize must be 1 to 100." } }));

        var query = $"staff?Page={page}&PageSize={pageSize}";
        if (!string.IsNullOrWhiteSpace(q)) query += $"&Q={Uri.EscapeDataString(q)}";
        if (!string.IsNullOrWhiteSpace(department)) query += $"&Department={Uri.EscapeDataString(department)}";
        return Forward(query, cancellation);
    }

    /// <summary>Read a Staff/HR profile by its staff number, e.g. STF-0000001.</summary>
    [HttpGet("{staffNumber}")]
    public Task<IActionResult> Profile(string staffNumber, CancellationToken cancellation) =>
        StaffHrClient.ValidStaffNumber(staffNumber)
            ? Forward($"staff/{staffNumber}", cancellation)
            : Task.FromResult<IActionResult>(BadRequest(new { errors = new[] { "Use a Staff/HR number such as STF-0000001." } }));

    /// <summary>Check duty eligibility for a Staff/HR staff number and optional service ID.</summary>
    [HttpGet("{staffNumber}/eligibility")]
    public Task<IActionResult> Eligibility(string staffNumber, [FromQuery] int? service,
        CancellationToken cancellation)
    {
        if (!StaffHrClient.ValidStaffNumber(staffNumber))
            return Task.FromResult<IActionResult>(BadRequest(new { errors = new[] { "Use a Staff/HR number such as STF-0000001." } }));
        if (service is <= 0)
            return Task.FromResult<IActionResult>(BadRequest(new { errors = new[] { "Service must be a positive Staff/HR service ID." } }));
        return Forward($"staff/{staffNumber}/eligibility" +
            (service is null ? "" : $"?service={service}"), cancellation);
    }

    /// <summary>Read Staff/HR shifts in a UTC window; this does not modify either service's assignments.</summary>
    [HttpGet("rosters")]
    public Task<IActionResult> Rosters([FromQuery] int? service, [FromQuery] DateTimeOffset? from,
        [FromQuery] DateTimeOffset? to, CancellationToken cancellation)
    {
        if (service is <= 0 || (from is not null && to is not null && from >= to))
            return Task.FromResult<IActionResult>(BadRequest(new { errors = new[] { "Use a positive service ID and a valid UTC time window." } }));
        var parts = new List<string>();
        if (service is not null) parts.Add($"service={service}");
        if (from is not null) parts.Add($"from={Uri.EscapeDataString(from.Value.ToUniversalTime().ToString("O"))}");
        if (to is not null) parts.Add($"to={Uri.EscapeDataString(to.Value.ToUniversalTime().ToString("O"))}");
        return Forward("rosters" + (parts.Count == 0 ? "" : "?" + string.Join("&", parts)), cancellation);
    }

    private async Task<IActionResult> Forward(string path, CancellationToken cancellation)
    {
        if (!client.IsConfigured)
            return StatusCode(503, new { errors = new[] { "Staff/HR base URL is not configured." } });

        try
        {
            var (status, body) = await client.GetAsync(path, cancellation);
            if (status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                return StatusCode((int)status, new { errors = new[] { "Staff/HR denied this request. Check access with the Staff/HR team." } });
            if ((int)status >= 500)
                return StatusCode(502, new { errors = new[] { "Staff/HR is unavailable." } });
            return new ContentResult { StatusCode = (int)status, Content = body, ContentType = "application/json" };
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        {
            return StatusCode(503, new { errors = new[] { "Staff/HR timed out." } });
        }
        catch (HttpRequestException)
        {
            return StatusCode(503, new { errors = new[] { "Staff/HR could not be reached." } });
        }
    }

}
