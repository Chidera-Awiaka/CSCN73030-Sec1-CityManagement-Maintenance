namespace Maintenance.Api.Integration;

/// <summary>Reads the two public routes published in the Public Transport integration guide.</summary>
public sealed class PublicTransportReadClient(HttpClient http)
{
    public async Task<(int Status, string Body)> GetAsync(string relativePath, CancellationToken cancellation)
    {
        using var response = await http.GetAsync(relativePath, cancellation);
        return ((int)response.StatusCode, await response.Content.ReadAsStringAsync(cancellation));
    }
}
