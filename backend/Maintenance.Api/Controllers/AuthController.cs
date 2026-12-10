using System.Security.Claims;
using Maintenance.Api.Auth;
using Maintenance.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Maintenance.Api.Controllers;

/// <summary>Login request.</summary>
public class LoginDto
{
    /// <summary>Login name.</summary>
    public string Username { get; set; } = "";

    /// <summary>Password.</summary>
    public string Password { get; set; } = "";
}

/// <summary>The signed-in user returned to the front end.</summary>
/// <param name="Id">User ID (audit actor).</param>
/// <param name="DisplayName">Name shown in the interface.</param>
/// <param name="Role">TEC-01 role.</param>
/// <param name="TechnicianId">Staff personnel ID for technicians.</param>
/// <param name="Permissions">Permissions the role grants.</param>
public record SignedInUser(string Id, string DisplayName, string Role, int? TechnicianId, IReadOnlyList<string> Permissions);

/// <summary>Successful login.</summary>
/// <param name="Token">Bearer token for the Authorization header.</param>
/// <param name="ExpiresAt">When the token expires (UTC).</param>
/// <param name="User">The signed-in user.</param>
public record LoginResponse(string Token, DateTimeOffset ExpiresAt, SignedInUser User);

/// <summary>
/// Sign-in for Maintenance users (TEC-01 authentication).
/// POST /api/auth/login returns a bearer token; GET /api/auth/me returns the current user.
/// </summary>
[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private readonly UserStore _users;
    private readonly TokenService _tokens;
    private readonly MaintenanceAuthorization _rules;

    /// <summary>Creates the controller.</summary>
    public AuthController(UserStore users, TokenService tokens, MaintenanceAuthorization rules)
    {
        _users = users;
        _tokens = tokens;
        _rules = rules;
    }

    /// <summary>Signs a user in.</summary>
    /// <param name="request">Username and password.</param>
    /// <returns>200 with a token, 400 when a field is missing, 401 when the credentials are wrong.</returns>
    [HttpPost("login")]
    [AllowAnonymous]
    public IActionResult Login(LoginDto request)
    {
        if (string.IsNullOrWhiteSpace(request.Username) || string.IsNullOrEmpty(request.Password))
        {
            return BadRequest(new { message = "Username and password are required." });
        }

        var user = _users.Validate(request.Username, request.Password);
        if (user is null)
        {
            return Unauthorized(new { message = "Incorrect username or password." });
        }

        var (token, expires) = _tokens.Issue(user);
        var principal = _tokens.Validate(token, TokenAuthenticationHandler.SchemeName)!;
        return Ok(new LoginResponse(token, expires, Describe(principal)));
    }

    /// <summary>Returns the signed-in user and their permissions.</summary>
    /// <returns>200 with the user, or 401 when not signed in.</returns>
    [HttpGet("me")]
    [Authorize(Policy = AuthSetup.MaintenanceUserPolicy)]
    public IActionResult Me() => Ok(Describe(User));

    private SignedInUser Describe(ClaimsPrincipal principal)
    {
        var technician = principal.FindFirst(TokenService.TechnicianIdClaim)?.Value;
        return new SignedInUser(
            principal.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? "",
            principal.Identity?.Name ?? "",
            principal.FindFirst(ClaimTypes.Role)?.Value ?? "",
            int.TryParse(technician, out var id) ? id : null,
            Enum.GetValues<MaintenancePermission>().Where(p => _rules.Can(principal, p)).Select(p => p.ToString()).ToList());
    }
}
