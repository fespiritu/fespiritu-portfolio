using System.Text.Json;

namespace AppSec.Api.Tests;

/// <summary>Builds small SARIF 2.1.0 files the way real SAST tools write them.</summary>
internal static class Sarif
{
    public sealed record Hit(string RuleId, int Cwe, string Path, int Line, string Snippet);

    public static string Build(string tool, params Hit[] hits)
    {
        var rules = hits
            .DistinctBy(h => h.RuleId)
            .Select(h => new
            {
                id = h.RuleId,
                shortDescription = new { text = $"Test rule {h.RuleId}" },
                properties = new Dictionary<string, object>
                {
                    ["tags"] = new[] { "security", $"CWE-{h.Cwe}: test weakness" },
                    ["security-severity"] = "8.0",
                },
            });

        var results = hits.Select(h => new
        {
            ruleId = h.RuleId,
            level = "error",
            message = new { text = $"{h.RuleId} at {h.Path}:{h.Line}" },
            locations = new[]
            {
                new
                {
                    physicalLocation = new
                    {
                        artifactLocation = new { uri = h.Path },
                        region = new { startLine = h.Line, snippet = new { text = h.Snippet } },
                    },
                },
            },
        });

        return JsonSerializer.Serialize(new
        {
            version = "2.1.0",
            runs = new[] { new { tool = new { driver = new { name = tool, rules } }, results } },
        });
    }
}
