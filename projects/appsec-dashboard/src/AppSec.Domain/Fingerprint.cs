using System.Security.Cryptography;
using System.Text;

namespace AppSec.Domain;

/// <summary>
/// Identifies "the same problem" across scans and across scanners, so a rescan updates a finding
/// instead of creating a duplicate, and two tools reporting one bug produce one finding.
/// </summary>
/// <remarks>
/// Code findings use application + CWE + file path + the flagged code itself (whitespace-normalized),
/// never the line number, because lines move with every edit while the vulnerable statement does not.
/// Without a snippet (seed data, some tools) the file is the anchor, so two same-CWE problems in one
/// file merge; with one, they stay separate. Package findings use application + package + version.
/// </remarks>
public static class Fingerprint
{
    public static string ForCode(int applicationId, int cwe, string filePath, string? codeSnippet = null) =>
        Hash($"code|{applicationId}|CWE-{cwe}|{NormalizePath(filePath)}|{NormalizeCode(codeSnippet)}");

    public static string NormalizeCode(string? code) =>
        string.IsNullOrWhiteSpace(code) ? "" : string.Join(' ', code.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    public static string ForPackage(int applicationId, string package, string version) =>
        Hash($"pkg|{applicationId}|{package.Trim().ToLowerInvariant()}|{version.Trim().ToLowerInvariant()}");

    public static string NormalizePath(string path)
    {
        var p = path.Trim().Replace('\\', '/');
        var colon = p.LastIndexOf(':');
        if (colon > 1 && int.TryParse(p[(colon + 1)..], out _))
        {
            p = p[..colon];
        }

        return p.TrimStart('.', '/').ToLowerInvariant();
    }

    private static string Hash(string value) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)))[..32];
}
