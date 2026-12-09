using AppSec.Domain;

namespace AppSec.Infrastructure.Persistence.Seeding;

/// <summary>
/// Synthetic portfolio and finding templates. Everything here is invented for the demo,
/// except the two public package advisories, which are real, published CVEs.
/// Scanner names are labels on synthetic data; no tool was integrated.
/// </summary>
internal static class SeedCatalog
{
    internal sealed record TeamSeed(string Name, string Contact);

    internal sealed record AppSeed(string Name, bool InternetFacing, bool Sensitive, string Team, string Folder);

    internal sealed record ScannerSeed(string Name, ScannerType Type);

    internal sealed record Template(
        string Title,
        int Cwe,
        decimal Cvss,
        bool Exploit,
        string RuleId,
        string[] Scanners,
        string[] Files,
        string Description,
        string Remediation,
        string FalsePositiveJustification,
        string? Package = null,
        string? Version = null,
        bool KnownExploited = false);

    internal static readonly TeamSeed[] Teams =
    [
        new("Benefits Team", "benefits-dev@example.gov"),
        new("Casework Team", "casework-dev@example.gov"),
        new("Web Team", "web-dev@example.gov"),
        new("Payments Team", "payments-dev@example.gov"),
        new("Data Team", "data-dev@example.gov"),
        new("Platform Team", "platform-dev@example.gov"),
    ];

    internal static readonly AppSeed[] Applications =
    [
        new("Benefits Portal", InternetFacing: true, Sensitive: true, "Benefits Team", "BenefitsPortal"),
        new("Payments Gateway API", InternetFacing: true, Sensitive: true, "Payments Team", "PaymentsApi"),
        new("Public Notices Site", InternetFacing: true, Sensitive: false, "Web Team", "PublicNotices"),
        new("Caseworker Console", InternetFacing: false, Sensitive: true, "Casework Team", "CaseworkerConsole"),
        new("Reporting Service", InternetFacing: false, Sensitive: true, "Data Team", "Reporting"),
        new("Build Tools", InternetFacing: false, Sensitive: false, "Platform Team", "BuildTools"),
    ];

    /// <summary>
    /// This repository itself: the target of the REAL scans in scans/results. It has no seeded
    /// findings; everything on it comes from importing actual Semgrep, gitleaks, dotnet and npm output.
    /// Internet facing because the demo is published on GitHub Pages; no sensitive data.
    /// </summary>
    internal static readonly AppSeed PortfolioRepository =
        new("Portfolio Repository", InternetFacing: true, Sensitive: false, "Platform Team", "");

    internal static readonly ScannerSeed[] Scanners =
    [
        new("Checkmarx", ScannerType.Sast),
        new("SonarQube", ScannerType.Sast),
        new("Fortify", ScannerType.Sast),
        new("Veracode", ScannerType.Dast),
        new("Snyk", ScannerType.Sca),
    ];

    internal static readonly Template[] Templates =
    [
        new("SQL Injection", 89, 9.8m, Exploit: true, "SQL_Injection",
            ["Checkmarx", "Fortify", "Veracode"],
            ["Data/ApplicantRepository.cs", "Controllers/SearchController.cs", "Data/ReportQueries.cs"],
            "User-supplied search text is concatenated into a SQL command string. An attacker can change the query, read other applicants' records or modify data.",
            "Use parameterized queries (SqlParameter, Dapper parameters or EF Core LINQ). Never build SQL from request input. Add an input length limit as defense in depth.",
            "The flagged value is an enum converted to a fixed column name from an allowlist; no request text reaches the SQL string."),
        new("Cross-Site Scripting (Reflected)", 79, 6.1m, Exploit: true, "Reflected_XSS",
            ["Checkmarx", "Veracode", "SonarQube"],
            ["Views/Search/Results.cshtml", "Pages/Notice.cshtml", "wwwroot/js/search.js"],
            "The search term is written back into the page without encoding. A crafted link can run script in the victim's session.",
            "Rely on Razor/Angular automatic encoding; remove Html.Raw / innerHTML on user data. Add a Content-Security-Policy that blocks inline script.",
            "The value is rendered through Razor's default encoder; the rule matched a Html.Raw call that only outputs a server-side constant."),
        new("Hard-coded Secret", 798, 7.5m, Exploit: false, "Hardcoded_Credentials",
            ["SonarQube", "Fortify"],
            ["appsettings.Production.json", "Services/SmtpClientFactory.cs", "scripts/deploy.ps1"],
            "A password or API key is committed to source control. Anyone with repository access, or a leaked clone, can use it.",
            "Rotate the credential first, then move it to Azure Key Vault or user-secrets and read it from configuration. Purge it from git history if the repo is shared.",
            "The value is the documented placeholder 'CHANGE_ME' used by the local developer template, not a credential."),
        new("Vulnerable NuGet Package", 1104, 7.5m, Exploit: true, "CVE-2024-21907",
            ["Snyk"],
            ["packages.lock.json"],
            "Newtonsoft.Json 12.0.1 is affected by CVE-2024-21907: deeply nested JSON can exhaust the stack (denial of service).",
            "Upgrade Newtonsoft.Json to 13.0.1 or later and rebuild. Confirm no transitive reference pins the old version (dotnet list package --include-transitive).",
            "The package is referenced only by a test project that never parses untrusted input and is not deployed.",
            Package: "Newtonsoft.Json", Version: "12.0.1"),
        new("Vulnerable NuGet Package", 1104, 9.8m, Exploit: false, "CVE-2021-26701",
            ["Snyk"],
            ["packages.lock.json"],
            "System.Text.Encodings.Web 4.5.0 is affected by CVE-2021-26701 (remote code execution in .NET text encoding).",
            "Upgrade to System.Text.Encodings.Web 4.5.1 / 5.0.1 or later, or move the project to a supported .NET version that includes the fix.",
            "The vulnerable assembly is not loaded at runtime: the app runs on .NET 8, whose shared framework supersedes the package version.",
            Package: "System.Text.Encodings.Web", Version: "4.5.0"),
        new("Weak JWT Validation", 347, 8.1m, Exploit: true, "JWT_Signature_Not_Validated",
            ["Checkmarx", "SonarQube"],
            ["Program.cs", "Auth/TokenValidation.cs"],
            "TokenValidationParameters sets ValidateIssuerSigningKey = false (and ValidateLifetime = false). Forged or expired tokens are accepted.",
            "Validate the signing key, issuer, audience and lifetime. Use the identity provider's metadata endpoint for keys; never accept 'alg: none'.",
            "The setting is inside an #if DEBUG block used only by the local test harness; release builds use full validation (verified in the compiled DLL)."),
        new("Missing Authorization Check", 862, 8.8m, Exploit: true, "Missing_Function_Level_Authorization",
            ["Veracode", "Checkmarx"],
            ["Controllers/CasesController.cs", "Endpoints/DocumentsEndpoints.cs"],
            "The endpoint returns a case by id without checking that the caller owns it or holds the caseworker role (insecure direct object reference).",
            "Add [Authorize] with a policy, and check resource ownership in the handler. Add an integration test that a second user gets 403.",
            "The controller inherits [Authorize(Policy=\"Caseworker\")] from its base class, which the scanner did not resolve."),
        new("Path Traversal", 22, 7.5m, Exploit: true, "Path_Traversal",
            ["Fortify", "Checkmarx"],
            ["Controllers/DownloadController.cs"],
            "A file name from the query string is combined into a disk path without normalization. '../' sequences can read files outside the upload folder.",
            "Resolve the full path and verify it stays under the allowed root; better, store files by generated id and never use client-supplied names.",
            "The file name is a GUID validated by Guid.TryParse before use; traversal characters cannot pass."),
        new("Insecure Deserialization", 502, 8.1m, Exploit: false, "Deserialization_of_Untrusted_Data",
            ["Fortify"],
            ["Messaging/LegacyQueueReader.cs"],
            "BinaryFormatter deserializes messages from a queue that other systems can write to, allowing remote code execution.",
            "Replace BinaryFormatter with System.Text.Json and explicit types. BinaryFormatter is removed in .NET 9.",
            "The queue is local to the build agent and is written only by the same process."),
        new("Log Injection", 117, 4.3m, Exploit: false, "Log_Forging",
            ["SonarQube"],
            ["Middleware/RequestLogging.cs"],
            "Raw request headers are written to logs. Newline characters let an attacker forge log entries and mislead investigations.",
            "Use structured logging with message templates (Serilog / ILogger placeholders); never concatenate request data into the message.",
            "Values are logged through ILogger placeholders, which the structured sink encodes; the rule matched a string interpolation of a constant."),
    ];
}
