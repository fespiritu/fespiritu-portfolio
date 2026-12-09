using System.Data;
using AppSec.Application.Common;
using AppSec.Domain;
using Dapper;
using Microsoft.EntityFrameworkCore;

namespace AppSec.Infrastructure.Persistence;

/// <summary>
/// Reads the dashboard with one stored-procedure call. The write side uses EF Core;
/// the read side uses hand-written SQL where aggregation is easier to read and tune in T-SQL.
/// </summary>
public sealed class DashboardMetricsReader(AppSecDbContext db) : IDashboardMetricsReader
{
    private sealed record Totals(
        int TotalFindings, int? CriticalFindings, int? OpenFindings, int? FalsePositives, int? SlaBreaches,
        decimal? MeanTimeToRemediateDays, int? ClosedLast90Days);

    private sealed record CodeCount(int Code, int Count);

    private sealed record LabelCount(string Label, int Count);

    private sealed record MttrRow(int Code, int ClosedCount, decimal? MeanDays);

    public async Task<DashboardMetricsDto> ReadAsync(SlaPolicy sla, DateTimeOffset asOf, CancellationToken ct)
    {
        var connection = db.Database.GetDbConnection();
        var command = new CommandDefinition(
            "dbo.usp_Dashboard_Metrics",
            new
            {
                AsOf = asOf,
                SlaCritical = sla.CriticalDays,
                SlaHigh = sla.HighDays,
                SlaMedium = sla.MediumDays,
                SlaLow = sla.LowDays,
            },
            commandType: CommandType.StoredProcedure,
            commandTimeout: 30,
            cancellationToken: ct);

        await using var grid = await connection.QueryMultipleAsync(command);
        var totals = await grid.ReadSingleAsync<Totals>();
        var bySeverity = await grid.ReadAsync<CodeCount>();
        var byPriority = await grid.ReadAsync<CodeCount>();
        var byStatus = await grid.ReadAsync<CodeCount>();
        var owasp2021 = await grid.ReadAsync<LabelCount>();
        var owasp2025 = await grid.ReadAsync<LabelCount>();
        var aging = await grid.ReadAsync<LabelCount>();
        var mttr = await grid.ReadAsync<MttrRow>();

        return new DashboardMetricsDto(
            totals.TotalFindings,
            totals.CriticalFindings ?? 0,
            totals.OpenFindings ?? 0,
            totals.FalsePositives ?? 0,
            totals.SlaBreaches ?? 0,
            totals.MeanTimeToRemediateDays,
            totals.ClosedLast90Days ?? 0,
            Levels(bySeverity),
            Levels(byPriority),
            Enum.GetValues<FindingStatus>()
                .Select(s => new CountByLabel(s.ToString(), byStatus.FirstOrDefault(r => r.Code == (int)s)?.Count ?? 0))
                .ToList(),
            owasp2021.Select(r => new CountByLabel(r.Label, r.Count)).ToList(),
            owasp2025.Select(r => new CountByLabel(r.Label, r.Count)).ToList(),
            aging.Select(r => new CountByLabel(r.Label, r.Count)).ToList(),
            mttr.OrderByDescending(r => r.Code).Select(r => new MttrBySeverity((RiskLevel)r.Code, r.ClosedCount, r.MeanDays)).ToList(),
            asOf);
    }

    /// <summary>Critical first, and every level present even when its count is zero, so charts keep their shape.</summary>
    private static List<CountByLabel> Levels(IEnumerable<CodeCount> rows)
    {
        var list = rows.ToList();
        return new[] { RiskLevel.Critical, RiskLevel.High, RiskLevel.Medium, RiskLevel.Low }
            .Select(l => new CountByLabel(l.ToString(), list.FirstOrDefault(r => r.Code == (int)l)?.Count ?? 0))
            .ToList();
    }
}
