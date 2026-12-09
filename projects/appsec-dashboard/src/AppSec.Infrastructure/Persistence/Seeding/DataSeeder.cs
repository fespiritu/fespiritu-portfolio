using AppSec.Application.Common;
using AppSec.Domain;
using AppSec.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AppSec.Infrastructure.Persistence.Seeding;

/// <summary>
/// Fills an empty database with a believable, repeatable portfolio: the same random seed always
/// gives the same findings. Dates are relative to today so the dashboard never looks stale.
/// Every status change goes through the domain methods, so the seeded history obeys the same
/// workflow rules as real use.
/// </summary>
public sealed class DataSeeder(AppSecDbContext db, IOptions<TriageOptions> options, TimeProvider clock, ILogger<DataSeeder> logger)
{
    private const string Analyst = "analyst.lee@example.gov";
    private const string SecondAnalyst = "analyst.patel@example.gov";

    public async Task SeedAsync(CancellationToken ct = default)
    {
        if (await db.Teams.AnyAsync(ct))
        {
            return;
        }

        var policy = options.Value.Risk;
        var now = clock.GetUtcNow();
        var rng = new Random(20261211);

        var teams = SeedCatalog.Teams.ToDictionary(t => t.Name, t => new Team(t.Name, t.Contact));
        db.Teams.AddRange(teams.Values);

        var apps = SeedCatalog.Applications
            .Select(a => (Seed: a, Entity: new BusinessApplication(a.Name, a.InternetFacing, a.Sensitive, teams[a.Team])))
            .ToList();
        db.Applications.AddRange(apps.Select(a => a.Entity));
        var repo = SeedCatalog.PortfolioRepository;
        db.Applications.Add(new BusinessApplication(repo.Name, repo.InternetFacing, repo.Sensitive, teams[repo.Team]));

        var scanners = SeedCatalog.Scanners.ToDictionary(s => s.Name, s => new Scanner(s.Name, s.Type, isRealTool: false));
        db.Scanners.AddRange(scanners.Values);

        // Ids are needed for fingerprints, which include the application id.
        await db.SaveChangesAsync(ct);

        var findings = new List<Finding>();
        foreach (var (seed, app) in apps)
        {
            var used = new HashSet<string>();
            var count = rng.Next(9, 15);
            for (var i = 0; i < count; i++)
            {
                var t = SeedCatalog.Templates[rng.Next(SeedCatalog.Templates.Length)];
                var file = $"src/{seed.Folder}/{t.Files[rng.Next(t.Files.Length)]}";
                var location = t.Package is not null ? $"{t.Package}@{t.Version}" : $"{file}:{rng.Next(18, 420)}";
                var fingerprint = t.Package is not null
                    ? Fingerprint.ForPackage(app.Id, t.Package, t.Version!)
                    : Fingerprint.ForCode(app.Id, t.Cwe, file);

                if (!used.Add(fingerprint))
                {
                    continue;
                }

                var owasp = OwaspMap.ForCwe(t.Cwe);
                var firstSeen = now.AddDays(-rng.Next(2, 200)).AddHours(-rng.Next(0, 23));
                var primary = scanners[t.Scanners[rng.Next(t.Scanners.Length)]];
                var cvss = Math.Clamp(t.Cvss + (rng.Next(-3, 2) * 0.1m), 0.1m, 10m);

                var f = Finding.Create(
                    t.Title, t.Description, app, primary, t.RuleId, t.Cwe, owasp.Owasp2021, owasp.Owasp2025,
                    t.Package is not null ? t.Cvss : cvss, cvssVector: null, t.Exploit, t.KnownExploited,
                    location, fingerprint, t.Remediation, firstSeen, policy);

                // About one in six problems is also reported by a second tool: merged, not duplicated.
                var others = t.Scanners.Where(s => s != primary.Name).ToArray();
                if (others.Length > 0 && rng.NextDouble() < 0.18)
                {
                    f.ReportedAgain(scanners[others[rng.Next(others.Length)]], t.RuleId, location, firstSeen.AddDays(rng.Next(1, 10)));
                }

                Walk(f, t, teams[seed.Team], firstSeen, now, rng);
                findings.Add(f);
            }
        }

        db.Findings.AddRange(findings);
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Seeded {Findings} synthetic findings across {Apps} applications", findings.Count, apps.Count);
    }

    /// <summary>Moves a finding through triage the way a team would have, with realistic delays.</summary>
    private static void Walk(Finding f, SeedCatalog.Template t, Team owner, DateTimeOffset firstSeen, DateTimeOffset now, Random rng)
    {
        var age = (now - firstSeen).TotalDays;
        var at = firstSeen;

        DateTimeOffset Step(double minDays, double maxDays)
        {
            at = at.AddDays(minDays + (rng.NextDouble() * (maxDays - minDays)));
            return at;
        }

        // Brand-new findings wait for triage.
        if (age < 4 || rng.NextDouble() < 0.10)
        {
            return;
        }

        // About one in eight is a false positive, each with a justification a reviewer can check.
        if (rng.NextDouble() < 0.12)
        {
            f.MarkFalsePositive(t.FalsePositiveJustification, SecondAnalyst, Step(0.5, 3));
            return;
        }

        f.Validate(Analyst, Step(0.2, 2), "Reproduced from the scanner trace; true positive.");
        if (rng.NextDouble() < 0.08)
        {
            return;
        }

        f.Assign(owner, Analyst, Step(0.1, 1.5));
        if (age < 10 || rng.NextDouble() < 0.12)
        {
            return;
        }

        f.StartRemediation(owner.Contact, Step(0.5, 6), "Fix scheduled in the current sprint.");

        // Higher priority gets fixed faster, as an SLA would push it.
        var fixDays = f.Priority switch
        {
            RiskLevel.Critical => (4.0, 16.0),
            RiskLevel.High => (8.0, 35.0),
            RiskLevel.Medium => (20.0, 80.0),
            _ => (30.0, 140.0),
        };

        var closeAt = at.AddDays(fixDays.Item1 + (rng.NextDouble() * (fixDays.Item2 - fixDays.Item1)));
        if (closeAt < now.AddHours(-1) && rng.NextDouble() < 0.85)
        {
            var rescan = rng.NextDouble() < 0.7;
            f.Close(
                rescan ? VerificationMethod.Rescan : VerificationMethod.Manual,
                rescan
                    ? $"Rescan on {closeAt:yyyy-MM-dd} no longer reports this fingerprint."
                    : "Reviewed the merged fix and confirmed the vulnerable code path is removed.",
                Analyst,
                closeAt);
        }
    }
}
