namespace AppSec.Domain;

/// <summary>A business rule was broken. The API turns it into a 409 or 422 problem response.</summary>
public class DomainException(string message) : Exception(message);

/// <summary>A status move that <see cref="TriageWorkflow"/> does not allow.</summary>
public sealed class InvalidTransitionException(FindingStatus from, FindingStatus to)
    : DomainException($"A finding cannot move from {from} to {to}. Allowed next: {string.Join(", ", TriageWorkflow.NextStatuses(from))}.")
{
    public FindingStatus From { get; } = from;
    public FindingStatus To { get; } = to;
}
