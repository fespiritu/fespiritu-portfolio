using AppSec.Application.Common;
using AppSec.Application.Findings;
using AppSec.Application.Sarif;
using AppSec.Application.Tickets;
using AppSec.Domain;
using MediatR;
using Microsoft.Extensions.Options;

namespace AppSec.Api.Endpoints;

// Endpoints only translate HTTP to commands and queries. Every rule lives in the domain or a handler.

/// <summary>Query-string binding: every parameter optional; defaults live in <see cref="GetFindingsQuery"/>.</summary>
public sealed record FindingsQueryString(
    string? Search,
    int? ApplicationId,
    int? ScannerId,
    RiskLevel? Severity,
    RiskLevel? Priority,
    FindingStatus? Status,
    bool? OpenOnly,
    string? Owasp,
    FindingSort? Sort,
    bool? Descending,
    int? Page,
    int? PageSize)
{
    private static readonly GetFindingsQuery Defaults = new();

    public GetFindingsQuery ToQuery() => new()
    {
        Search = Search,
        ApplicationId = ApplicationId,
        ScannerId = ScannerId,
        Severity = Severity,
        Priority = Priority,
        Status = Status,
        OpenOnly = OpenOnly,
        Owasp = Owasp,
        Sort = Sort ?? Defaults.Sort,
        Descending = Descending ?? Defaults.Descending,
        Page = Page ?? Defaults.Page,
        PageSize = PageSize ?? Defaults.PageSize,
    };
}

public sealed record NoteBody(string? Note);
public sealed record JustificationBody(string Justification);
public sealed record AssignBody(int TeamId);
public sealed record CloseBody(VerificationMethod Method, string Evidence);
public sealed record ReasonBody(string Reason);

public static class FindingEndpoints
{
    public static void MapFindingEndpoints(this IEndpointRouteBuilder routes)
    {
        var g = routes.MapGroup("/api/findings").WithTags("Findings");

        g.MapGet("/", (ISender m, [AsParameters] FindingsQueryString q, CancellationToken ct) => m.Send(q.ToQuery(), ct))
            .WithSummary("Findings, filtered, sorted and paged. Default order: highest priority first.");

        g.MapGet("/{id:int}", (ISender m, int id, CancellationToken ct) => m.Send(new GetFindingByIdQuery(id), ct))
            .WithSummary("One finding with its score breakdown, sources, history and allowed next statuses.");

        g.MapPost("/{id:int}/validate", Run((int id, NoteBody b) => new ValidateFindingCommand(id, b.Note)));
        g.MapPost("/{id:int}/false-positive", Run((int id, JustificationBody b) => new MarkFalsePositiveCommand(id, b.Justification)));
        g.MapPost("/{id:int}/assign", Run((int id, AssignBody b) => new AssignFindingCommand(id, b.TeamId)));
        g.MapPost("/{id:int}/start-remediation", Run((int id, NoteBody b) => new StartRemediationCommand(id, b.Note)));
        g.MapPost("/{id:int}/close", Run((int id, CloseBody b) => new CloseFindingCommand(id, b.Method, b.Evidence)));
        g.MapPost("/{id:int}/reopen", Run((int id, ReasonBody b) => new ReopenFindingCommand(id, b.Reason)));

        g.MapPost("/{id:int}/ticket", (ISender m, int id, CancellationToken ct) => m.Send(new CreateTicketCommand(id), ct))
            .WithSummary("Builds a remediation work item (Markdown + JSON). Nothing is sent to an external tracker.");
    }

    /// <summary>Send the command, then return the updated finding so the UI redraws from server truth.</summary>
    private static Func<ISender, int, TBody, CancellationToken, Task<FindingDetailDto>> Run<TBody>(Func<int, TBody, IRequest> build) =>
        async (m, id, body, ct) =>
        {
            await m.Send(build(id, body), ct);
            return await m.Send(new GetFindingByIdQuery(id), ct);
        };
}

public static class DashboardEndpoints
{
    public static void MapDashboardEndpoints(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/api/dashboard", (ISender m, CancellationToken ct) => m.Send(new GetDashboardMetricsQuery(), ct))
            .WithTags("Dashboard");

        routes.MapGet("/api/lookups", (ISender m, CancellationToken ct) => m.Send(new GetLookupsQuery(), ct))
            .WithTags("Dashboard");

        routes.MapGet("/api/risk-policy", (IOptions<TriageOptions> o) => new { o.Value.Risk, o.Value.Sla })
            .WithTags("Dashboard")
            .WithSummary("The weights, thresholds, floor and SLA days the scores are computed with.");
    }
}

public static class ImportEndpoints
{
    public static void MapImportEndpoints(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/api/imports/sarif", async (ISender m, int applicationId, IFormFile file, CancellationToken ct) =>
            {
                if (file.Length > ImportSarifValidator.MaxBytes)
                {
                    return Results.Problem(statusCode: 413, title: "File too large", detail: "SARIF files over 10 MB are not accepted.");
                }

                using var reader = new StreamReader(file.OpenReadStream());
                var json = await reader.ReadToEndAsync(ct);
                return Results.Ok(await m.Send(new ImportSarifCommand(applicationId, json, Path.GetFileName(file.FileName)), ct));
            })
            .WithTags("Imports")
            .WithSummary("Imports a SARIF 2.1.0 scan for one application: new findings, merges, reopens and rescan-verified closures.")
            .DisableAntiforgery() // JSON API without cookie auth: no ambient credentials to forge.
            .RequireRateLimiting("imports");
    }
}
