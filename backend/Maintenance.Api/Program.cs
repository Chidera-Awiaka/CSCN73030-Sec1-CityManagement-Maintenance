using Maintenance.Api.Auth;
using Maintenance.Api.Integration;
using Maintenance.Api.Models;
using Maintenance.Api.Services;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer((document, _, _) =>
    {
        document.Info.Title = "City Management - Maintenance API";
        document.Info.Version = "v1";
        document.Info.Description = "Maintenance service endpoints. Partner contracts are subject to confirmation with each team. X-Source-Service identifies a sender in this prototype; it is not authentication.";
        // A relative server URL keeps an exported document usable on any eventual host.
        document.Servers = new List<OpenApiServer> { new() { Url = "/" } };
        return Task.CompletedTask;
    });
    options.AddOperationTransformer((operation, context, _) =>
    {
        var key = $"{context.Description.HttpMethod} {context.Description.RelativePath}";
        (operation.Summary, operation.Description) = key switch
        {
            "POST api/budget/decisions" => ("Receive a Finance decision", "Finance sends a funding decision. Include X-Source-Service: Budget and the request reference returned by the earlier funding request."),
            "POST api/security/responses" => ("Receive a Security response", "Security answers a Maintenance assistance request. Include X-Source-Service: Security and the existing request reference."),
            "POST api/incident-reports" => ("Receive an Emergency Services incident", "Emergency Services sends an incident report with its own unique externalReportId. Maintenance reviews it before creating an intervention."),
            "POST api/weather-alerts" => ("Receive an Emergency Services weather alert", "Emergency Services sends a weather alert with its own unique externalAlertId. Include X-Source-Service: E-services."),
            "POST api/transit/diversions" => ("Receive a Public Transport diversion", "Public Transport sends a route diversion. Include X-Source-Service: Public Transport and a unique externalReference."),
            "GET api/integrations/catalog" => ("List partner integration routes", "Shows which routes partners call, which actions Maintenance starts, and the current connection status."),
            "GET api/staff" => ("List demo technicians", "Use /api/staff/hr for the live directory."),
            "PUT api/Interventions/{id}/assign-staff" => ("Assign a Staff/HR employee", "Send the full staffNumber. Maintenance verifies the employee with HR, saves the assignment locally and reports schedule overlaps. This does not change HR rosters."),
            "GET api/Interventions/assigned/staff/{staffNumber}" => ("List work by Staff/HR number", "Returns open Maintenance assignments by default. Set includeClosed=true for all work."),
            "GET api/staff/hr" => ("Search the Staff/HR directory", "No token required. Filter by name or staff number with q, or by department code. Results include items, page, pageSize and total."),
            "GET api/staff/hr/{staffNumber}" => ("Read a Staff/HR profile", "Use the full staff number returned by the directory, including leading zeros."),
            "GET api/staff/hr/{staffNumber}/eligibility" => ("Check duty eligibility", "Checks current eligibility across services or for the specified Staff/HR service ID. Maintenance assignment overlaps are checked separately."),
            "GET api/staff/hr/rosters" => ("List Staff/HR shifts", "Optionally filter by service ID and a UTC time window. The default covers seven days starting today."),
            _ => (operation.Summary, operation.Description)
        };
        return Task.CompletedTask;
    });
});

builder.Services.AddMaintenanceAuth(builder.Configuration);

// App Service provides persistent HOME storage; keep mutable JSON outside the deployed package.
var dataDirectory = builder.Configuration["Maintenance:DataDirectory"];
if (string.IsNullOrWhiteSpace(dataDirectory))
{
    var home = Environment.GetEnvironmentVariable("HOME");
    dataDirectory = !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("WEBSITE_SITE_NAME"))
        && !string.IsNullOrWhiteSpace(home)
        ? Path.Combine(home, "data", "maintenance")
        : Path.Combine(builder.Environment.ContentRootPath, "Data");
}
string DataFile(string name) => Path.Combine(dataDirectory, name);

// MNT-01: Store interventions in Data/interventions.json.
builder.Services.AddSingleton(_ =>
    new InterventionService(DataFile("interventions.json")));

// REG-01 / REG-02: Property Registry mock.
builder.Services.AddSingleton<IPropertyRegistry>(_ => new MockPropertyRegistry());

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowFrontend", policy =>
    {
        policy
            .WithOrigins("http://localhost:5173")
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});

// ESV-01 / ESV-02: Incident reports received from E-services.
builder.Services.AddSingleton(sp => new IncidentReportService(
    sp.GetRequiredService<InterventionService>(),
    DataFile("incident-reports.json")));

// TEC-05: Audit history.
builder.Services.AddSingleton(_ => new AuditService(DataFile("audit.json")));

// TEC-03: Enable the live Budget client when a Finance base URL is configured.
var financeUrl = builder.Configuration["Budget:BaseUrl"];

if (!string.IsNullOrWhiteSpace(financeUrl))
{
    var financeAddress = new Uri(financeUrl.TrimEnd('/') + "/", UriKind.Absolute);

    builder.Services.AddHttpClient(nameof(FinanceBudgetClient), client =>
    {
        client.BaseAddress = financeAddress;
        client.Timeout = TimeSpan.FromSeconds(12);
    });

    builder.Services.AddSingleton<FinanceBudgetClient>();
}

// The hub uses the Budget mock when no live client is registered.
var transportBaseUrl = builder.Configuration["PublicTransport:BaseUrl"]
    ?? "https://rg-public-transport.azurewebsites.net/api/transport/v1/";
if (!Uri.TryCreate(transportBaseUrl, UriKind.Absolute, out var publicTransportAddress) ||
    publicTransportAddress.Scheme != Uri.UriSchemeHttps || publicTransportAddress.UserInfo.Length > 0)
    throw new InvalidOperationException("PublicTransport:BaseUrl must be an HTTPS URL without credentials.");
builder.Services.AddHttpClient<PublicTransportReadClient>(http =>
{
    http.BaseAddress = new Uri(transportBaseUrl.TrimEnd('/') + "/");
    http.Timeout = TimeSpan.FromSeconds(12);
});
// A Registration-issued integration token enables Public Transport; no token is stored in source.
var transportToken = builder.Configuration["PublicTransport:AccessToken"];
if (!string.IsNullOrWhiteSpace(transportToken))
{
    builder.Services.AddHttpClient(nameof(PublicTransportClient), http =>
    {
        http.BaseAddress = new Uri(transportBaseUrl.TrimEnd('/') + "/");
        http.Timeout = TimeSpan.FromSeconds(12);
    });
    builder.Services.AddSingleton<PublicTransportClient>(sp =>
        new PublicTransportClient(sp.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(PublicTransportClient)), transportToken));
}
builder.Services.AddSingleton(sp =>
    ExternalServiceHub.Create(sp.GetService<FinanceBudgetClient>(), sp.GetService<PublicTransportClient>()));

builder.Services.AddSingleton<IStaffDirectory>(_ => new MockStaffDirectory());
// Staff/HR publishes anonymous reads. Keep its staff numbers separate from demo technician IDs.
var staffHrUrl = builder.Configuration["StaffHr:BaseUrl"];
if (!string.IsNullOrWhiteSpace(staffHrUrl) &&
    (!Uri.TryCreate(staffHrUrl, UriKind.Absolute, out var staffHrAddress) ||
     staffHrAddress.Scheme != Uri.UriSchemeHttps || staffHrAddress.UserInfo.Length > 0))
    throw new InvalidOperationException("StaffHr:BaseUrl must be an HTTPS URL without credentials.");
builder.Services.AddHttpClient<StaffHrClient>(http =>
{
    if (!string.IsNullOrWhiteSpace(staffHrUrl))
        http.BaseAddress = new Uri(staffHrUrl.TrimEnd('/') + "/");
    http.Timeout = TimeSpan.FromSeconds(30);
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { UseCookies = false });
builder.Services.AddSingleton<ITransitService>(_ => new MockTransitService());

// TEC-04: Exchange log and retries.
builder.Services.AddSingleton(sp => new ExchangeService(
    sp.GetRequiredService<ExternalServiceHub>(),
    DataFile("exchanges.json")));

// BUD-04: Optionally require budget approval before starting work.
builder.Services.AddSingleton(_ => new BudgetPolicy
{
    RequireApprovalToStart =
        builder.Configuration.GetValue("Budget:RequireApprovalToStart", false)
});

// ESV-03 / ESV-04 / ESV-05: Weather alerts.
builder.Services.AddSingleton(sp => new WeatherAlertService(
    sp.GetRequiredService<InterventionService>(),
    sp.GetRequiredService<AuditService>(),
    sp.GetRequiredService<ExchangeService>(),
    DataFile("weather-alerts.json")));

// BUD-01 through BUD-05: Estimates, funding requests, decisions, and comparisons.
builder.Services.AddSingleton(sp => new BudgetService(
    sp.GetRequiredService<InterventionService>(),
    sp.GetRequiredService<ExchangeService>(),
    sp.GetRequiredService<AuditService>(),
    sp.GetService<FinanceBudgetClient>()));

// SEC-01 / SEC-02: Security assistance requests.
builder.Services.AddSingleton(sp => new SecurityService(
    sp.GetRequiredService<InterventionService>(),
    sp.GetRequiredService<ExchangeService>(),
    sp.GetRequiredService<AuditService>(),
    DataFile("security-requests.json")));

// ESV-06 / SEC-03 / TRP-02 / REG-04: Outbound notices.
builder.Services.AddSingleton(sp => new NoticeService(
    sp.GetRequiredService<InterventionService>(),
    sp.GetRequiredService<ExchangeService>(),
    DataFile("notices.json")));

// TRP-03: Transit diversions.
builder.Services.AddSingleton(sp => new TransitDiversionService(
    sp.GetRequiredService<InterventionService>(),
    sp.GetRequiredService<ExchangeService>(),
    DataFile("route-diversions.json")));

var app = builder.Build();

// Subscribe to successful exchange retries when the application starts.
app.Services.GetRequiredService<BudgetService>();
app.Services.GetRequiredService<SecurityService>();

app.UseCors("AllowFrontend");

if (app.Environment.IsDevelopment() || app.Configuration.GetValue("OpenApi:Enabled", false))
{
    app.MapOpenApi();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/openapi/v1.json", "Maintenance API v1");
        options.DocumentTitle = "Maintenance API documentation";
    });
}

app.UseHttpsRedirection();
app.UseDefaultFiles();
app.UseStaticFiles();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapFallbackToFile("index.html");
app.Run();
