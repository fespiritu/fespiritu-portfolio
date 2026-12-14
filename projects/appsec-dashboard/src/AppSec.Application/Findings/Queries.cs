using AppSec.Application.Common;
using AppSec.Domain;
using AppSec.Domain.Entities;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AppSec.Application.Findings;

public enum FindingSort
{
    Priority,
    Severity,
    Cvss,
    FirstSeen,
    Status,
    Application,
    Title,
}

public sealed record GetFindingsQuery : IRequest<PagedResult<FindingListItemDto>>
{
    public string? Search { get; init; }
    public int? ApplicationId { get; init; }
    public int? ScannerId { get; init; }
    public RiskLevel? Severity { get; init; }
    public RiskLevel? Priority { get; init; }
    public FindingStatus? Status { get; init; }
    public bool? OpenOnly { get; init; }
    public string? Owasp { get; init; }
    public FindingSort Sort { get; init; } = FindingSort.Priority;
    public bool Descending { get; init; } = true;
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 25;
}

public sealed class GetFindingsQueryValidator : AbstractValidator<GetFindingsQuery>
{
    public GetFindingsQueryValidator()
    {
        RuleFor(q => q.Page).GreaterThanOrEqualTo(1);
        RuleFor(q => q.PageSize).InclusiveBetween(1, 100);
        RuleFor(q => q.Search).MaximumLength(100);
        RuleFor(q => q.Owasp).MaximumLength(80);
    }
}

public sealed class GetFindingsHandler(IAppSecDbContext db, IOptions<TriageOptions> options, TimeProvider clock)
    : IRequestHandler<GetFindingsQuery, PagedResult<FindingListItemDto>>
{
    public async Task<PagedResult<FindingListItemDto>> Handle(GetFindingsQuery q, CancellationToken ct)
    {
        IQueryable<Finding> query = db.Findings.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var term = q.Search.Trim();
            query = query.Where(f => f.Title.Contains(term) || f.Location.Contains(term) || f.RuleId.Contains(term));
        }

        if (q.ApplicationId is { } appId) query = query.Where(f => f.ApplicationId == appId);
        if (q.ScannerId is { } scannerId) query = query.Where(f => f.Sources.Any(s => s.ScannerId == scannerId));
        if (q.Severity is { } severity) query = query.Where(f => f.Severity == severity);
        if (q.Priority is { } priority) query = query.Where(f => f.Priority == priority);
        if (q.Status is { } status) query = query.Where(f => f.Status == status);
        if (q.OpenOnly == true) query = query.Where(f => f.Status != FindingStatus.Closed && f.Status != FindingStatus.FalsePositive);
        if (!string.IsNullOrWhiteSpace(q.Owasp)) query = query.Where(f => f.Owasp2021 == q.Owasp || f.Owasp2025 == q.Owasp);

        query = (q.Sort, q.Descending) switch
        {
            // Level first: the severity floor can lift a finding above its raw score's band.
            (FindingSort.Priority, true) => query.OrderByDescending(f => f.Priority).ThenByDescending(f => f.PriorityScore).ThenBy(f => f.Id),
            (FindingSort.Priority, false) => query.OrderBy(f => f.Priority).ThenBy(f => f.PriorityScore).ThenBy(f => f.Id),
            (FindingSort.Severity, true) => query.OrderByDescending(f => f.Severity).ThenByDescending(f => f.CvssScore),
            (FindingSort.Severity, false) => query.OrderBy(f => f.Severity).ThenBy(f => f.CvssScore),
            (FindingSort.Cvss, true) => query.OrderByDescending(f => f.CvssScore).ThenBy(f => f.Id),
            (FindingSort.Cvss, false) => query.OrderBy(f => f.CvssScore).ThenBy(f => f.Id),
            (FindingSort.FirstSeen, true) => query.OrderByDescending(f => f.FirstSeen),
            (FindingSort.FirstSeen, false) => query.OrderBy(f => f.FirstSeen),
            (FindingSort.Status, true) => query.OrderByDescending(f => f.Status).ThenBy(f => f.Id),
            (FindingSort.Status, false) => query.OrderBy(f => f.Status).ThenBy(f => f.Id),
            (FindingSort.Application, true) => query.OrderByDescending(f => f.Application.Name).ThenByDescending(f => f.Priority).ThenByDescending(f => f.PriorityScore),
            (FindingSort.Application, false) => query.OrderBy(f => f.Application.Name).ThenByDescending(f => f.Priority).ThenByDescending(f => f.PriorityScore),
            (FindingSort.Title, true) => query.OrderByDescending(f => f.Title),
            _ => query.OrderBy(f => f.Title),
        };

        var total = await query.CountAsync(ct);
        var rows = await query
            .Skip((q.Page - 1) * q.PageSize)
            .Take(q.PageSize)
            .Select(FindingProjections.ListRow)
            .ToListAsync(ct);

        var now = clock.GetUtcNow();
        var sla = options.Value.Sla;
        var items = rows.Select(r => FindingProjections.ToDto(r, sla, now)).ToList();
        return new PagedResult<FindingListItemDto>(items, q.Page, q.PageSize, total);
    }
}

public sealed record GetFindingByIdQuery(int Id) : IRequest<FindingDetailDto>;

public sealed class GetFindingByIdHandler(IAppSecDbContext db, IOptions<TriageOptions> options, TimeProvider clock)
    : IRequestHandler<GetFindingByIdQuery, FindingDetailDto>
{
    public async Task<FindingDetailDto> Handle(GetFindingByIdQuery q, CancellationToken ct)
    {
        var f = await db.Findings
            .AsNoTracking()
            .Include(x => x.Application)
            .Include(x => x.AssignedTeam)
            .Include(x => x.Sources).ThenInclude(s => s.Scanner)
            .Include(x => x.History)
            .FirstOrDefaultAsync(x => x.Id == q.Id, ct)
            ?? throw new NotFoundException("Finding", q.Id);

        return FindingProjections.ToDetail(f, options.Value, clock.GetUtcNow());
    }
}

public sealed record GetLookupsQuery : IRequest<LookupsDto>;

public sealed class GetLookupsHandler(IAppSecDbContext db) : IRequestHandler<GetLookupsQuery, LookupsDto>
{
    public async Task<LookupsDto> Handle(GetLookupsQuery request, CancellationToken ct)
    {
        var apps = await db.Applications.AsNoTracking().OrderBy(a => a.Name).Select(a => new LookupItem(a.Id, a.Name)).ToListAsync(ct);
        var teams = await db.Teams.AsNoTracking().OrderBy(t => t.Name).Select(t => new LookupItem(t.Id, t.Name)).ToListAsync(ct);
        var scanners = await db.Scanners.AsNoTracking().OrderBy(s => s.Name).Select(s => new LookupItem(s.Id, s.Name)).ToListAsync(ct);
        var owasp2021 = await db.Findings.AsNoTracking().Select(f => f.Owasp2021).Distinct().OrderBy(x => x).ToListAsync(ct);
        var owasp2025 = await db.Findings.AsNoTracking().Select(f => f.Owasp2025).Distinct().OrderBy(x => x).ToListAsync(ct);
        return new LookupsDto(apps, teams, scanners, owasp2021, owasp2025);
    }
}

public sealed record GetDashboardMetricsQuery : IRequest<DashboardMetricsDto>;

public sealed class GetDashboardMetricsHandler(IDashboardMetricsReader reader, IOptions<TriageOptions> options, TimeProvider clock)
    : IRequestHandler<GetDashboardMetricsQuery, DashboardMetricsDto>
{
    public Task<DashboardMetricsDto> Handle(GetDashboardMetricsQuery request, CancellationToken ct) =>
        reader.ReadAsync(options.Value.Sla, clock.GetUtcNow(), ct);
}

/// <summary>Shapes findings into DTOs. The list projection is translated to SQL; nothing is loaded that the table does not show.</summary>
internal static class FindingProjections
{
    internal sealed record ListRowData(
        int Id, string Title, string FirstScanner, int ScannerCount, string Application, RiskLevel Severity, decimal Cvss,
        RiskLevel Priority, decimal PriorityScore, bool FloorApplied, FindingStatus Status, string? Team,
        DateTimeOffset FirstSeen, int Cwe, string Owasp2021, string Owasp2025, bool IsRealScan);

    internal static readonly System.Linq.Expressions.Expression<Func<Finding, ListRowData>> ListRow = f => new ListRowData(
        f.Id,
        f.Title,
        f.Sources.OrderBy(s => s.FirstReported).Select(s => s.Scanner.Name).FirstOrDefault() ?? "",
        f.Sources.Count,
        f.Application.Name,
        f.Severity,
        f.CvssScore,
        f.Priority,
        f.PriorityScore,
        f.FloorApplied,
        f.Status,
        f.AssignedTeam != null ? f.AssignedTeam.Name : null,
        f.FirstSeen,
        f.Cwe,
        f.Owasp2021,
        f.Owasp2025,
        f.IsRealScan);

    internal static FindingListItemDto ToDto(ListRowData r, SlaPolicy sla, DateTimeOffset now)
    {
        var due = r.FirstSeen.AddDays(sla.DaysFor(r.Priority));
        return new FindingListItemDto(
            r.Id, $"APPSEC-{r.Id}", r.Title, r.FirstScanner, r.ScannerCount, r.Application, r.Severity, r.Cvss, r.Priority,
            r.PriorityScore, r.FloorApplied, r.Status, r.Team, r.FirstSeen, r.Cwe, r.Owasp2021, r.Owasp2025, r.IsRealScan,
            due, TriageWorkflow.IsOpen(r.Status) && now > due);
    }

    internal static FindingDetailDto ToDetail(Finding f, TriageOptions options, DateTimeOffset now)
    {
        var assessment = Domain.Risk.RiskScoringEngine.Assess(f.RiskInputs, options.Risk);
        var sources = f.Sources.OrderBy(s => s.FirstReported).ToList();
        var row = new ListRowData(
            f.Id, f.Title, sources.FirstOrDefault()?.Scanner.Name ?? "", sources.Count, f.Application.Name, f.Severity, f.CvssScore,
            f.Priority, f.PriorityScore, f.FloorApplied, f.Status, f.AssignedTeam?.Name, f.FirstSeen, f.Cwe, f.Owasp2021, f.Owasp2025, f.IsRealScan);

        return new FindingDetailDto(
            ToDto(row, options.Sla, now),
            f.Description,
            f.Remediation,
            f.RuleId,
            f.CvssVector,
            f.ExploitAvailable,
            f.KnownExploited,
            f.Application.InternetFacing,
            f.Application.HandlesSensitiveData,
            f.Location,
            f.Fingerprint,
            f.LastSeen,
            f.ClosedAt,
            f.TicketId,
            assessment,
            TriageWorkflow.NextStatuses(f.Status),
            sources.Select(s => new FindingSourceDto(s.Scanner.Name, s.Scanner.Type.ToString(), s.RuleId, s.Location, s.FirstReported, s.LastReported)).ToList(),
            f.History.OrderBy(h => h.At).ThenBy(h => h.Id).Select(h => new FindingHistoryDto(h.FromStatus, h.ToStatus, h.Actor, h.At, h.Note)).ToList());
    }
}
