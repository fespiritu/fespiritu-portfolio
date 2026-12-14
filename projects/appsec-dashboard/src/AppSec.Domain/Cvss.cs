namespace AppSec.Domain;

/// <summary>
/// CVSS base score helpers. The qualitative bands are the ones the CVSS v3.1 and v4.0
/// specifications publish: 0.0 None, 0.1–3.9 Low, 4.0–6.9 Medium, 7.0–8.9 High, 9.0–10.0 Critical.
/// </summary>
public static class Cvss
{
    public const decimal Min = 0.0m;
    public const decimal Max = 10.0m;

    public static bool IsValid(decimal score) => score is >= Min and <= Max;

    /// <summary>The scanner-side severity of a CVSS base score. This is not the triage priority.</summary>
    public static RiskLevel SeverityOf(decimal score)
    {
        if (!IsValid(score))
        {
            throw new ArgumentOutOfRangeException(nameof(score), score, "A CVSS base score is between 0.0 and 10.0.");
        }

        return score switch
        {
            0.0m => RiskLevel.None,
            < 4.0m => RiskLevel.Low,
            < 7.0m => RiskLevel.Medium,
            < 9.0m => RiskLevel.High,
            _ => RiskLevel.Critical,
        };
    }
}
