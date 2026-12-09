using AppSec.Domain;

namespace AppSec.Application.Common;

public sealed record CountByLabel(string Label, int Count);

public sealed record MttrBySeverity(RiskLevel Severity, int ClosedCount, decimal? MeanDays);

/// <summary>Everything the dashboard shows, read in one round trip from <c>dbo.usp_Dashboard_Metrics</c>.</summary>
public sealed record DashboardMetricsDto(
    int TotalFindings,
    int CriticalFindings,
    int OpenFindings,
    int FalsePositives,
    int SlaBreaches,
    decimal? MeanTimeToRemediateDays,
    int ClosedLast90Days,
    IReadOnlyList<CountByLabel> BySeverity,
    IReadOnlyList<CountByLabel> ByPriority,
    IReadOnlyList<CountByLabel> ByStatus,
    IReadOnlyList<CountByLabel> ByOwasp2021,
    IReadOnlyList<CountByLabel> ByOwasp2025,
    IReadOnlyList<CountByLabel> OpenAging,
    IReadOnlyList<MttrBySeverity> MttrBySeverity,
    DateTimeOffset AsOf);
