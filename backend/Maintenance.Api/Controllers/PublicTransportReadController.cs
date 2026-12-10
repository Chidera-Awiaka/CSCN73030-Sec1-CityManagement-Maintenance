using Maintenance.Api.Integration;
using Maintenance.Api.Auth;
using Maintenance.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Maintenance.Api.Controllers;

/// <summary>Live public read operations from Public Transport.</summary>
[ApiController]
[Authorize(Policy = AuthSetup.MaintenanceUserPolicy)]
[Authorize(Policy = nameof(MaintenancePermission.ViewOperations))]
[Route("api/transit/live")]
public sealed class PublicTransportReadController(PublicTransportReadClient transport) : ControllerBase
{
    /// <summary>Read road closures from Public Transport; optional status such as active.</summary>
    [HttpGet("road-closures")]
    public Task<IActionResult> RoadClosures([FromQuery] string? status, CancellationToken cancellation) =>
        Forward("road-closures" + (string.IsNullOrWhiteSpace(status) ? "" :
            "?status=" + Uri.EscapeDataString(status)), cancellation);

    /// <summary>Read live bus locations from Public Transport.</summary>
    [HttpGet("vehicles")]
    public Task<IActionResult> Vehicles(CancellationToken cancellation) => Forward("vehicles", cancellation);

    private async Task<IActionResult> Forward(string path, CancellationToken cancellation)
    {
        try
        {
            var (status, body) = await transport.GetAsync(path, cancellation);
            if (status >= 500) return StatusCode(502, new { errors = new[] { "Public Transport is unavailable." } });
            return new ContentResult { StatusCode = status, Content = body, ContentType = "application/json" };
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        {
            return StatusCode(503, new { errors = new[] { "Public Transport timed out." } });
        }
        catch (HttpRequestException)
        {
            return StatusCode(503, new { errors = new[] { "Public Transport could not be reached." } });
        }
    }
}
