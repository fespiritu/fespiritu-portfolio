using AppSec.Domain.Risk;

namespace AppSec.Domain.Entities;

/// <summary>
/// One security problem in one application, possibly reported by several scanners.
/// All status changes go through the methods below, which enforce <see cref="TriageWorkflow"/>
/// and write an audit row for every move.
/// </summary>
public sealed class Finding
{
    public const int MinJustificationLength = 20;

    private readonly List<FindingSource> _sources = [];
    private readonly List<FindingStatusHistory> _history = [];

    private Finding() { }

    public static Finding Create(
        string title,
        string description,
        BusinessApplication application,
        Scanner scanner,
        string ruleId,
        int cwe,
        string owasp2021,
        string owasp2025,
        decimal cvssScore,
        string? cvssVector,
        bool exploitAvailable,
        bool knownExploited,
        string location,
        string fingerprint,
        string remediation,
        DateTimeOffset firstSeen,
        RiskScoringPolicy policy)
    {
        if (!Cvss.IsValid(cvssScore))
        {
            throw new DomainException($"CVSS score {cvssScore} is outside 0.0–10.0.");
        }

        var finding = new Finding
        {
            Title = title,
            Description = description,
            Application = application,
            ApplicationId = application.Id,
            RuleId = ruleId,
            Cwe = cwe,
            Owasp2021 = owasp2021,
            Owasp2025 = owasp2025,
            CvssScore = cvssScore,
            CvssVector = cvssVector,
            ExploitAvailable = exploitAvailable,
            KnownExploited = knownExploited,
            Location = location,
            Fingerprint = fingerprint,
            Remediation = remediation,
            Status = FindingStatus.New,
            FirstSeen = firstSeen,
            LastSeen = firstSeen,
            IsRealScan = scanner.IsRealTool,
        };

        finding._sources.Add(new FindingSource(scanner, ruleId, location, firstSeen));
        finding._history.Add(new FindingStatusHistory(null, FindingStatus.New, $"scanner:{scanner.Name}", firstSeen, "Reported by scan."));
        finding.Rescore(policy);
        return finding;
    }

    public int Id { get; private set; }

    /// <summary>The id people say out loud and put in tickets, e.g. APPSEC-1042.</summary>
    public string Key => $"APPSEC-{Id}";

    public string Title { get; private set; } = "";
    public string Description { get; private set; } = "";
    public string Remediation { get; private set; } = "";
    public int ApplicationId { get; private set; }
    public BusinessApplication Application { get; private set; } = null!;
    public string RuleId { get; private set; } = "";
    public int Cwe { get; private set; }
    public string Owasp2021 { get; private set; } = "";
    public string Owasp2025 { get; private set; } = "";
    public decimal CvssScore { get; private set; }
    public string? CvssVector { get; private set; }
    public bool ExploitAvailable { get; private set; }
    public bool KnownExploited { get; private set; }
    public string Location { get; private set; } = "";
    public string Fingerprint { get; private set; } = "";

    public RiskLevel Severity { get; private set; }
    public decimal PriorityScore { get; private set; }
    public RiskLevel Priority { get; private set; }
    public bool FloorApplied { get; private set; }

    public FindingStatus Status { get; private set; }
    public int? AssignedTeamId { get; private set; }
    public Team? AssignedTeam { get; private set; }
    public DateTimeOffset FirstSeen { get; private set; }
    public DateTimeOffset LastSeen { get; private set; }
    public DateTimeOffset? ClosedAt { get; private set; }
    public string? TicketId { get; private set; }

    /// <summary>True when the finding came from a real scan of this repo, not seed data.</summary>
    public bool IsRealScan { get; private set; }

    public IReadOnlyList<FindingSource> Sources => _sources;
    public IReadOnlyList<FindingStatusHistory> History => _history;

    /// <summary>The inputs the priority score is computed from.</summary>
    public RiskInputs RiskInputs => new(
        CvssScore, Application.InternetFacing, Application.HandlesSensitiveData, ExploitAvailable, KnownExploited);

    public RiskAssessment Rescore(RiskScoringPolicy policy)
    {
        var assessment = RiskScoringEngine.Assess(RiskInputs, policy);
        Severity = assessment.Severity;
        PriorityScore = assessment.Score;
        Priority = assessment.Priority;
        FloorApplied = assessment.FloorApplied;
        return assessment;
    }

    public void Validate(string actor, DateTimeOffset now, string? note = null) =>
        MoveTo(FindingStatus.Validated, actor, now, note ?? "Confirmed as a true positive.");

    public void MarkFalsePositive(string justification, string actor, DateTimeOffset now)
    {
        RequireText(justification, "A false positive needs a justification another analyst can check");
        MoveTo(FindingStatus.FalsePositive, actor, now, justification.Trim());
        AssignedTeam = null;
        AssignedTeamId = null;
    }

    public void Assign(Team team, string actor, DateTimeOffset now)
    {
        MoveTo(FindingStatus.Assigned, actor, now, $"Assigned to {team.Name}.");
        AssignedTeam = team;
        AssignedTeamId = team.Id;
    }

    public void StartRemediation(string actor, DateTimeOffset now, string? note = null) =>
        MoveTo(FindingStatus.RemediationInProgress, actor, now, note ?? "Remediation started.");

    /// <summary>Closing needs proof the fix works: a clean rescan or a recorded manual check.</summary>
    public void Close(VerificationMethod method, string evidence, string actor, DateTimeOffset now)
    {
        RequireText(evidence, "Closing needs verification evidence");
        MoveTo(FindingStatus.Closed, actor, now, $"Verified by {method}: {evidence.Trim()}");
        ClosedAt = now;
    }

    public void Reopen(string reason, string actor, DateTimeOffset now)
    {
        RequireText(reason, "Reopening needs a reason");
        var target = Status switch
        {
            FindingStatus.FalsePositive => FindingStatus.New,
            FindingStatus.Closed => FindingStatus.Validated,
            _ => throw new DomainException($"Only Closed or False Positive findings can be reopened; this one is {Status}."),
        };
        MoveTo(target, actor, now, reason.Trim());
        ClosedAt = null;
    }

    /// <summary>
    /// A scan reported this fingerprint again. Updates LastSeen, records a new scanner as an extra
    /// source, and reopens a Closed finding, because the fix evidently did not hold.
    /// A False Positive stays suppressed: re-reporting it is expected.
    /// </summary>
    /// <returns>True when the finding was reopened.</returns>
    public bool ReportedAgain(Scanner scanner, string ruleId, string location, DateTimeOffset now)
    {
        LastSeen = now;
        var existing = _sources.FirstOrDefault(s =>
            ReferenceEquals(s.Scanner, scanner) || (scanner.Id != 0 && s.ScannerId == scanner.Id));
        if (existing is null)
        {
            _sources.Add(new FindingSource(scanner, ruleId, location, now));
        }
        else
        {
            existing.Seen(now);
        }

        if (Status != FindingStatus.Closed)
        {
            return false;
        }

        Reopen($"Reported again by {scanner.Name} after closure.", $"scanner:{scanner.Name}", now);
        return true;
    }

    public void LinkTicket(string ticketId)
    {
        RequireText(ticketId, "A ticket id is required", minLength: 1);
        TicketId = ticketId.Trim();
    }

    private void MoveTo(FindingStatus to, string actor, DateTimeOffset now, string note)
    {
        if (!TriageWorkflow.CanMove(Status, to))
        {
            throw new InvalidTransitionException(Status, to);
        }

        _history.Add(new FindingStatusHistory(Status, to, actor, now, note));
        Status = to;
    }

    private static void RequireText(string? value, string message, int minLength = MinJustificationLength)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Trim().Length < minLength)
        {
            throw new DomainException(minLength > 1 ? $"{message} (at least {minLength} characters)." : $"{message}.");
        }
    }
}

/// <summary>One scanner's report of a finding. A finding found by two tools has two sources.</summary>
public sealed class FindingSource
{
    private FindingSource() { }

    public FindingSource(Scanner scanner, string ruleId, string location, DateTimeOffset at)
    {
        Scanner = scanner;
        ScannerId = scanner.Id;
        RuleId = ruleId;
        Location = location;
        FirstReported = at;
        LastReported = at;
    }

    public int Id { get; private set; }
    public int FindingId { get; private set; }
    public int ScannerId { get; private set; }
    public Scanner Scanner { get; private set; } = null!;
    public string RuleId { get; private set; } = "";
    public string Location { get; private set; } = "";
    public DateTimeOffset FirstReported { get; private set; }
    public DateTimeOffset LastReported { get; private set; }

    internal void Seen(DateTimeOffset at) => LastReported = at;
}

/// <summary>Audit row: who moved a finding, when, from what to what, and why.</summary>
public sealed class FindingStatusHistory
{
    private FindingStatusHistory() { }

    public FindingStatusHistory(FindingStatus? from, FindingStatus to, string actor, DateTimeOffset at, string note)
    {
        FromStatus = from;
        ToStatus = to;
        Actor = actor;
        At = at;
        Note = note;
    }

    public int Id { get; private set; }
    public int FindingId { get; private set; }
    public FindingStatus? FromStatus { get; private set; }
    public FindingStatus ToStatus { get; private set; }
    public string Actor { get; private set; } = "";
    public DateTimeOffset At { get; private set; }
    public string Note { get; private set; } = "";
}
