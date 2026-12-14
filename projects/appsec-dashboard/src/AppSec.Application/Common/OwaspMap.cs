namespace AppSec.Application.Common;

/// <summary>
/// CWE → OWASP Top 10 category, for both the 2021 edition and the 2025 edition.
/// Used when a scanner reports a CWE but no OWASP tag. Sources: the "List of Mapped CWEs"
/// on each category page at owasp.org/Top10 (2021) and owasp.org/Top10/2025.
/// </summary>
public static class OwaspMap
{
    public sealed record Categories(string Owasp2021, string Owasp2025);

    private static readonly Categories Injection = new("A03:2021 Injection", "A05:2025 Injection");
    private static readonly Categories AccessControl = new("A01:2021 Broken Access Control", "A01:2025 Broken Access Control");
    private static readonly Categories Crypto = new("A02:2021 Cryptographic Failures", "A04:2025 Cryptographic Failures");
    private static readonly Categories Auth = new("A07:2021 Identification and Authentication Failures", "A07:2025 Authentication Failures");
    private static readonly Categories Components = new("A06:2021 Vulnerable and Outdated Components", "A03:2025 Software Supply Chain Failures");
    private static readonly Categories Misconfig = new("A05:2021 Security Misconfiguration", "A02:2025 Security Misconfiguration");
    private static readonly Categories Integrity = new("A08:2021 Software and Data Integrity Failures", "A08:2025 Software or Data Integrity Failures");
    private static readonly Categories Logging = new("A09:2021 Security Logging and Monitoring Failures", "A09:2025 Security Logging and Alerting Failures");
    private static readonly Categories Ssrf = new("A10:2021 Server-Side Request Forgery", "A01:2025 Broken Access Control");

    public static readonly Categories Unmapped = new("Unmapped", "Unmapped");

    private static readonly Dictionary<int, Categories> ByCwe = new()
    {
        [20] = Injection,      // Improper Input Validation
        [74] = Injection,
        [77] = Injection,      // Command Injection
        [78] = Injection,      // OS Command Injection
        [79] = Injection,      // Cross-site Scripting: OWASP files XSS under Injection
        [89] = Injection,      // SQL Injection
        [90] = Injection,      // LDAP Injection
        [94] = Injection,      // Code Injection
        [22] = AccessControl,  // Path Traversal
        [200] = AccessControl, // Exposure of Sensitive Information
        [284] = AccessControl,
        [285] = AccessControl, // Improper Authorization
        [352] = AccessControl, // CSRF
        [639] = AccessControl, // IDOR
        [862] = AccessControl, // Missing Authorization
        [863] = AccessControl, // Incorrect Authorization
        [918] = Ssrf,          // SSRF (merged into Broken Access Control in 2025)
        [295] = Crypto,        // Improper Certificate Validation
        [327] = Crypto,        // Broken or Risky Crypto Algorithm
        [328] = Crypto,
        [330] = Crypto,        // Insufficiently Random Values
        [347] = Crypto,        // Improper Verification of Cryptographic Signature
        [259] = Auth,          // Hard-coded Password
        [287] = Auth,          // Improper Authentication
        [384] = Auth,          // Session Fixation
        [521] = Auth,          // Weak Password Requirements
        [798] = Auth,          // Hard-coded Credentials
        [1104] = Components,   // Use of Unmaintained Third Party Components
        [937] = Components,
        [1035] = Components,
        [16] = Misconfig,
        [611] = Misconfig,     // XXE
        [502] = Integrity,     // Deserialization of Untrusted Data
        [829] = Integrity,
        [117] = Logging,       // Log Injection
        [778] = Logging,       // Insufficient Logging
    };

    public static Categories ForCwe(int cwe) => ByCwe.GetValueOrDefault(cwe, Unmapped);
}
