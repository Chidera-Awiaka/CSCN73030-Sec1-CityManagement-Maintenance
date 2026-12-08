using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Maintenance.Security;

namespace Maintenance.Api.Auth;

/// <summary>
/// Issues and validates signed access tokens in the standard JWT format (HS256).
/// The token carries the TEC-01 claims: NameIdentifier, Name, Role and service_access = Maintenance.
/// </summary>
public class TokenService
{
    /// <summary>Claim carrying a technician's staff personnel ID.</summary>
    public const string TechnicianIdClaim = "technician_id";

    private readonly byte[] _key;
    private readonly string _issuer;
    private readonly TimeSpan _lifetime;
    private readonly Func<DateTimeOffset> _clock;

    /// <summary>Creates the service.</summary>
    /// <param name="options">Auth settings.</param>
    /// <param name="clock">Current time (tests can supply their own).</param>
    public TokenService(AuthOptions options, Func<DateTimeOffset>? clock = null)
    {
        _key = string.IsNullOrWhiteSpace(options.SigningKey)
            ? RandomNumberGenerator.GetBytes(32)
            : Encoding.UTF8.GetBytes(options.SigningKey);
        if (_key.Length < 32)
        {
            throw new InvalidOperationException("Auth:SigningKey must be at least 32 characters.");
        }

        _issuer = options.Issuer;
        _lifetime = TimeSpan.FromMinutes(Math.Clamp(options.TokenLifetimeMinutes, 1, 24 * 60));
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    /// <summary>Creates a token for a user.</summary>
    /// <param name="user">The signed-in user.</param>
    /// <returns>The token and when it expires.</returns>
    public (string Token, DateTimeOffset ExpiresAt) Issue(MaintenanceUser user)
    {
        var now = _clock();
        var expires = now.Add(_lifetime);
        var payload = new Dictionary<string, object>
        {
            ["iss"] = _issuer,
            ["aud"] = _issuer,
            ["sub"] = user.Id,
            ["name"] = user.DisplayName,
            ["role"] = user.Role,
            [MaintenanceClaims.ServiceAccess] = MaintenanceClaims.ServiceName,
            ["iat"] = now.ToUnixTimeSeconds(),
            ["exp"] = expires.ToUnixTimeSeconds(),
        };
        if (user.TechnicianId is int technicianId)
        {
            payload[TechnicianIdClaim] = technicianId;
        }

        var header = Base64Url(JsonSerializer.SerializeToUtf8Bytes(new { alg = "HS256", typ = "JWT" }));
        var body = Base64Url(JsonSerializer.SerializeToUtf8Bytes(payload));
        var signature = Base64Url(Sign($"{header}.{body}"));
        return ($"{header}.{body}.{signature}", expires);
    }

    /// <summary>Checks a token's signature, issuer and expiry and returns its user.</summary>
    /// <param name="token">The bearer token.</param>
    /// <param name="authenticationType">Authentication scheme name for the identity.</param>
    /// <returns>The principal, or null when the token is not valid.</returns>
    public ClaimsPrincipal? Validate(string? token, string authenticationType)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return null;
        }

        var parts = token.Split('.');
        if (parts.Length != 3)
        {
            return null;
        }

        try
        {
            var expected = Sign($"{parts[0]}.{parts[1]}");
            if (!CryptographicOperations.FixedTimeEquals(expected, FromBase64Url(parts[2])))
            {
                return null;
            }

            using var headerDoc = JsonDocument.Parse(FromBase64Url(parts[0]));
            if (headerDoc.RootElement.GetProperty("alg").GetString() != "HS256")
            {
                return null;
            }

            using var doc = JsonDocument.Parse(FromBase64Url(parts[1]));
            var root = doc.RootElement;
            if (root.GetProperty("iss").GetString() != _issuer || root.GetProperty("aud").GetString() != _issuer)
            {
                return null;
            }

            if (_clock().ToUnixTimeSeconds() >= root.GetProperty("exp").GetInt64())
            {
                return null;
            }

            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, root.GetProperty("sub").GetString() ?? ""),
                new(ClaimTypes.Name, root.GetProperty("name").GetString() ?? ""),
                new(ClaimTypes.Role, root.GetProperty("role").GetString() ?? ""),
                new(MaintenanceClaims.ServiceAccess, root.GetProperty(MaintenanceClaims.ServiceAccess).GetString() ?? ""),
            };
            if (root.TryGetProperty(TechnicianIdClaim, out var tech))
            {
                claims.Add(new Claim(TechnicianIdClaim, tech.GetInt32().ToString()));
            }

            return new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType, ClaimTypes.Name, ClaimTypes.Role));
        }
        catch (Exception ex) when (ex is FormatException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return null;
        }
    }

    private byte[] Sign(string data)
    {
        using var hmac = new HMACSHA256(_key);
        return hmac.ComputeHash(Encoding.ASCII.GetBytes(data));
    }

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] FromBase64Url(string value)
    {
        var s = value.Replace('-', '+').Replace('_', '/');
        s += (s.Length % 4) switch { 2 => "==", 3 => "=", 0 => "", _ => throw new FormatException() };
        return Convert.FromBase64String(s);
    }
}
