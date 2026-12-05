using Maintenance.Api.Integration;
using Maintenance.Api.Models;
using Maintenance.Api.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddOpenApi();

string DataFile(string name) =>
    Path.Combine(builder.Environment.ContentRootPath, "Data", name);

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
builder.Services.AddSingleton(sp =>
    ExternalServiceHub.Create(sp.GetService<FinanceBudgetClient>()));

builder.Services.AddSingleton<IStaffDirectory>(_ => new MockStaffDirectory());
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

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();
app.MapControllers();
app.Run();