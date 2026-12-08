using System.Reflection;
using System.Security.Claims;
using Maintenance.Api.Auth;
using Maintenance.Api.Controllers;
using Maintenance.Api.DTOs;
using Maintenance.Api.Integration;
using Maintenance.Api.Services;
using Maintenance.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Maintenance.Api.Tests;

/// <summary>
/// Tests for TEC-01 authentication: password hashing, sign-in tokens, the login endpoint,
/// role policies and the protection of every API endpoint.
/// </summary>
public sealed class AuthTests
{
    private const string Key = "test-signing-key-that-is-at-least-32-chars";

    private static readonly MaintenanceUser Manager = User("mgr-01", "manager", "Maintenance.Manager", "Manager#2026");
    private static readonly MaintenanceUser Agent = User("agt-01", "agent", "Maintenance.Agent", "Agent#2026");
    private static readonly MaintenanceUser Tech = User("tech-101", "alex", "Maintenance.Technician", "Tech#2026", 101);

    private static MaintenanceUser User(string id, string username, string role, string password, int? technicianId = null) => new()
    {
        Id = id, Username = username, DisplayName = username, Role = role,
        TechnicianId = technicianId, PasswordHash = PasswordHasher.Hash(password)
    };

    private static TokenService Tokens(Func<DateTimeOffset>? clock = null) =>
        new(new AuthOptions { SigningKey = Key, TokenLifetimeMinutes = 60 }, clock);

    private static AuthController Login() =>
        new(new UserStore(new[] { Manager, Agent, Tech }), Tokens(), new MaintenanceAuthorization());

    private static int? StatusOf(IActionResult result) => (result as IStatusCodeActionResult)?.StatusCode;

    private static ClaimsPrincipal PrincipalFor(MaintenanceUser user) =>
        Tokens().Validate(Tokens().Issue(user).Token, TokenAuthenticationHandler.SchemeName)!;

    // ---------- Passwords ----------

    /// <summary>Test: a hashed password verifies, a wrong one does not, and the hash is salted.</summary>
    [Fact]
    public void PasswordHasher_VerifiesCorrectPasswordOnly()
    {
        var hash = PasswordHasher.Hash("Secret#1");

        Assert.True(PasswordHasher.Verify("Secret#1", hash));
        Assert.False(PasswordHasher.Verify("secret#1", hash));
        Assert.False(PasswordHasher.Verify("", hash));
        Assert.NotEqual(hash, PasswordHasher.Hash("Secret#1"));
        Assert.DoesNotContain("Secret#1", hash);
    }

    /// <summary>Test: malformed stored hashes never verify.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("plaintext")]
    [InlineData("PBKDF2$abc$xx$yy")]
    [InlineData("PBKDF2$1000$not-base64$!!")]
    public void PasswordHasher_MalformedHash_ReturnsFalse(string? stored) =>
        Assert.False(PasswordHasher.Verify("anything", stored));

    // ---------- Tokens ----------

    /// <summary>Test: a token carries the TEC-01 claims needed by MaintenanceAuthorization.</summary>
    [Fact]
    public void Token_RoundTrip_HasTec01Claims()
    {
        var principal = PrincipalFor(Tech);

        Assert.True(principal.Identity!.IsAuthenticated);
        Assert.Equal("tech-101", principal.FindFirst(ClaimTypes.NameIdentifier)!.Value);
        Assert.True(principal.IsInRole(MaintenanceRoles.Technician));
        Assert.True(principal.HasClaim(MaintenanceClaims.ServiceAccess, MaintenanceClaims.ServiceName));
        Assert.Equal("101", principal.FindFirst(TokenService.TechnicianIdClaim)!.Value);
    }

    /// <summary>Test: a token whose payload was edited (e.g. role changed) is rejected.</summary>
    [Fact]
    public void Token_Tampered_IsRejected()
    {
        var token = Tokens().Issue(Tech).Token;
        var parts = token.Split('.');
        var managerPayload = Tokens().Issue(Manager).Token.Split('.')[1];

        Assert.Null(Tokens().Validate($"{parts[0]}.{managerPayload}.{parts[2]}", "Bearer"));
        Assert.Null(Tokens().Validate(token + "x", "Bearer"));
        Assert.Null(Tokens().Validate("not-a-token", "Bearer"));
    }

    /// <summary>Test: a token signed with another key is rejected.</summary>
    [Fact]
    public void Token_OtherKey_IsRejected()
    {
        var other = new TokenService(new AuthOptions { SigningKey = new string('z', 40) });
        Assert.Null(Tokens().Validate(other.Issue(Manager).Token, "Bearer"));
    }

    /// <summary>Test: a token stops working once it expires.</summary>
    [Fact]
    public void Token_Expired_IsRejected()
    {
        var now = DateTimeOffset.UtcNow;
        var token = Tokens(() => now).Issue(Agent).Token;

        Assert.NotNull(Tokens(() => now.AddMinutes(59)).Validate(token, "Bearer"));
        Assert.Null(Tokens(() => now.AddMinutes(61)).Validate(token, "Bearer"));
    }

    /// <summary>Test: a signing key shorter than 32 characters is refused at start-up.</summary>
    [Fact]
    public void Token_ShortKey_Throws() =>
        Assert.Throws<InvalidOperationException>(() => new TokenService(new AuthOptions { SigningKey = "short" }));

    // ---------- Login endpoint ----------

    /// <summary>Test: correct credentials return a token, the role and its permissions.</summary>
    [Fact]
    public void Login_ValidCredentials_ReturnsTokenAndPermissions()
    {
        var result = Login().Login(new LoginDto { Username = "MANAGER", Password = "Manager#2026" });

        var body = Assert.IsType<LoginResponse>(Assert.IsType<OkObjectResult>(result).Value);
        Assert.False(string.IsNullOrWhiteSpace(body.Token));
        Assert.Equal("mgr-01", body.User.Id);
        Assert.Equal(MaintenanceRoles.Manager, body.User.Role);
        Assert.Contains(nameof(MaintenancePermission.UpdatePriority), body.User.Permissions);
    }

    /// <summary>Test: wrong password or unknown user returns 401; missing fields return 400.</summary>
    [Theory]
    [InlineData("manager", "wrong", 401)]
    [InlineData("nobody", "Manager#2026", 401)]
    [InlineData("", "Manager#2026", 400)]
    [InlineData("manager", "", 400)]
    public void Login_BadCredentials_Rejected(string username, string password, int status) =>
        Assert.Equal(status, StatusOf(Login().Login(new LoginDto { Username = username, Password = password })));

    /// <summary>Test: a technician's permissions exclude creating and re-prioritising work.</summary>
    [Fact]
    public void Login_Technician_HasLimitedPermissions()
    {
        var body = (LoginResponse)((OkObjectResult)Login().Login(new LoginDto { Username = "alex", Password = "Tech#2026" })).Value!;

        Assert.Equal(101, body.User.TechnicianId);
        Assert.Contains(nameof(MaintenancePermission.CloseIntervention), body.User.Permissions);
        Assert.DoesNotContain(nameof(MaintenancePermission.CreateIntervention), body.User.Permissions);
        Assert.DoesNotContain(nameof(MaintenancePermission.ViewAllInterventions), body.User.Permissions);
    }

    /// <summary>Test: accounts with an unknown role are ignored by the user store.</summary>
    [Fact]
    public void UserStore_IgnoresUnknownRoles()
    {
        var store = new UserStore(new[] { Manager, User("x", "admin", "Admin", "pw") });

        Assert.Equal(1, store.Count);
        Assert.Null(store.Validate("admin", "pw"));
    }

    // ---------- Policies (as the running API evaluates them) ----------

    private static IAuthorizationService Policies()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Auth:SigningKey"] = Key })
            .Build();
        var services = new ServiceCollection().AddLogging();
        services.AddMaintenanceAuth(config);
        return services.BuildServiceProvider().GetRequiredService<IAuthorizationService>();
    }

    /// <summary>Test: the registered policies follow the TEC-01 permission matrix for each role.</summary>
    [Theory]
    [InlineData("manager", nameof(MaintenancePermission.UpdatePriority), true)]
    [InlineData("agent", nameof(MaintenancePermission.UpdatePriority), false)]
    [InlineData("agent", nameof(MaintenancePermission.CreateIntervention), true)]
    [InlineData("agent", nameof(MaintenancePermission.ReviewExternalReports), true)]
    [InlineData("tech", nameof(MaintenancePermission.ReviewExternalReports), false)]
    [InlineData("tech", nameof(MaintenancePermission.UpdateStatus), true)]
    [InlineData("tech", nameof(MaintenancePermission.ManageInterventions), false)]
    [InlineData("tech", AuthSetup.MaintenanceUserPolicy, true)]
    public async Task Policies_FollowPermissionMatrix(string who, string policy, bool allowed)
    {
        var user = who switch { "manager" => Manager, "agent" => Agent, _ => Tech };
        var result = await Policies().AuthorizeAsync(PrincipalFor(user), policy);
        Assert.Equal(allowed, result.Succeeded);
    }

    /// <summary>Test: an anonymous caller passes no policy.</summary>
    [Fact]
    public async Task Policies_Anonymous_Denied()
    {
        var result = await Policies().AuthorizeAsync(new ClaimsPrincipal(new ClaimsIdentity()), AuthSetup.MaintenanceUserPolicy);
        Assert.False(result.Succeeded);
    }

    // ---------- Every endpoint is protected ----------

    /// <summary>Inbound endpoints that partner services call; the only ones open without sign-in.</summary>
    private static readonly HashSet<string> PartnerEndpoints = new()
    {
        "IncidentReportsController.Receive", "WeatherAlertsController.Receive", "BudgetController.ReceiveDecision",
        "SecurityController.Respond", "TransitController.Receive", "AuthController.Login"
    };

    /// <summary>Test: every action requires sign-in except login and the partner inbound endpoints.</summary>
    [Fact]
    public void EveryEndpoint_RequiresSignIn_ExceptPartnerInbound()
    {
        var actions = typeof(InterventionsController).Assembly.GetTypes()
            .Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract)
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(m => m.GetCustomAttributes().Any(a => a.GetType().Name.StartsWith("Http")))
                .Select(m => (Type: t, Method: m)))
            .ToList();

        Assert.True(actions.Count > 40);
        foreach (var (type, method) in actions)
        {
            var name = $"{type.Name}.{method.Name}";
            var anonymous = method.IsDefined(typeof(AllowAnonymousAttribute));
            var authorized = method.IsDefined(typeof(AuthorizeAttribute)) || type.IsDefined(typeof(AuthorizeAttribute));

            Assert.True(authorized || anonymous, $"{name} has no authorization rule.");
            Assert.Equal(PartnerEndpoints.Contains(name), anonymous);
        }
    }

    // ---------- Technician can only see their own work ----------

    private static InterventionsController AsUser(MaintenanceUser user) =>
        new(new InterventionService(), new MockPropertyRegistry())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = PrincipalFor(user) } }
        };

    /// <summary>Test: a technician gets their own assignments but not another technician's.</summary>
    [Fact]
    public void Technician_OwnAssignmentsOnly()
    {
        Assert.Equal(200, StatusOf(AsUser(Tech).GetMyAssignments(101)));
        Assert.Equal(403, StatusOf(AsUser(Tech).GetMyAssignments(102)));
        Assert.Equal(200, StatusOf(AsUser(Manager).GetMyAssignments(102)));
    }

    /// <summary>Test: the audit actor is the signed-in user, not the X-User-Id header.</summary>
    [Fact]
    public void Actor_IsSignedInUser()
    {
        var http = new DefaultHttpContext { User = PrincipalFor(Agent) };
        http.Request.Headers["X-User-Id"] = "someone-else";

        Assert.Equal("agt-01", Maintenance.Api.Infrastructure.RequestContext.Actor(http.Request));
    }
}
