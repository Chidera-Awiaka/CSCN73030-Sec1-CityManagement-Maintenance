using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Maintenance.Api.Integration;

/// <summary>Sends Maintenance road closure notices to Public Transport's published REST API.</summary>
public sealed class PublicTransportClient(HttpClient http, string accessToken) : IExternalServiceClient
{
    public string ServiceName => ExternalServiceNames.PublicTransport;

    public ExternalCallResult Send(string operation, string payloadJson)
    {
        if (operation != "RoadClosureNotice")
            return new(false, null, $"Unsupported Public Transport operation: {operation}.");

        using var source = JsonDocument.Parse(payloadJson);
        var notice = source.RootElement;
        var id = notice.GetProperty("interventionId").GetInt32();
        var externalId = $"MNT-INTERVENTION-{id}";
        var closureStatus = notice.GetProperty("closureStatus").GetString();
        var resolved = string.Equals(closureStatus, "Reopened", StringComparison.OrdinalIgnoreCase);
        var location = notice.GetProperty("location").GetString();

        object body;
        if (resolved)
        {
            body = new Dictionary<string, object?>
            {
                ["external_id"] = externalId,
                ["title"] = $"Road closure at {location}",
                ["status"] = "resolved"
            };
        }
        else
        {
            if (!notice.TryGetProperty("address", out var address) || address.ValueKind != JsonValueKind.Object ||
                !Valid(address, "StreetNumber") || !Valid(address, "StreetName") ||
                !Valid(address, "City") || !Valid(address, "PostalCode"))
                return new(false, null, "Live Public Transport requires streetNumber, streetName, city and postalCode in the road closure address.");

            body = new Dictionary<string, object?>
            {
                ["external_id"] = externalId,
                ["address"] = new Dictionary<string, string?>
                {
                    ["streetNumber"] = address.GetProperty("StreetNumber").GetString(),
                    ["streetName"] = address.GetProperty("StreetName").GetString(),
                    ["city"] = address.GetProperty("City").GetString(),
                    ["postalCode"] = address.GetProperty("PostalCode").GetString()
                },
                ["title"] = $"Road closure at {location}",
                ["description"] = $"Maintenance intervention {id}: {closureStatus} at {location}.",
                ["status"] = "active"
            };
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, "road-closures")
        {
            Content = JsonContent.Create(body)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = http.SendAsync(request).GetAwaiter().GetResult();
        if (!response.IsSuccessStatusCode)
            return new(false, null, $"Public Transport returned HTTP {(int)response.StatusCode}.");
        return new(true, externalId, null);
    }

    private static bool Valid(JsonElement item, string key) =>
        item.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String &&
        !string.IsNullOrWhiteSpace(value.GetString());
}
