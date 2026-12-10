using System.Net;
using System.Text.RegularExpressions;

namespace Maintenance.Api.Integration;

/// <summary>Reads the Staff/HR team's public API without forwarding caller credentials.</summary>
public sealed class StaffHrClient(HttpClient http)
{
    public bool IsConfigured => http.BaseAddress is not null;

    public static bool ValidStaffNumber(string? value) =>
        value is not null && Regex.IsMatch(value, @"\ASTF-[0-9]{7}\z");

    // Only these two profile fields belong in a Maintenance assignment.
    public sealed record Identity(string StaffNumber, string DisplayName);

    public async Task<Identity?> FindStaffAsync(string staffNumber, CancellationToken cancellation)
    {
        using var response = await http.GetAsync($"staff/{staffNumber}", cancellation);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        var person = await response.Content.ReadFromJsonAsync<Identity>(cancellation);
        if (person?.StaffNumber != staffNumber || string.IsNullOrWhiteSpace(person.DisplayName))
            throw new System.Text.Json.JsonException("Staff/HR returned an incomplete or mismatched profile.");
        return person;
    }

    public async Task<(HttpStatusCode Status, string Body)> GetAsync(
        string relativePath, CancellationToken cancellation)
    {
        using var response = await http.GetAsync(relativePath, cancellation);
        var body = await response.Content.ReadAsStringAsync(cancellation);
        return (response.StatusCode, body);
    }
}
