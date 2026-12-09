using AppSec.Domain;
using AppSec.Domain.Risk;

namespace AppSec.Domain.Tests;

public class RiskScoringEngineTests
{
    [Theory]
    // cvss, internet, sensitive, exploit, expected score, expected priority
    [InlineData(6.5, true, true, true, 86.0, RiskLevel.Critical)] // contextual risk outranks raw severity
    [InlineData(10.0, true, true, true, 100.0, RiskLevel.Critical)]
    [InlineData(0.0, false, false, false, 0.0, RiskLevel.Low)]
    [InlineData(5.0, true, false, false, 50.0, RiskLevel.Medium)]
    [InlineData(7.5, true, false, false, 60.0, RiskLevel.High)] // exactly on the High threshold
    [InlineData(5.0, false, true, false, 40.0, RiskLevel.Medium)] // exactly on the Medium threshold
    [InlineData(4.9, false, true, false, 39.6, RiskLevel.Low)] // just under Medium
    [InlineData(8.8, true, false, true, 75.2, RiskLevel.High)]
    [InlineData(9.1, false, true, true, 66.4, RiskLevel.High)] // RISK-MODEL.md worked example
    [InlineData(4.3, true, false, false, 47.2, RiskLevel.Medium)] // RISK-MODEL.md worked example
    [InlineData(7.5, true, true, false, 80.0, RiskLevel.Critical)] // exactly on the Critical threshold
    [InlineData(7.4, true, true, false, 79.6, RiskLevel.High)] // just under Critical
    [InlineData(7.4, true, false, false, 59.6, RiskLevel.Medium)] // just under High
    public void Score_and_priority_follow_the_weighted_formula(
        double cvss, bool internet, bool sensitive, bool exploit, double expectedScore, RiskLevel expected)
    {
        var result = RiskScoringEngine.Assess(new RiskInputs((decimal)cvss, internet, sensitive, exploit));

        Assert.Equal((decimal)expectedScore, result.Score);
        Assert.Equal(expected, result.Priority);
    }

    [Fact]
    public void Critical_cvss_on_an_internal_app_scores_low_but_the_floor_lifts_it_to_high()
    {
        var result = RiskScoringEngine.Assess(new RiskInputs(9.8m, InternetFacing: false, SensitiveData: false, ExploitAvailable: false));

        Assert.Equal(39.2m, result.Score);
        Assert.Equal(RiskLevel.Critical, result.Severity);
        Assert.Equal(RiskLevel.High, result.Priority);
        Assert.True(result.FloorApplied);
        Assert.Contains("9.8", result.FloorReason);
    }

    [Fact]
    public void Floor_never_lowers_a_priority_that_is_already_above_it()
    {
        var result = RiskScoringEngine.Assess(new RiskInputs(9.8m, true, true, true));

        Assert.Equal(RiskLevel.Critical, result.Priority);
        Assert.False(result.FloorApplied);
        Assert.Null(result.FloorReason);
    }

    [Fact]
    public void Known_exploited_vulnerability_gets_the_floor_even_with_a_modest_cvss()
    {
        var result = RiskScoringEngine.Assess(new RiskInputs(5.3m, false, false, false, KnownExploited: true));

        Assert.Equal(RiskLevel.High, result.Priority);
        Assert.Equal("Listed in CISA Known Exploited Vulnerabilities", result.FloorReason);
    }

    [Fact]
    public void Floor_can_be_switched_off_by_policy()
    {
        var policy = RiskScoringPolicy.Default with { SeverityFloorCvss = 11m, FloorForKnownExploited = false };

        var result = RiskScoringEngine.Assess(new RiskInputs(9.8m, false, false, false, KnownExploited: true), policy);

        Assert.Equal(RiskLevel.Low, result.Priority);
        Assert.False(result.FloorApplied);
    }

    [Fact]
    public void Factors_explain_every_point_of_the_score()
    {
        var result = RiskScoringEngine.Assess(new RiskInputs(6.5m, true, true, true));

        Assert.Equal(4, result.Factors.Count);
        Assert.Equal(result.Score, result.Factors.Sum(f => f.Points));
        Assert.Equal(26.0m, result.Factors[0].Points);
    }

    [Theory]
    [InlineData(0.0, RiskLevel.None)]
    [InlineData(0.1, RiskLevel.Low)]
    [InlineData(3.9, RiskLevel.Low)]
    [InlineData(4.0, RiskLevel.Medium)]
    [InlineData(6.9, RiskLevel.Medium)]
    [InlineData(7.0, RiskLevel.High)]
    [InlineData(8.9, RiskLevel.High)]
    [InlineData(9.0, RiskLevel.Critical)]
    [InlineData(10.0, RiskLevel.Critical)]
    public void Severity_uses_the_published_cvss_bands(double cvss, RiskLevel expected) =>
        Assert.Equal(expected, Cvss.SeverityOf((decimal)cvss));

    [Theory]
    [InlineData(-0.1)]
    [InlineData(10.1)]
    public void Cvss_outside_zero_to_ten_is_rejected(double cvss) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Cvss.SeverityOf((decimal)cvss));
}
