using Microsoft.AspNetCore.Mvc;
using Maintenance.Api.Auth;
using Maintenance.Security;
using Microsoft.AspNetCore.Authorization;

namespace Maintenance.Api.Controllers;

/// <summary>Discoverable Maintenance routes and partner integration progress.</summary>
[ApiController]
[Authorize(Policy = AuthSetup.MaintenanceUserPolicy)]
[Authorize(Policy = nameof(MaintenancePermission.ViewOperations))]
[Route("api/integrations")]
public class IntegrationsController : ControllerBase
{
    /// <summary>Lists routes partners call and actions Maintenance starts. Paths are relative to the API host.</summary>
    [HttpGet("catalog")]
    public IActionResult Catalog() => Ok(new
    {
        note = "Routes exist in Maintenance. A listed route does not imply a live connection to the partner service.",
        partners = new[]
        {
            new Partner("Finance", "Completed", "Funding requests and decisions",
                new[] { new Route("POST", "/api/budget/decisions", "Finance sends a funding decision", "{\"decisionId\":\"DEC-001\",\"requestReference\":\"REQ-001\",\"decision\":\"Approved\",\"approvedAmount\":250}") },
                new[] { new Route("POST", "/api/interventions/{id}/budget/submit", "Maintenance submits a funding request", null), new Route("POST", "/api/interventions/{id}/budget/refresh", "Maintenance checks the decision", null) }),
            new Partner("Residence Registration", "Pending live connection", "Property details and service disruptions",
                Array.Empty<Route>(),
                new[] { new Route("GET", "/api/properties", "Maintenance searches properties through the registry adapter", null), new Route("POST", "/api/interventions/{id}/property-disruptions", "Maintenance records a disruption notice for the property team", null) }),
            new Partner("Security", "Pending live connection", "Assistance requests and responses",
                new[] { new Route("POST", "/api/security/responses", "Security sends an assistance response (X-Source-Service: Security)", "{\"responseId\":\"SEC-001\",\"requestReference\":\"REQ-001\",\"outcome\":\"Approved\"}") },
                new[] { new Route("POST", "/api/interventions/{id}/security-requests", "Maintenance requests security assistance", null), new Route("POST", "/api/interventions/{id}/work-status-updates", "Maintenance records a work status notice", null) }),
            new Partner("Emergency Services", "Pending live connection", "Incident reports and weather alerts",
                new[] { new Route("POST", "/api/incident-reports", "Emergency Services sends an incident report", null), new Route("POST", "/api/weather-alerts", "Emergency Services sends a weather alert", null) },
                new[] { new Route("POST", "/api/interventions/{id}/road-closures", "Maintenance records a road closure notice", null) }),
            new Partner("Public Transport", "Partial live connection", "Live public closures and vehicles; outbound closures need a Registration token",
                new[] { new Route("POST", "/api/transit/diversions", "Public Transport sends a diversion (X-Source-Service: Public Transport)", "{\"externalReference\":\"TRP-001\",\"affectedRoutes\":[\"12\"],\"description\":\"Detour via King St\",\"effectiveFrom\":\"2027-01-12T09:00:00Z\"}") },
                new[] { new Route("GET", "/api/transit/live/road-closures", "Maintenance reads public road closures from Public Transport", null), new Route("GET", "/api/transit/live/vehicles", "Maintenance reads public vehicle locations", null), new Route("GET", "/api/transit/routes", "Maintenance reads demo routes (Public Transport has not published a routes contract)", null), new Route("POST", "/api/interventions/{id}/road-closures", "Maintenance sends a closure notice; live delivery requires a Registration token and structured address", null) }),
            new Partner("Staff", "Live reads", "Search Staff/HR and check duty eligibility and shifts under Operations → Staff.",
                Array.Empty<Route>(),
                new[] {
                    new Route("GET", "/api/staff/hr", "Search the live directory without a token", null),
                    new Route("GET", "/api/staff/hr/{staffNumber}", "Read a staff profile", null),
                    new Route("GET", "/api/staff/hr/{staffNumber}/eligibility", "Check duty eligibility", null),
                    new Route("GET", "/api/staff/hr/rosters", "Read Staff/HR shifts", null),
                    new Route("GET", "/api/interventions/{id}/conflicts", "Check assignment overlaps recorded in Maintenance", null)
                })
        }
    });

    private record Partner(string Name, string Status, string Summary, Route[] Inbound, Route[] MaintenanceActions);
    private record Route(string Method, string Path, string Description, string? ExampleBody);
}
