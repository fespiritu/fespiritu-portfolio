namespace AppSec.Domain;

/// <summary>
/// The allowed status moves. Kept in one table so the API, the UI ("which buttons to show")
/// and the tests all read the same rules.
/// <code>
/// New → Validated | FalsePositive
/// Validated → Assigned | FalsePositive
/// Assigned → RemediationInProgress
/// RemediationInProgress → Closed
/// FalsePositive → New            (reopen: the justification was challenged)
/// Closed → Validated             (reopen: a rescan reports it again)
/// </code>
/// </summary>
public static class TriageWorkflow
{
    private static readonly IReadOnlyDictionary<FindingStatus, FindingStatus[]> Allowed =
        new Dictionary<FindingStatus, FindingStatus[]>
        {
            [FindingStatus.New] = [FindingStatus.Validated, FindingStatus.FalsePositive],
            [FindingStatus.Validated] = [FindingStatus.Assigned, FindingStatus.FalsePositive],
            [FindingStatus.Assigned] = [FindingStatus.RemediationInProgress],
            [FindingStatus.RemediationInProgress] = [FindingStatus.Closed],
            [FindingStatus.FalsePositive] = [FindingStatus.New],
            [FindingStatus.Closed] = [FindingStatus.Validated],
        };

    public static IReadOnlyList<FindingStatus> NextStatuses(FindingStatus from) => Allowed[from];

    public static bool CanMove(FindingStatus from, FindingStatus to) => Allowed[from].Contains(to);

    /// <summary>Open means someone still owes work on it.</summary>
    public static bool IsOpen(FindingStatus status) =>
        status is not (FindingStatus.Closed or FindingStatus.FalsePositive);
}
