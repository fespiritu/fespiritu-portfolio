using AppSec.Application.Sarif;
using AppSec.Domain;

namespace AppSec.Application.Tests;

/// <summary>
/// Reads the real scan output committed in scans/results (Semgrep, gitleaks, dotnet, npm audit),
/// so a change in a tool's SARIF shape shows up here first.
/// </summary>
public sealed class SarifReaderTests
{
    private static string Scan(string file)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var path = Path.Combine(dir.FullName, "scans", "results", file);
            if (File.Exists(path)) return File.ReadAllText(path);
        }

        throw new FileNotFoundException($"scans/results/{file} not found above {AppContext.BaseDirectory}");
    }

    [Fact]
    public void Semgrep_results_get_a_cwe_a_readable_title_and_a_repo_relative_path()
    {
        var read = SarifReader.Read(Scan("semgrep.sarif"));

        Assert.NotEmpty(read.Findings);
        Assert.All(read.Findings, f =>
        {
            Assert.Equal(ScannerType.Sast, f.ToolType);
            Assert.True(f.Cwe > 0, $"{f.RuleId} has no CWE");
            Assert.DoesNotContain('\\', f.Location);
            Assert.False(Path.IsPathRooted(f.Location.Split(':')[0]), f.Location);
            Assert.DoesNotContain("Semgrep Finding", f.Title);
            Assert.False(string.IsNullOrWhiteSpace(f.Snippet));
        });
        Assert.Contains(read.Findings, f => f.Cwe == 89 && f.Title == "SQL Injection");
    }

    [Fact]
    public void Gitleaks_results_are_hard_coded_secrets()
    {
        var read = SarifReader.Read(Scan("gitleaks.sarif"));

        var secret = Assert.Single(read.Findings);
        Assert.Equal(ScannerType.Secrets, secret.ToolType);
        Assert.Equal(798, secret.Cwe);
        Assert.Equal(7.5m, secret.Cvss);
    }

    [Theory]
    [InlineData("npm-audit.sarif")]
    [InlineData("dotnet-packages.sarif")]
    public void Package_scans_carry_the_package_and_installed_version(string file)
    {
        var read = SarifReader.Read(Scan(file));

        Assert.NotEmpty(read.Findings);
        Assert.All(read.Findings, f =>
        {
            Assert.Equal(ScannerType.Sca, f.ToolType);
            Assert.False(string.IsNullOrEmpty(f.Package));
            Assert.Matches(@"^\d+\.\d+\.\d+", f.PackageVersion!); // a version, not a range like ">=1.0.0 <1.2.6"
        });
    }

    [Fact]
    public void A_score_from_the_tool_is_used_as_is_and_a_level_is_marked_as_an_estimate()
    {
        var npm = SarifReader.Read(Scan("npm-audit.sarif"));
        Assert.Contains(npm.Findings, f => f.Cvss == 9.8m && !f.CvssEstimated); // minimist advisory score

        var semgrep = SarifReader.Read(Scan("semgrep.sarif"));
        Assert.All(semgrep.Findings.Where(f => f.CvssEstimated), f => Assert.InRange(f.Cvss, 0.1m, 10m));
    }

    [Theory]
    [InlineData("""{ "hello": "world" }""")]
    [InlineData("""{ "version": "2.1.0", "runs": "not-an-array" }""")]
    public void Input_that_is_not_sarif_is_rejected(string json)
    {
        Assert.ThrowsAny<Exception>(() => SarifReader.Read(json));
    }
}
