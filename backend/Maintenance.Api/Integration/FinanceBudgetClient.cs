using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Maintenance.Api.Integration;

/// <summary>Connects Maintenance funding requests to the Finance team's Budget API.</summary>
public sealed class FinanceBudgetClient(IHttpClientFactory factory) : IExternalServiceClient
{
    private const string Requests = "api/budget/v1/funding-requests";

    public string ServiceName => ExternalServiceNames.Budget;

    public sealed record FundingRequest(
        Guid Id,
        int? Status,
        decimal? Amount,
        string? DepartmentCode,
        string? Reason);

    /// <summary>Submits an estimate and returns Finance's funding request ID.</summary>
    public ExternalCallResult Send(string operation, string payloadJson)
    {
        if (operation != "BudgetRequest")
            return new(false, null, $"Unsupported Budget operation: {operation}.");

        using var source = JsonDocument.Parse(payloadJson);
        var estimate = source.RootElement;
        var description = estimate.GetProperty("description").GetString();
        var marker = estimate.GetProperty("financeMarker").GetString();

        var body = new
        {
            departmentCode = "UTIL",
            amount = estimate.GetProperty("total").GetDecimal(),
            reason = $"{description} {marker}",
            urgent = estimate.TryGetProperty("urgent", out var urgent) && urgent.GetBoolean()
        };

        using var http = factory.CreateClient(nameof(FinanceBudgetClient));
        using var request = new HttpRequestMessage(HttpMethod.Post, Requests)
        {
            Content = JsonContent.Create(body)
        };
        using var response = http.SendAsync(request).GetAwaiter().GetResult();

        if (response.StatusCode == HttpStatusCode.BadRequest)
        {
            var error = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            return new(false, null, $"Budget rejected the funding request: {error}");
        }

        response.EnsureSuccessStatusCode();

        var accepted = response.Content.ReadFromJsonAsync<FundingRequest>()
            .GetAwaiter().GetResult();

        if (accepted is null || accepted.Id == Guid.Empty)
            throw new JsonException("Budget returned no valid funding request ID.");

        return new(true, accepted.Id.ToString(), null);
    }

    /// <summary>Looks up an uncertain submission before a retry could send it again.</summary>
    public ExternalCallResult Recover(string marker)
    {
        var requests = ListAsync(CancellationToken.None).GetAwaiter().GetResult();
        var matches = requests
            .Where(r => r.DepartmentCode == "UTIL" && r.Id != Guid.Empty &&
                r.Reason?.EndsWith(marker, StringComparison.Ordinal) == true)
            .Take(2)
            .ToArray();

        if (matches.Length == 1)
            return new(true, matches[0].Id.ToString(), null);

        return new(false, null,
            $"Could not confirm a single Finance request for {marker}. Check with Budget before resubmitting.");
    }

    /// <summary>Finds the saved funding request when the dashboard refreshes.</summary>
    public async Task<FundingRequest?> FindAsync(Guid id, CancellationToken cancellation)
    {
        var requests = await ListAsync(cancellation);
        return requests.FirstOrDefault(r => r.Id == id && r.DepartmentCode == "UTIL");
    }

    private async Task<FundingRequest[]> ListAsync(CancellationToken cancellation)
    {
        using var http = factory.CreateClient(nameof(FinanceBudgetClient));
        return await http.GetFromJsonAsync<FundingRequest[]>(Requests, cancellation)
            ?? throw new JsonException("Budget returned no funding request list.");
    }
}