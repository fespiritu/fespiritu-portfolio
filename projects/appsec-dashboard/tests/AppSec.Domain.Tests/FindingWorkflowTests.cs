using AppSec.Domain;
using AppSec.Domain.Entities;
using AppSec.Domain.Risk;

namespace AppSec.Domain.Tests;

public class FindingWorkflowTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 1, 9, 0, 0, TimeSpan.Zero);
    private const string Analyst = "analyst@example.test";
    private const string GoodJustification = "Query uses a parameterized command; the flagged input never reaches SQL text.";

    private static readonly Team AppTeam = new("Payments Team", "payments@example.test");
    private static readonly Scanner Sast = new("Checkmarx", ScannerType.Sast, isRealTool: false);
    private static readonly Scanner Sca = new("Snyk", ScannerType.Sca, isRealTool: false);

    private static Finding NewFinding(bool internetFacing = true) => Finding.Create(
        title: "SQL Injection",
        description: "User input concatenated into a SQL command.",
        application: new BusinessApplication("Benefits Portal", internetFacing, handlesSensitiveData: true, AppTeam),
        scanner: Sast,
        ruleId: "SQL_Injection",
        cwe: 89,
        owasp2021: "A03:2021 Injection",
        owasp2025: "A05:2025 Injection",
        cvssScore: 9.1m,
        cvssVector: null,
        exploitAvailable: true,
        knownExploited: false,
        location: "src/Search.cs:42",
        fingerprint: Fingerprint.ForCode(1, 89, "src/Search.cs:42"),
        remediation: "Use parameterized queries.",
        firstSeen: T0,
        policy: RiskScoringPolicy.Default);

    public static TheoryData<FindingStatus, FindingStatus> AllowedMoves()
    {
        var data = new TheoryData<FindingStatus, FindingStatus>();
        foreach (var from in Enum.GetValues<FindingStatus>())
        {
            foreach (var to in TriageWorkflow.NextStatuses(from))
            {
                data.Add(from, to);
            }
        }

        return data;
    }

    public static TheoryData<FindingStatus, FindingStatus> ForbiddenMoves()
    {
        var data = new TheoryData<FindingStatus, FindingStatus>();
        foreach (var from in Enum.GetValues<FindingStatus>())
        {
            foreach (var to in Enum.GetValues<FindingStatus>().Where(to => !TriageWorkflow.CanMove(from, to)))
            {
                // No command targets New from Closed: Reopen on a Closed finding goes to Validated,
                // which A_rescan_that_reports_a_closed_finding_reopens_it covers.
                if (from == FindingStatus.Closed && to == FindingStatus.New)
                {
                    continue;
                }

                data.Add(from, to);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(AllowedMoves))]
    public void Every_allowed_move_succeeds_and_is_audited(FindingStatus from, FindingStatus to)
    {
        var finding = Arrive(from);
        var historyBefore = finding.History.Count;

        Move(finding, to);

        Assert.Equal(to, finding.Status);
        Assert.Equal(historyBefore + 1, finding.History.Count);
        Assert.Equal(from, finding.History[^1].FromStatus);
        Assert.Equal(to, finding.History[^1].ToStatus);
    }

    [Theory]
    [MemberData(nameof(ForbiddenMoves))]
    public void Every_forbidden_move_throws_and_changes_nothing(FindingStatus from, FindingStatus to)
    {
        var finding = Arrive(from);
        var historyBefore = finding.History.Count;

        Assert.ThrowsAny<DomainException>(() => Move(finding, to));
        Assert.Equal(from, finding.Status);
        Assert.Equal(historyBefore, finding.History.Count);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("looks fine")]
    public void False_positive_without_a_real_justification_is_refused(string justification)
    {
        var finding = NewFinding();

        var ex = Assert.Throws<DomainException>(() => finding.MarkFalsePositive(justification, Analyst, T0));
        Assert.Contains("justification", ex.Message);
        Assert.Equal(FindingStatus.New, finding.Status);
    }

    [Fact]
    public void Closing_requires_verification_evidence_and_sets_closed_at()
    {
        var finding = Arrive(FindingStatus.RemediationInProgress);

        Assert.Throws<DomainException>(() => finding.Close(VerificationMethod.Rescan, "", Analyst, T0));

        finding.Close(VerificationMethod.Rescan, "Rescan 2026-11-20 no longer reports this fingerprint.", Analyst, T0.AddDays(19));
        Assert.Equal(FindingStatus.Closed, finding.Status);
        Assert.Equal(T0.AddDays(19), finding.ClosedAt);
        Assert.StartsWith("Verified by Rescan", finding.History[^1].Note);
    }

    [Fact]
    public void A_rescan_that_reports_a_closed_finding_reopens_it()
    {
        var finding = Arrive(FindingStatus.Closed);

        var reopened = finding.ReportedAgain(Sast, "SQL_Injection", "src/Search.cs:44", T0.AddDays(30));

        Assert.True(reopened);
        Assert.Equal(FindingStatus.Validated, finding.Status);
        Assert.Null(finding.ClosedAt);
        Assert.Equal(T0.AddDays(30), finding.LastSeen);
    }

    [Fact]
    public void A_rescan_does_not_resurrect_a_false_positive()
    {
        var finding = NewFinding();
        finding.MarkFalsePositive(GoodJustification, Analyst, T0);

        var reopened = finding.ReportedAgain(Sast, "SQL_Injection", "src/Search.cs:42", T0.AddDays(7));

        Assert.False(reopened);
        Assert.Equal(FindingStatus.FalsePositive, finding.Status);
    }

    [Fact]
    public void A_second_scanner_reporting_the_same_problem_adds_a_source_not_a_finding()
    {
        var finding = NewFinding();

        finding.ReportedAgain(Sca, "SNYK-SQLI", "src/Search.cs:42", T0.AddDays(1));
        finding.ReportedAgain(Sca, "SNYK-SQLI", "src/Search.cs:42", T0.AddDays(2));

        Assert.Equal(2, finding.Sources.Count);
        Assert.Equal(T0.AddDays(2), finding.Sources[1].LastReported);
    }

    [Fact]
    public void Assigning_records_the_team_and_marking_false_positive_clears_it()
    {
        var finding = NewFinding();
        finding.Validate(Analyst, T0);
        finding.Assign(AppTeam, Analyst, T0);
        Assert.Same(AppTeam, finding.AssignedTeam);

        var other = NewFinding();
        other.Validate(Analyst, T0);
        other.MarkFalsePositive(GoodJustification, Analyst, T0);
        Assert.Null(other.AssignedTeam);
    }

    [Fact]
    public void New_finding_is_scored_from_its_application_context()
    {
        var internetFacing = NewFinding(internetFacing: true);
        var internalOnly = NewFinding(internetFacing: false);

        Assert.Equal(RiskLevel.Critical, internetFacing.Severity);
        Assert.Equal(RiskLevel.Critical, internetFacing.Priority);
        Assert.Equal(internetFacing.PriorityScore - 30m, internalOnly.PriorityScore);
    }

    [Theory]
    [InlineData(@"src\Api\Search.cs:42", "src/api/search.cs")]
    [InlineData("./src/Api/Search.cs", "src/api/search.cs")]
    [InlineData("C:/repo/Search.cs", "c:/repo/search.cs")]
    public void Fingerprint_ignores_line_numbers_and_path_style(string path, string expected) =>
        Assert.Equal(expected, Fingerprint.NormalizePath(path));

    [Fact]
    public void Fingerprint_is_stable_when_the_line_moves()
    {
        Assert.Equal(Fingerprint.ForCode(7, 89, "src/a.cs:10"), Fingerprint.ForCode(7, 89, @"src\a.cs:99"));
        Assert.NotEqual(Fingerprint.ForCode(7, 89, "src/a.cs"), Fingerprint.ForCode(7, 79, "src/a.cs"));
    }

    /// <summary>Walks a new finding along a valid path to the requested status.</summary>
    private static Finding Arrive(FindingStatus status)
    {
        var f = NewFinding();
        switch (status)
        {
            case FindingStatus.New:
                break;
            case FindingStatus.Validated:
                f.Validate(Analyst, T0);
                break;
            case FindingStatus.FalsePositive:
                f.MarkFalsePositive(GoodJustification, Analyst, T0);
                break;
            case FindingStatus.Assigned:
                f.Validate(Analyst, T0);
                f.Assign(AppTeam, Analyst, T0);
                break;
            case FindingStatus.RemediationInProgress:
                f.Validate(Analyst, T0);
                f.Assign(AppTeam, Analyst, T0);
                f.StartRemediation(Analyst, T0);
                break;
            case FindingStatus.Closed:
                f.Validate(Analyst, T0);
                f.Assign(AppTeam, Analyst, T0);
                f.StartRemediation(Analyst, T0);
                f.Close(VerificationMethod.Manual, "Code review of the fix PR confirmed parameterization.", Analyst, T0);
                break;
        }

        return f;
    }

    private static void Move(Finding f, FindingStatus to)
    {
        switch (to)
        {
            case FindingStatus.New when f.Status == FindingStatus.FalsePositive:
                f.Reopen("Second reviewer disagreed with the justification.", Analyst, T0);
                break;
            case FindingStatus.Validated when f.Status == FindingStatus.Closed:
                f.Reopen("Pen test reproduced the issue after the fix.", Analyst, T0);
                break;
            case FindingStatus.New:
                f.Reopen("Trying to reopen something that is not closed.", Analyst, T0);
                break;
            case FindingStatus.Validated:
                f.Validate(Analyst, T0);
                break;
            case FindingStatus.FalsePositive:
                f.MarkFalsePositive(GoodJustification, Analyst, T0);
                break;
            case FindingStatus.Assigned:
                f.Assign(AppTeam, Analyst, T0);
                break;
            case FindingStatus.RemediationInProgress:
                f.StartRemediation(Analyst, T0);
                break;
            case FindingStatus.Closed:
                f.Close(VerificationMethod.Manual, "Manual verification of the deployed fix.", Analyst, T0);
                break;
        }
    }
}
