using System.Text;
using AppSec.Application.Common;
using AppSec.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AppSec.Application.Tickets;

/// <summary>
/// A remediation work item as an Azure DevOps or Jira import would take it. Nothing is sent
/// anywhere: the analyst copies the Markdown or downloads the JSON.
/// </summary>
public sealed record TicketDto(
    string TicketId,
    string FindingKey,
    string Title,
    string AssignedTeam,
    RiskLevel Priority,
    RiskLevel Severity,
    DateTimeOffset DueDate,
    string[] Tags,
    string Markdown);

public sealed record CreateTicketCommand(int FindingId) : IRequest<TicketDto>;

public sealed class CreateTicketHandler(IAppSecDbContext db, IOptions<TriageOptions> options)
    : IRequestHandler<CreateTicketCommand, TicketDto>
{
    public async Task<TicketDto> Handle(CreateTicketCommand c, CancellationToken ct)
    {
        var f = await db.Findings
            .Include(x => x.Application).ThenInclude(a => a.OwningTeam)
            .Include(x => x.AssignedTeam)
            .Include(x => x.Sources).ThenInclude(s => s.Scanner)
            .FirstOrDefaultAsync(x => x.Id == c.FindingId, ct)
            ?? throw new NotFoundException("Finding", c.FindingId);

        if (f.Status is not (FindingStatus.Validated or FindingStatus.Assigned or FindingStatus.RemediationInProgress))
        {
            throw new DomainException($"Tickets are raised for validated findings; this one is {f.Status}. Validate it first.");
        }

        var ticketId = f.TicketId ?? $"WI-{10000 + f.Id}";
        f.LinkTicket(ticketId);
        await db.SaveChangesAsync(ct);

        var team = f.AssignedTeam?.Name ?? f.Application.OwningTeam.Name;
        var due = f.FirstSeen.AddDays(options.Value.Sla.DaysFor(f.Priority));
        var scanners = string.Join(", ", f.Sources.Select(s => s.Scanner.Name).Distinct());
        var tags = new[] { "security", $"CWE-{f.Cwe}", f.Owasp2025, $"priority-{f.Priority}".ToLowerInvariant() };

        var md = new StringBuilder()
            .AppendLine($"## [{f.Priority}] {f.Title} in {f.Application.Name} ({f.Key})")
            .AppendLine()
            .AppendLine($"**Ticket:** {ticketId}  ")
            .AppendLine($"**Team:** {team}  ")
            .AppendLine($"**Fix by:** {due:yyyy-MM-dd} ({options.Value.Sla.DaysFor(f.Priority)}-day SLA for {f.Priority})  ")
            .AppendLine($"**Severity / priority:** {f.Severity} (CVSS {f.CvssScore:0.0}) / {f.Priority} (score {f.PriorityScore:0.#})  ")
            .AppendLine($"**Weakness:** CWE-{f.Cwe} · {f.Owasp2021} · {f.Owasp2025}  ")
            .AppendLine($"**Where:** `{f.Location}`  ")
            .AppendLine($"**Reported by:** {scanners}, first seen {f.FirstSeen:yyyy-MM-dd}")
            .AppendLine()
            .AppendLine("### What is wrong")
            .AppendLine(f.Description)
            .AppendLine()
            .AppendLine("### How to fix")
            .AppendLine(f.Remediation)
            .AppendLine()
            .AppendLine("### How we will verify")
            .AppendLine("After your fix is deployed, the security team rescans. The ticket closes when the scan no longer reports this finding's fingerprint.")
            .AppendLine()
            .AppendLine($"Reference: https://cwe.mitre.org/data/definitions/{f.Cwe}.html")
            .ToString();

        return new TicketDto(ticketId, f.Key, $"[{f.Priority}] {f.Title} in {f.Application.Name}", team, f.Priority, f.Severity, due, tags, md);
    }
}
