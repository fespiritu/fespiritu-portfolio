using System.Threading.RateLimiting;
using CaseTrack.Api;
using CaseTrack.Api.Data;
using CaseTrack.Api.Reporting;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<SqlProblemHandler>();
builder.Services.AddOpenApi();
builder.Services.AddSingleton<CaseRepository>();
builder.Services.Configure<ReportServerOptions>(builder.Configuration.GetSection("ReportServer"));
builder.Services.AddHttpClient<ReportServerClient>(c => c.Timeout = TimeSpan.FromSeconds(30))
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { UseDefaultCredentials = true });
builder.Services.AddOutputCache(o => o.AddPolicy("report", p => p.Expire(TimeSpan.FromMinutes(5)).SetVaryByQuery("office", "from", "to")));
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("reports", http => RateLimitPartition.GetFixedWindowLimiter(
        http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }));
});
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
    .WithOrigins(builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? [])
    .WithMethods("GET", "PUT")
    .WithHeaders("Content-Type", "X-Caseworker")));
builder.Services.AddHealthChecks().AddCheck<SqlHealthCheck>("sql", tags: ["ready"]);

var app = builder.Build();

// Numbered T-SQL migrations (database/migrations) are applied on start in Development, or on demand:
//   dotnet run --project src/CaseTrack.Api -- --migrate-only
if (app.Configuration.GetValue<bool>("Database:Migrate") || args.Contains("--migrate-only"))
{
    DatabaseMigrator.Migrate(app.Configuration.GetConnectionString("CaseTrack")!, app.Logger);
    if (args.Contains("--migrate-only"))
    {
        return;
    }
}

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseSecurityHeaders();
app.UseCors();
app.UseRateLimiter();
app.UseOutputCache();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = c => c.Tags.Contains("ready") });

var api = app.MapGroup("/api");

api.MapGet("/lookups", (CaseRepository db, CancellationToken ct) => db.LookupsAsync(ct));

api.MapGet("/applications", async (CaseRepository db, [AsParameters] SearchRequest q, CancellationToken ct) =>
{
    var errors = Validation.Search(q);
    return errors.Count > 0 ? Results.ValidationProblem(errors) : Results.Ok(await db.SearchAsync(q, ct));
});

api.MapGet("/applications/{id:int}", async (CaseRepository db, int id, CancellationToken ct) =>
    await db.GetAsync(id, ct) is { } detail ? Results.Ok(detail) : Results.NotFound());

api.MapPut("/applications/{id:int}/status", async (CaseRepository db, HttpContext http, int id, StatusChange change, CancellationToken ct) =>
{
    var errors = Validation.StatusChange(change);
    if (errors.Count > 0)
    {
        return Results.ValidationProblem(errors);
    }

    await db.UpdateStatusAsync(id, change, Validation.Caseworker(http), ct);
    return Results.Ok(await db.GetAsync(id, ct));
});

api.MapGet("/reports/case-aging", async (CaseRepository db, string? office, DateOnly? from, DateOnly? to, CancellationToken ct) =>
{
    var (o, f, t, errors) = Validation.ReportParameters(office, from, to);
    return errors.Count > 0 ? Results.ValidationProblem(errors) : Results.Ok(await db.CaseAgingAsync(o, f, t, ct));
});

// The live SSRS report: rendered by the report server, server-side, and streamed back as a PDF.
api.MapGet("/reports/case-aging.pdf", async (ReportServerClient ssrs, string? office, DateOnly? from, DateOnly? to, CancellationToken ct) =>
    {
        if (!ssrs.IsConfigured)
        {
            return Results.Problem(statusCode: 503, title: "Report server not configured",
                detail: "Set ReportServer:ReportServerUrl to render the SSRS report. The web page shows the same data from the same procedure.");
        }

        var (o, f, t, errors) = Validation.ReportParameters(office, from, to);
        if (errors.Count > 0)
        {
            return Results.ValidationProblem(errors);
        }

        var pdf = await ssrs.RenderCaseAgingPdfAsync(o, f, t, ct);
        return Results.File(pdf, "application/pdf", $"case-aging-{o}-{f:yyyyMMdd}-{t:yyyyMMdd}.pdf");
    })
    .RequireRateLimiting("reports")
    .CacheOutput("report");

app.Run();

public partial class Program;
