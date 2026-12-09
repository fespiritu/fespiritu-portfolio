namespace AppSec.Domain.Entities;

/// <summary>A team that owns applications and receives remediation tickets.</summary>
public sealed class Team
{
    private Team() { }

    public Team(string name, string contact)
    {
        Name = name;
        Contact = contact;
    }

    public int Id { get; private set; }
    public string Name { get; private set; } = "";
    public string Contact { get; private set; } = "";
}

/// <summary>
/// An application in the portfolio being scanned. Its exposure and data sensitivity feed the
/// priority score, so the same bug ranks differently in different applications.
/// </summary>
public sealed class BusinessApplication
{
    private BusinessApplication() { }

    public BusinessApplication(string name, bool internetFacing, bool handlesSensitiveData, Team owningTeam)
    {
        Name = name;
        InternetFacing = internetFacing;
        HandlesSensitiveData = handlesSensitiveData;
        OwningTeam = owningTeam;
    }

    public int Id { get; private set; }
    public string Name { get; private set; } = "";
    public bool InternetFacing { get; private set; }

    /// <summary>Stores or processes PII, CUI, PHI or similar regulated data.</summary>
    public bool HandlesSensitiveData { get; private set; }

    public int OwningTeamId { get; private set; }
    public Team OwningTeam { get; private set; } = null!;
}

/// <summary>A security tool that reports findings.</summary>
public sealed class Scanner
{
    private Scanner() { }

    public Scanner(string name, ScannerType type, bool isRealTool)
    {
        Name = name;
        Type = type;
        IsRealTool = isRealTool;
    }

    public int Id { get; private set; }
    public string Name { get; private set; } = "";
    public ScannerType Type { get; private set; }

    /// <summary>True for tools actually run against this repo (Semgrep, gitleaks, ...); false for seed-data labels.</summary>
    public bool IsRealTool { get; private set; }
}
