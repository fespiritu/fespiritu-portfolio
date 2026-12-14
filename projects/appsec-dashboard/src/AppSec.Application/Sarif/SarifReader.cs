using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using AppSec.Domain;

namespace AppSec.Application.Sarif;

/// <summary>One result from a SARIF file, reduced to what triage needs.</summary>
public sealed record SarifFinding(
    string Tool,
    ScannerType ToolType,
    string RuleId,
    string Title,
    string Description,
    string Remediation,
    int Cwe,
    string? Owasp2021,
    decimal Cvss,
    bool CvssEstimated,
    string Location,
    string? Package,
    string? PackageVersion,
    string? Snippet = null);

/// <summary>
/// Reads SARIF 2.1.0, the OASIS standard format that Semgrep, gitleaks, CodeQL, Checkmarx,
/// Snyk, SonarQube, Fortify and Veracode can all export. Tolerant: a result it cannot use is
/// reported back as skipped, never thrown away silently.
/// </summary>
public static partial class SarifReader
{
    public sealed record ReadResult(IReadOnlyList<SarifFinding> Findings, IReadOnlyList<string> Skipped);

    public static ReadResult Read(string json)
    {
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
        var root = doc.RootElement;
        if (!root.TryGetProperty("runs", out var runs) || runs.ValueKind != JsonValueKind.Array)
        {
            throw new FormatException("Not a SARIF file: there is no \"runs\" array.");
        }

        var findings = new List<SarifFinding>();
        var skipped = new List<string>();

        foreach (var run in runs.EnumerateArray())
        {
            var driver = run.GetProperty("tool").GetProperty("driver");
            var tool = Str(driver, "name") ?? "Unknown tool";
            var toolType = GuessType(tool);
            var rules = ReadRules(driver);

            if (!run.TryGetProperty("results", out var results))
            {
                continue;
            }

            foreach (var result in results.EnumerateArray())
            {
                var ruleId = Str(result, "ruleId") ?? RuleIdByIndex(result, driver) ?? "";
                if (ruleId.Length == 0)
                {
                    skipped.Add($"{tool}: a result has no ruleId.");
                    continue;
                }

                rules.TryGetValue(ruleId, out var rule);
                var message = result.TryGetProperty("message", out var m) ? Str(m, "text") ?? "" : "";
                var (uri, line, snippet) = FirstLocation(result);
                var props = result.TryGetProperty("properties", out var p) ? p : default;
                var package = props.ValueKind == JsonValueKind.Object ? Str(props, "package") : null;
                var version = props.ValueKind == JsonValueKind.Object ? Str(props, "version") : null;

                var tags = (rule?.Tags ?? []).Concat(Tags(props)).ToList();
                var cwe = tags.Select(ParseCwe).FirstOrDefault(c => c > 0);
                if (cwe == 0)
                {
                    cwe = toolType == ScannerType.Secrets ? 798 : toolType == ScannerType.Sca ? 1104 : 0;
                }

                var (cvss, estimated) = rule?.SecuritySeverity is { } s
                    ? (s, false)
                    : toolType == ScannerType.Secrets
                        ? (7.5m, true) // an exposed credential: confidentiality impact High unless proven otherwise
                        : (LevelToCvss(Str(result, "level") ?? rule?.DefaultLevel ?? "warning"), true);

                var location = package is not null
                    ? $"{package}@{version}"
                    : line is > 0 ? $"{uri}:{line}" : uri ?? "(no location)";

                findings.Add(new SarifFinding(
                    tool,
                    package is not null ? ScannerType.Sca : toolType,
                    ruleId,
                    Title: TitleFor(cwe, rule?.Title, message, ruleId),
                    Description: string.IsNullOrWhiteSpace(message) ? rule?.Description ?? "" : message,
                    Remediation: rule?.Help ?? "See the rule documentation from the scanner.",
                    cwe,
                    tags.Select(ParseOwasp2021).FirstOrDefault(o => o is not null),
                    Math.Clamp(cvss, Cvss.Min, Cvss.Max),
                    estimated,
                    location,
                    package,
                    version,
                    snippet));
            }
        }

        return new ReadResult(findings, skipped);
    }

    private sealed record Rule(string? Title, string? Description, string? Help, string[] Tags, decimal? SecuritySeverity, string? DefaultLevel);

    private static Dictionary<string, Rule> ReadRules(JsonElement driver)
    {
        var rules = new Dictionary<string, Rule>(StringComparer.Ordinal);
        if (!driver.TryGetProperty("rules", out var arr))
        {
            return rules;
        }

        foreach (var r in arr.EnumerateArray())
        {
            var id = Str(r, "id");
            if (id is null)
            {
                continue;
            }

            var props = r.TryGetProperty("properties", out var p) ? p : default;
            decimal? sev = null;
            if (props.ValueKind == JsonValueKind.Object && props.TryGetProperty("security-severity", out var ss)
                && decimal.TryParse(ss.ValueKind == JsonValueKind.String ? ss.GetString() : ss.GetRawText(), NumberStyles.Number, CultureInfo.InvariantCulture, out var v))
            {
                sev = v;
            }

            var level = r.TryGetProperty("defaultConfiguration", out var dc) ? Str(dc, "level") : null;
            rules[id] = new Rule(
                Text(r, "shortDescription") ?? Str(r, "name"),
                Text(r, "fullDescription"),
                Text(r, "help"),
                Tags(props).ToArray(),
                sev,
                level);
        }

        return rules;
    }

    private static string? RuleIdByIndex(JsonElement result, JsonElement driver)
    {
        if (result.TryGetProperty("ruleIndex", out var idx) && driver.TryGetProperty("rules", out var rules)
            && idx.TryGetInt32(out var i) && i >= 0 && i < rules.GetArrayLength())
        {
            return Str(rules[i], "id");
        }

        return null;
    }

    private static (string? Uri, int? Line, string? Snippet) FirstLocation(JsonElement result)
    {
        if (!result.TryGetProperty("locations", out var locs) || locs.GetArrayLength() == 0)
        {
            return (null, null, null);
        }

        if (!locs[0].TryGetProperty("physicalLocation", out var phys))
        {
            return (null, null, null);
        }

        var uri = phys.TryGetProperty("artifactLocation", out var art) ? Str(art, "uri") : null;
        var hasRegion = phys.TryGetProperty("region", out var region);
        int? line = hasRegion && region.TryGetProperty("startLine", out var sl) && sl.TryGetInt32(out var n) ? n : null;
        var snippet = hasRegion && region.TryGetProperty("snippet", out var sn) ? Str(sn, "text") : null;
        // Windows tools (Semgrep) write backslashes; store one path style.
        return (uri is null ? null : Uri.UnescapeDataString(uri).Replace('\\', '/'), line, snippet);
    }

    private static IEnumerable<string> Tags(JsonElement props)
    {
        if (props.ValueKind == JsonValueKind.Object && props.TryGetProperty("tags", out var tags) && tags.ValueKind == JsonValueKind.Array)
        {
            foreach (var t in tags.EnumerateArray())
            {
                if (t.GetString() is { } s)
                {
                    yield return s;
                }
            }
        }

        // Semgrep puts CWE and OWASP in their own arrays as well as in tags.
        foreach (var key in new[] { "cwe", "owasp" })
        {
            if (props.ValueKind == JsonValueKind.Object && props.TryGetProperty(key, out var arr) && arr.ValueKind == JsonValueKind.Array)
            {
                foreach (var t in arr.EnumerateArray())
                {
                    if (t.GetString() is { } s)
                    {
                        yield return s;
                    }
                }
            }
        }
    }

    internal static int ParseCwe(string tag)
    {
        var m = CweRegex().Match(tag);
        return m.Success && int.TryParse(m.Groups[1].Value, out var n) ? n : 0;
    }

    internal static string? ParseOwasp2021(string tag)
    {
        var m = Owasp2021Regex().Match(tag);
        return m.Success ? $"A{m.Groups[1].Value}:2021" : null;
    }

    /// <summary>
    /// SARIF "level" when the tool gives no security-severity. The resulting CVSS is an
    /// estimate and is labeled as one in the UI.
    /// </summary>
    internal static decimal LevelToCvss(string level) => level switch
    {
        "error" => 7.5m,
        "warning" => 5.0m,
        "note" => 2.5m,
        _ => 0.0m,
    };

    private static readonly Dictionary<int, string> CweTitles = new()
    {
        [22] = "Path Traversal",
        [78] = "OS Command Injection",
        [79] = "Cross-Site Scripting",
        [89] = "SQL Injection",
        [117] = "Log Injection",
        [347] = "Weak JWT Validation",
        [352] = "Cross-Site Request Forgery",
        [502] = "Insecure Deserialization",
        [611] = "XML External Entity (XXE)",
        [798] = "Hard-coded Secret",
        [862] = "Missing Authorization Check",
        [918] = "Server-Side Request Forgery",
    };

    /// <summary>
    /// A readable title. Tools often use their rule id as the title ("Semgrep Finding: csharp.lang...");
    /// for well-known CWEs a plain name reads better in a queue and in a ticket.
    /// </summary>
    internal static string TitleFor(int cwe, string? ruleTitle, string message, string ruleId)
    {
        var generic = ruleTitle is null || ruleTitle.StartsWith("Semgrep Finding", StringComparison.OrdinalIgnoreCase) || ruleTitle.Length > 90;
        if (generic && CweTitles.TryGetValue(cwe, out var name))
        {
            return name;
        }

        return ruleTitle is { Length: > 0 } && !generic ? ruleTitle : Truncate(string.IsNullOrWhiteSpace(message) ? ruleId : message, 90);
    }

    private static ScannerType GuessType(string tool)
    {
        var t = tool.ToLowerInvariant();
        if (t.Contains("gitleaks") || t.Contains("trufflehog") || t.Contains("secret")) return ScannerType.Secrets;
        if (t.Contains("audit") || t.Contains("snyk") || t.Contains("dependency") || t.Contains("vulnerable") || t.Contains("osv")) return ScannerType.Sca;
        if (t.Contains("zap") || t.Contains("burp") || t.Contains("dast")) return ScannerType.Dast;
        return ScannerType.Sast;
    }

    private static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static string? Text(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) ? Str(v, "text") : null;

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..(max - 1)] + "…";

    [GeneratedRegex(@"CWE-(\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex CweRegex();

    [GeneratedRegex(@"A(\d{2}):2021", RegexOptions.IgnoreCase)]
    private static partial Regex Owasp2021Regex();
}
