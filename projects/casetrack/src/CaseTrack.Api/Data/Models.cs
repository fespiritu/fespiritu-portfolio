namespace CaseTrack.Api.Data;

public sealed record Office(string OfficeCode, string Name, string County);
public sealed record BenefitProgram(string ProgramCode, string Name, short ProcessingDays);
public sealed record Status(string StatusCode, string Name, bool IsFinal);
public sealed record Lookups(IReadOnlyList<Office> Offices, IReadOnlyList<BenefitProgram> Programs, IReadOnlyList<Status> Statuses);

public sealed record SearchRequest
{
    public string? Search { get; init; }
    public string? Office { get; init; }
    public string? Program { get; init; }
    public string? Status { get; init; }
    public DateOnly? SubmittedFrom { get; init; }
    public DateOnly? SubmittedTo { get; init; }
    public bool? OverdueOnly { get; init; }
    public string? Sort { get; init; }
    public bool? Descending { get; init; }
    public int? Page { get; init; }
    public int? PageSize { get; init; }
}

public sealed record ApplicationRow(
    int ApplicationId,
    string CaseNumber,
    string ApplicantName,
    string ProgramCode,
    string ProgramName,
    string OfficeCode,
    string OfficeName,
    string StatusCode,
    string StatusName,
    DateTime SubmittedOn,
    DateTime? DecidedOn,
    int DaysOpen,
    DateTime DueOn,
    bool IsOverdue,
    string? CaseworkerName);

public sealed record SearchResult(IReadOnlyList<ApplicationRow> Items, int TotalCount, int Page, int PageSize)
{
    public int TotalPages => (int)Math.Ceiling(TotalCount / (double)PageSize);
}

public sealed record HistoryEntry(string? FromStatus, string ToStatus, DateTime ChangedAt, string ChangedBy, string? Note);
public sealed record NextStatus(string StatusCode, string Name, bool RequiresNote);

/// <summary>One application. SSN, date of birth and email arrive masked by the database.</summary>
public sealed record ApplicationDetail(
    int ApplicationId,
    string CaseNumber,
    string FirstName,
    string LastName,
    string Ssn,
    DateTime DateOfBirth,
    string? Email,
    string ZipCode,
    string ProgramCode,
    string ProgramName,
    short ProcessingDays,
    string OfficeCode,
    string OfficeName,
    string StatusCode,
    string StatusName,
    bool IsFinal,
    DateTime SubmittedOn,
    DateTime? DecidedOn,
    DateTime DueOn,
    byte HouseholdSize,
    decimal MonthlyIncome,
    string? CaseworkerName,
    string RowVersion)
{
    public IReadOnlyList<HistoryEntry> History { get; init; } = [];
    public IReadOnlyList<NextStatus> NextStatuses { get; init; } = [];
}

public sealed record StatusChange(string ToStatus, string? Note, string RowVersion);

public sealed record CaseAgingRow(
    string OfficeCode,
    string OfficeName,
    string ProgramCode,
    string ProgramName,
    short ProcessingDays,
    int Received,
    int OpenCount,
    int Open_0_15,
    int Open_16_30,
    int Open_31_45,
    int Open_46_60,
    int Open_Over60,
    int OverdueOpen,
    int Decided,
    int DecidedOnTime,
    decimal? TimelinessPct,
    decimal? AvgDaysToDecision);
