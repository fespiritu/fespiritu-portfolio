namespace AppSec.Domain.Risk;

/// <summary>
/// Weights and thresholds for the contextual priority score. Every value is configuration,
/// not code, so a security team can tune the model without a release.
/// </summary>
public sealed record RiskScoringPolicy
{
    /// <summary>Share of the score that comes from the CVSS base score (scaled to 0–100).</summary>
    public decimal CvssWeight { get; init; } = 0.40m;

    /// <summary>Points added when the application is reachable from the internet.</summary>
    public decimal InternetFacingPoints { get; init; } = 30m;

    /// <summary>Points added when the application stores or processes sensitive data (PII, CUI, PHI).</summary>
    public decimal SensitiveDataPoints { get; init; } = 20m;

    /// <summary>Points added when a public exploit exists.</summary>
    public decimal ExploitAvailablePoints { get; init; } = 10m;

    public decimal CriticalThreshold { get; init; } = 80m;
    public decimal HighThreshold { get; init; } = 60m;
    public decimal MediumThreshold { get; init; } = 40m;

    /// <summary>
    /// A CVSS base score at or above this value never gets a priority below <see cref="FloorLevel"/>,
    /// whatever its context. Without it, a 9.8 on an internal app with no exploit scores Low.
    /// </summary>
    public decimal SeverityFloorCvss { get; init; } = 9.0m;

    /// <summary>Findings listed in CISA's Known Exploited Vulnerabilities catalog also get the floor.</summary>
    public bool FloorForKnownExploited { get; init; } = true;

    public RiskLevel FloorLevel { get; init; } = RiskLevel.High;

    public static RiskScoringPolicy Default { get; } = new();
}

/// <summary>The facts about a finding and its application that the score is computed from.</summary>
public sealed record RiskInputs(
    decimal CvssScore,
    bool InternetFacing,
    bool SensitiveData,
    bool ExploitAvailable,
    bool KnownExploited = false);

/// <summary>One line of the "why this priority?" explanation.</summary>
public sealed record RiskFactor(string Name, string Detail, decimal Points);

/// <summary>The result of scoring a finding, including how the score was reached.</summary>
public sealed record RiskAssessment(
    decimal Score,
    RiskLevel Priority,
    RiskLevel Severity,
    IReadOnlyList<RiskFactor> Factors,
    bool FloorApplied,
    string? FloorReason);

/// <summary>
/// Contextual priority:
/// <c>Priority = W × (CVSS / 10 × 100) + InternetFacing + SensitiveData + ExploitAvailable</c>,
/// with the default weights 40 % / 30 / 20 / 10, giving a score from 0 to 100.
/// Severity tells you how bad the bug is in general; priority tells you how urgent it is here.
/// </summary>
public static class RiskScoringEngine
{
    public static RiskAssessment Assess(RiskInputs inputs, RiskScoringPolicy? policy = null)
    {
        policy ??= RiskScoringPolicy.Default;
        var severity = Cvss.SeverityOf(inputs.CvssScore);

        var cvssPoints = Math.Round(policy.CvssWeight * (inputs.CvssScore / Cvss.Max * 100m), 1);
        var factors = new List<RiskFactor>
        {
            new("CVSS base score", $"{inputs.CvssScore:0.0} of 10 × {policy.CvssWeight:P0}", cvssPoints),
            new("Internet facing", inputs.InternetFacing ? "Yes" : "No", inputs.InternetFacing ? policy.InternetFacingPoints : 0m),
            new("Sensitive data", inputs.SensitiveData ? "Yes" : "No", inputs.SensitiveData ? policy.SensitiveDataPoints : 0m),
            new("Exploit available", inputs.ExploitAvailable ? "Yes" : "No", inputs.ExploitAvailable ? policy.ExploitAvailablePoints : 0m),
        };

        var score = Math.Min(100m, factors.Sum(f => f.Points));
        var priority = LevelOf(score, policy);

        string? floorReason = null;
        if (inputs.CvssScore >= policy.SeverityFloorCvss)
        {
            floorReason = $"CVSS {inputs.CvssScore:0.0} is at or above {policy.SeverityFloorCvss:0.0}";
        }
        else if (policy.FloorForKnownExploited && inputs.KnownExploited)
        {
            floorReason = "Listed in CISA Known Exploited Vulnerabilities";
        }

        var floorApplied = floorReason is not null && priority < policy.FloorLevel;
        if (floorApplied)
        {
            priority = policy.FloorLevel;
        }

        return new RiskAssessment(score, priority, severity, factors, floorApplied, floorApplied ? floorReason : null);
    }

    public static RiskLevel LevelOf(decimal score, RiskScoringPolicy policy) => score switch
    {
        _ when score >= policy.CriticalThreshold => RiskLevel.Critical,
        _ when score >= policy.HighThreshold => RiskLevel.High,
        _ when score >= policy.MediumThreshold => RiskLevel.Medium,
        _ => RiskLevel.Low,
    };
}
