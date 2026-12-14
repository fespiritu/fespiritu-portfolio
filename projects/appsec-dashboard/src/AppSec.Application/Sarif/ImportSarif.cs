using AppSec.Application.Common;
using AppSec.Domain;
using AppSec.Domain.Entities;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AppSec.Application.Sarif;

public sealed record ImportSummary(
    string Tools,
    int ResultsRead,
    int Created,
    int Merged,
    int Reopened,
    int VerifiedClosed,
    IReadOnlyList<string> Skipped);

/// <summary>
/// Imports one SARIF file as a scan of one application.
/// <list type="bullet">
/// <item>New fingerprint → new finding (status New).</item>
/// <item>Known fingerprint → merged: LastSeen updated, extra scanner recorded as a source.</item>
/// <item>Known fingerprint on a Closed finding → reopened (the fix did not hold).</item>
/// <item>A finding in Remediation In Progress that this tool reported before but not now →
/// closed with "verified by rescan" evidence. That is how closure gets verified.</item>
/// </list>
/// </summary>
public sealed record ImportSarifCommand(int ApplicationId, string SarifJson, string? FileName) : IRequest<ImportSummary>;

public sealed class ImportSarifValidator : AbstractValidator<ImportSarifCommand>
{
    public const int MaxBytes = 10 * 1024 * 1024;

    public ImportSarifValidator()
    {
        RuleFor(c => c.ApplicationId).GreaterThan(0);
        RuleFor(c => c.SarifJson).NotEmpty().Must(s => s.Length <= MaxBytes).WithMessage("SARIF files over 10 MB are not accepted.");
        RuleFor(c => c.FileName).MaximumLength(260);
    }
}

public sealed class ImportSarifHandler(IAppSecDbContext db, ICurrentUser user, TimeProvider clock, IOptions<TriageOptions> options)
    : IRequestHandler<ImportSarifCommand, ImportSummary>
{
    public async Task<ImportSummary> Handle(ImportSarifCommand c, CancellationToken ct)
    {
        var app = await db.Applications.FirstOrDefaultAsync(a => a.Id == c.ApplicationId, ct)
                  ?? throw new NotFoundException("Application", c.ApplicationId);

        SarifReader.ReadResult read;
        try
        {
            read = SarifReader.Read(c.SarifJson);
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or FormatException or KeyNotFoundException or InvalidOperationException)
        {
            throw new ValidationException($"The file is not valid SARIF 2.1.0: {ex.Message}");
        }

        var now = clock.GetUtcNow();
        var policy = options.Value.Risk;
        var skipped = read.Skipped.ToList();
        int created = 0, merged = 0, reopened = 0, verified = 0;

        var existing = await db.Findings
            .Include(f => f.Application)
            .Include(f => f.Sources).ThenInclude(s => s.Scanner)
            .Include(f => f.History)
            .Where(f => f.ApplicationId == app.Id)
            .ToDictionaryAsync(f => f.Fingerprint, ct);

        var scanners = new Dictionary<string, Scanner>(StringComparer.OrdinalIgnoreCase);
        var seenByTool = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);

        var occurrence = NumberIdenticalMatches(read.Findings);

        foreach (var r in read.Findings)
        {
            var scanner = await ScannerFor(r, scanners, ct);
            var fingerprint = r.Package is not null
                ? Fingerprint.ForPackage(app.Id, r.Package, r.PackageVersion ?? "")
                : Fingerprint.ForCode(app.Id, r.Cwe, r.Location, occurrence[r] == 1 ? r.Snippet : $"{r.Snippet}#{occurrence[r]}");

            if (!seenByTool.TryGetValue(scanner.Name, out var seen))
            {
                seenByTool[scanner.Name] = seen = [];
            }

            seen.Add(fingerprint);

            if (existing.TryGetValue(fingerprint, out var finding))
            {
                if (finding.ReportedAgain(scanner, r.RuleId, r.Location, now)) reopened++;
                else merged++;
                continue;
            }

            if (r.Cwe == 0)
            {
                skipped.Add($"{r.Tool} {r.RuleId} at {r.Location}: no CWE in the rule metadata, imported as CWE-0 for manual mapping.");
            }

            var owasp = OwaspMap.ForCwe(r.Cwe);
            finding = Finding.Create(
                title: r.Title,
                description: r.CvssEstimated
                    ? $"{r.Description}\n\n(CVSS estimated from the scanner's severity level; the tool did not provide a score.)"
                    : r.Description,
                application: app,
                scanner: scanner,
                ruleId: r.RuleId,
                cwe: r.Cwe,
                owasp2021: owasp == OwaspMap.Unmapped && r.Owasp2021 is not null ? r.Owasp2021 : owasp.Owasp2021,
                owasp2025: owasp.Owasp2025,
                cvssScore: r.Cvss,
                cvssVector: null,
                exploitAvailable: false,
                knownExploited: false,
                location: r.Location,
                fingerprint: fingerprint,
                remediation: r.Remediation,
                firstSeen: now,
                policy: policy);

            db.Findings.Add(finding);
            existing[fingerprint] = finding;
            created++;
        }

        // Verify closure: in-progress findings this tool reported before but not in this scan.
        foreach (var finding in existing.Values.Where(f => f.Status == FindingStatus.RemediationInProgress))
        {
            foreach (var (tool, seen) in seenByTool)
            {
                var reportedBefore = finding.Sources.Any(s => string.Equals(s.Scanner.Name, tool, StringComparison.OrdinalIgnoreCase));
                if (reportedBefore && !seen.Contains(finding.Fingerprint))
                {
                    finding.Close(
                        VerificationMethod.Rescan,
                        $"{tool} rescan on {now:yyyy-MM-dd} ({c.FileName ?? "upload"}) no longer reports this fingerprint.",
                        user.Name,
                        now);
                    verified++;
                    break;
                }
            }
        }

        await db.SaveChangesAsync(ct);

        return new ImportSummary(
            string.Join(", ", seenByTool.Keys.DefaultIfEmpty(read.Findings.FirstOrDefault()?.Tool ?? "none")),
            read.Findings.Count, created, merged, reopened, verified, skipped);
    }

    /// <summary>
    /// The same vulnerable statement can appear twice in one file (two methods both end in
    /// <c>new SqlCommand(sql, connection)</c>). Number identical matches in line order, so each
    /// stays its own finding; the number only changes if the matches themselves are reordered.
    /// </summary>
    internal static Dictionary<SarifFinding, int> NumberIdenticalMatches(IReadOnlyList<SarifFinding> findings)
    {
        static int LineOf(string location)
        {
            var colon = location.LastIndexOf(':');
            return colon > 1 && int.TryParse(location[(colon + 1)..], out var line) ? line : 0;
        }

        var result = new Dictionary<SarifFinding, int>(ReferenceEqualityComparer.Instance);
        var groups = findings
            .Where(f => f.Package is null)
            .GroupBy(f => (f.Tool, f.Cwe, Path: Fingerprint.NormalizePath(f.Location), Code: Fingerprint.NormalizeCode(f.Snippet)));

        foreach (var group in groups)
        {
            var n = 0;
            foreach (var f in group.OrderBy(f => LineOf(f.Location)))
            {
                result[f] = ++n;
            }
        }

        foreach (var f in findings.Where(f => f.Package is not null))
        {
            result[f] = 1;
        }

        return result;
    }

    private async Task<Scanner> ScannerFor(SarifFinding r, Dictionary<string, Scanner> cache, CancellationToken ct)
    {
        if (cache.TryGetValue(r.Tool, out var s))
        {
            return s;
        }

        s = await db.Scanners.FirstOrDefaultAsync(x => x.Name == r.Tool, ct);
        if (s is null)
        {
            s = new Scanner(r.Tool, r.ToolType, isRealTool: true);
            db.Scanners.Add(s);
        }

        cache[r.Tool] = s;
        return s;
    }
}
