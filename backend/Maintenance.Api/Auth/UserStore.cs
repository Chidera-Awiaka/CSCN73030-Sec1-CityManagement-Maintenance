using Maintenance.Security;

namespace Maintenance.Api.Auth;

/// <summary>Looks up user accounts and checks passwords (TEC-01).</summary>
public class UserStore
{
    private static readonly HashSet<string> KnownRoles = new(StringComparer.Ordinal)
    {
        MaintenanceRoles.Agent, MaintenanceRoles.Manager, MaintenanceRoles.Technician
    };

    private readonly Dictionary<string, MaintenanceUser> _byUsername;

    // Equalises timing when the username does not exist.
    private static readonly string DummyHash = PasswordHasher.Hash(Guid.NewGuid().ToString());

    /// <summary>Creates the store. Accounts with an unknown role or no password hash are ignored.</summary>
    /// <param name="users">The configured accounts.</param>
    public UserStore(IEnumerable<MaintenanceUser> users)
    {
        _byUsername = users
            .Where(u => !string.IsNullOrWhiteSpace(u.Username) && !string.IsNullOrWhiteSpace(u.Id)
                && KnownRoles.Contains(u.Role) && !string.IsNullOrWhiteSpace(u.PasswordHash))
            .GroupBy(u => u.Username.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Number of accounts that can sign in.</summary>
    public int Count => _byUsername.Count;

    /// <summary>Returns the user when the username and password are correct; otherwise null.</summary>
    /// <param name="username">Login name.</param>
    /// <param name="password">Password.</param>
    /// <returns>The user, or null.</returns>
    public MaintenanceUser? Validate(string? username, string? password)
    {
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrEmpty(password))
        {
            return null;
        }

        if (!_byUsername.TryGetValue(username.Trim(), out var user))
        {
            PasswordHasher.Verify(password, DummyHash);
            return null;
        }

        return PasswordHasher.Verify(password, user.PasswordHash) ? user : null;
    }

    /// <summary>Finds a user by ID.</summary>
    /// <param name="id">User ID.</param>
    /// <returns>The user, or null.</returns>
    public MaintenanceUser? FindById(string id) =>
        _byUsername.Values.FirstOrDefault(u => string.Equals(u.Id, id, StringComparison.Ordinal));
}
