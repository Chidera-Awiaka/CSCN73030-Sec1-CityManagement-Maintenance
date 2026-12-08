using Maintenance.Security;

namespace Maintenance.Api.Auth;

/// <summary>A Maintenance user account that can sign in (TEC-01).</summary>
public class MaintenanceUser
{
    /// <summary>Unique user ID, e.g. "mgr-01". Becomes the NameIdentifier claim and the audit actor.</summary>
    public string Id { get; set; } = "";

    /// <summary>Login name (case-insensitive).</summary>
    public string Username { get; set; } = "";

    /// <summary>Name shown in the interface.</summary>
    public string DisplayName { get; set; } = "";

    /// <summary>One of <see cref="MaintenanceRoles"/>.</summary>
    public string Role { get; set; } = "";

    /// <summary>Staff personnel ID for technicians (links the user to their assignments, MNT-06).</summary>
    public int? TechnicianId { get; set; }

    /// <summary>PBKDF2 hash created by <see cref="PasswordHasher"/>.</summary>
    public string PasswordHash { get; set; } = "";
}

/// <summary>Authentication settings, bound from the "Auth" configuration section.</summary>
public class AuthOptions
{
    /// <summary>Configuration section name.</summary>
    public const string Section = "Auth";

    /// <summary>Token issuer and audience.</summary>
    public string Issuer { get; set; } = "CityManagement.Maintenance";

    /// <summary>
    /// HMAC key (at least 32 characters) used to sign tokens. When empty a random key is
    /// generated at start-up, so tokens stop working after the API restarts.
    /// </summary>
    public string SigningKey { get; set; } = "";

    /// <summary>How long a sign-in lasts, in minutes.</summary>
    public int TokenLifetimeMinutes { get; set; } = 480;

    /// <summary>User accounts.</summary>
    public List<MaintenanceUser> Users { get; set; } = new();
}
