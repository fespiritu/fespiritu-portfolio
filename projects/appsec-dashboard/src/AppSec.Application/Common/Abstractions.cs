using AppSec.Domain;
using AppSec.Domain.Entities;
using AppSec.Domain.Risk;
using Microsoft.EntityFrameworkCore;

namespace AppSec.Application.Common;

/// <summary>The write model. Implemented by EF Core in Infrastructure.</summary>
public interface IAppSecDbContext
{
    DbSet<Finding> Findings { get; }
    DbSet<BusinessApplication> Applications { get; }
    DbSet<Team> Teams { get; }
    DbSet<Scanner> Scanners { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

/// <summary>The read model for the dashboard. Implemented with a SQL Server stored procedure.</summary>
public interface IDashboardMetricsReader
{
    Task<DashboardMetricsDto> ReadAsync(SlaPolicy sla, DateTimeOffset asOf, CancellationToken cancellationToken);
}

/// <summary>Who is acting, for the audit trail.</summary>
public interface ICurrentUser
{
    string Name { get; }
}

/// <summary>Remediation deadlines by priority, counted from FirstSeen.</summary>
public sealed record SlaPolicy
{
    public int CriticalDays { get; init; } = 15;
    public int HighDays { get; init; } = 30;
    public int MediumDays { get; init; } = 90;
    public int LowDays { get; init; } = 180;

    public int DaysFor(RiskLevel priority) => priority switch
    {
        RiskLevel.Critical => CriticalDays,
        RiskLevel.High => HighDays,
        RiskLevel.Medium => MediumDays,
        _ => LowDays,
    };
}

/// <summary>Bound from the "Triage" configuration section.</summary>
public sealed class TriageOptions
{
    public const string Section = "Triage";

    public RiskScoringPolicy Risk { get; set; } = RiskScoringPolicy.Default;
    public SlaPolicy Sla { get; set; } = new();
}

public sealed class NotFoundException(string entity, object key) : Exception($"{entity} {key} was not found.");

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount)
{
    public int TotalPages => PageSize == 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);
}
