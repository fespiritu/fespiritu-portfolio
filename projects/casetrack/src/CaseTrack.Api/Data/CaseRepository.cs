using System.Data;
using Dapper;
using Microsoft.Data.SqlClient;

namespace CaseTrack.Api.Data;

/// <summary>
/// Every database call is a stored procedure with typed parameters: the API has no inline SQL and,
/// in production, only needs EXECUTE on the app and rpt schemas.
/// </summary>
public sealed class CaseRepository(IConfiguration configuration)
{
    private readonly string _connectionString = configuration.GetConnectionString("CaseTrack")
        ?? throw new InvalidOperationException("ConnectionStrings:CaseTrack is not set.");

    private SqlConnection Open() => new(_connectionString);

    public async Task<Lookups> LookupsAsync(CancellationToken ct)
    {
        await using var db = Open();
        using var grid = await db.QueryMultipleAsync(new CommandDefinition("app.usp_Lookups", commandType: CommandType.StoredProcedure, cancellationToken: ct));
        return new Lookups(
            (await grid.ReadAsync<Office>()).AsList(),
            (await grid.ReadAsync<BenefitProgram>()).AsList(),
            (await grid.ReadAsync<Status>()).AsList());
    }

    public async Task<SearchResult> SearchAsync(SearchRequest r, CancellationToken ct)
    {
        var page = r.Page ?? 1;
        var pageSize = r.PageSize ?? 25;
        await using var db = Open();
        var rows = (await db.QueryAsync<SearchRow>(new CommandDefinition(
            "app.usp_Application_Search",
            new
            {
                Search = string.IsNullOrWhiteSpace(r.Search) ? null : r.Search.Trim(),
                OfficeCode = Blank(r.Office),
                ProgramCode = Blank(r.Program),
                StatusCode = Blank(r.Status),
                SubmittedFrom = r.SubmittedFrom?.ToDateTime(TimeOnly.MinValue),
                SubmittedTo = r.SubmittedTo?.ToDateTime(TimeOnly.MinValue),
                OverdueOnly = r.OverdueOnly ?? false,
                SortBy = r.Sort ?? "SubmittedOn",
                SortDesc = r.Descending ?? true,
                Page = page,
                PageSize = pageSize,
            },
            commandType: CommandType.StoredProcedure,
            cancellationToken: ct))).AsList();

        return new SearchResult(rows.Select(x => x.ToRow()).ToList(), rows.FirstOrDefault()?.TotalCount ?? 0, page, pageSize);
    }

    public async Task<ApplicationDetail?> GetAsync(int id, CancellationToken ct)
    {
        await using var db = Open();
        using var grid = await db.QueryMultipleAsync(new CommandDefinition(
            "app.usp_Application_Get", new { ApplicationId = id }, commandType: CommandType.StoredProcedure, cancellationToken: ct));

        var row = await grid.ReadSingleOrDefaultAsync<DetailRow>();
        if (row is null)
        {
            return null;
        }

        var history = (await grid.ReadAsync<HistoryEntry>()).AsList();
        var next = (await grid.ReadAsync<NextStatus>()).AsList();
        return row.ToDetail() with { History = history, NextStatuses = next };
    }

    public async Task UpdateStatusAsync(int id, StatusChange change, string changedBy, CancellationToken ct)
    {
        await using var db = Open();
        await db.ExecuteAsync(new CommandDefinition(
            "app.usp_Application_UpdateStatus",
            new
            {
                ApplicationId = id,
                change.ToStatus,
                change.Note,
                ChangedBy = changedBy,
                RowVer = Convert.FromBase64String(change.RowVersion),
            },
            commandType: CommandType.StoredProcedure,
            cancellationToken: ct));
    }

    public async Task<IReadOnlyList<CaseAgingRow>> CaseAgingAsync(string office, DateOnly from, DateOnly to, CancellationToken ct)
    {
        await using var db = Open();
        return (await db.QueryAsync<CaseAgingRow>(new CommandDefinition(
            "rpt.usp_Report_CaseAging",
            new { OfficeCode = office, SubmittedFrom = from.ToDateTime(TimeOnly.MinValue), SubmittedTo = to.ToDateTime(TimeOnly.MinValue) },
            commandType: CommandType.StoredProcedure,
            cancellationToken: ct))).AsList();
    }

    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private sealed record SearchRow(
        int ApplicationId, string CaseNumber, string ApplicantName, string ProgramCode, string ProgramName,
        string OfficeCode, string OfficeName, string StatusCode, string StatusName, DateTime SubmittedOn,
        DateTime? DecidedOn, int DaysOpen, DateTime DueOn, bool IsOverdue, string? CaseworkerName, int TotalCount)
    {
        public ApplicationRow ToRow() => new(ApplicationId, CaseNumber, ApplicantName, ProgramCode, ProgramName,
            OfficeCode, OfficeName, StatusCode, StatusName, SubmittedOn, DecidedOn, DaysOpen, DueOn, IsOverdue, CaseworkerName);
    }

    private sealed record DetailRow(
        int ApplicationId, string CaseNumber, string FirstName, string LastName, string Ssn, DateTime DateOfBirth,
        string? Email, string ZipCode, string ProgramCode, string ProgramName, short ProcessingDays, string OfficeCode,
        string OfficeName, string StatusCode, string StatusName, bool IsFinal, DateTime SubmittedOn, DateTime? DecidedOn,
        DateTime DueOn, byte HouseholdSize, decimal MonthlyIncome, string? CaseworkerName, byte[] RowVer)
    {
        public ApplicationDetail ToDetail() => new(ApplicationId, CaseNumber, FirstName, LastName, Ssn, DateOfBirth, Email,
            ZipCode, ProgramCode, ProgramName, ProcessingDays, OfficeCode, OfficeName, StatusCode, StatusName, IsFinal,
            SubmittedOn, DecidedOn, DueOn, HouseholdSize, MonthlyIncome, CaseworkerName, Convert.ToBase64String(RowVer));
    }
}
