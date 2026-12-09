using AppSec.Domain;
using AppSec.Domain.Risk;

namespace AppSec.Application.Findings;

public sealed record FindingListItemDto(
    int Id,
    string Key,
    string Title,
    string Scanner,
    int ScannerCount,
    string Application,
    RiskLevel Severity,
    decimal CvssScore,
    RiskLevel Priority,
    decimal PriorityScore,
    bool FloorApplied,
    FindingStatus Status,
    string? AssignedTeam,
    DateTimeOffset FirstSeen,
    int Cwe,
    string Owasp2021,
    string Owasp2025,
    bool IsRealScan,
    DateTimeOffset SlaDueDate,
    bool SlaBreached);

public sealed record FindingSourceDto(string Scanner, string ScannerType, string RuleId, string Location, DateTimeOffset FirstReported, DateTimeOffset LastReported);

public sealed record FindingHistoryDto(FindingStatus? From, FindingStatus To, string Actor, DateTimeOffset At, string Note);

public sealed record FindingDetailDto(
    FindingListItemDto Summary,
    string Description,
    string Remediation,
    string RuleId,
    string? CvssVector,
    bool ExploitAvailable,
    bool KnownExploited,
    bool InternetFacing,
    bool SensitiveData,
    string Location,
    string Fingerprint,
    DateTimeOffset LastSeen,
    DateTimeOffset? ClosedAt,
    string? TicketId,
    RiskAssessment Assessment,
    IReadOnlyList<FindingStatus> NextStatuses,
    IReadOnlyList<FindingSourceDto> Sources,
    IReadOnlyList<FindingHistoryDto> History);

public sealed record LookupItem(int Id, string Name);

public sealed record LookupsDto(
    IReadOnlyList<LookupItem> Applications,
    IReadOnlyList<LookupItem> Teams,
    IReadOnlyList<LookupItem> Scanners,
    IReadOnlyList<string> Owasp2021,
    IReadOnlyList<string> Owasp2025);
