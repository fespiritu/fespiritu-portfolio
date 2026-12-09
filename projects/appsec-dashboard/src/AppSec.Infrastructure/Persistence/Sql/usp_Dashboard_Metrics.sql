/*
    dbo.usp_Dashboard_Metrics
    Everything the dashboard shows, in one round trip (8 result sets), read with Dapper's QueryMultiple.

    Codes (stored as int, mapped to names in C#):
      Status:            0 New, 1 Validated, 2 FalsePositive, 3 Assigned, 4 RemediationInProgress, 5 Closed
      Severity/Priority: 0 None, 1 Low, 2 Medium, 3 High, 4 Critical

    Definitions:
      Open                    = not Closed and not False Positive.
      Critical findings       = open findings whose contextual PRIORITY is Critical.
      SLA breach              = open, and FirstSeen + SLA days (by priority) is before @AsOf.
      Mean time to remediate  = average of ClosedAt - FirstSeen, in days, for findings closed in the last 90 days.
*/
CREATE OR ALTER PROCEDURE dbo.usp_Dashboard_Metrics
    @AsOf        datetimeoffset(7),
    @SlaCritical int = 15,
    @SlaHigh     int = 30,
    @SlaMedium   int = 90,
    @SlaLow      int = 180
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @Since datetimeoffset(7) = DATEADD(day, -90, @AsOf);

    -- 1. Headline numbers
    SELECT
        TotalFindings    = COUNT(*),
        CriticalFindings = SUM(CASE WHEN f.Priority = 4 AND f.Status NOT IN (2, 5) THEN 1 ELSE 0 END),
        OpenFindings     = SUM(CASE WHEN f.Status NOT IN (2, 5) THEN 1 ELSE 0 END),
        FalsePositives   = SUM(CASE WHEN f.Status = 2 THEN 1 ELSE 0 END),
        SlaBreaches      = SUM(CASE WHEN f.Status NOT IN (2, 5)
                                     AND DATEADD(day, CASE f.Priority WHEN 4 THEN @SlaCritical
                                                                      WHEN 3 THEN @SlaHigh
                                                                      WHEN 2 THEN @SlaMedium
                                                                      ELSE @SlaLow END, f.FirstSeen) < @AsOf
                                   THEN 1 ELSE 0 END),
        MeanTimeToRemediateDays = CAST(AVG(CASE WHEN f.Status = 5 AND f.ClosedAt >= @Since
                                               THEN DATEDIFF(minute, f.FirstSeen, f.ClosedAt) / 1440.0 END) AS decimal(9, 1)),
        ClosedLast90Days = SUM(CASE WHEN f.Status = 5 AND f.ClosedAt >= @Since THEN 1 ELSE 0 END)
    FROM dbo.Findings AS f;

    -- 2. All findings by scanner severity
    SELECT Code = f.Severity, [Count] = COUNT(*)
    FROM dbo.Findings AS f
    GROUP BY f.Severity;

    -- 3. Open findings by contextual priority
    SELECT Code = f.Priority, [Count] = COUNT(*)
    FROM dbo.Findings AS f
    WHERE f.Status NOT IN (2, 5)
    GROUP BY f.Priority;

    -- 4. All findings by status
    SELECT Code = f.Status, [Count] = COUNT(*)
    FROM dbo.Findings AS f
    GROUP BY f.Status;

    -- 5 and 6. True positives by OWASP category (false positives excluded: they are not risk)
    SELECT Label = f.Owasp2021, [Count] = COUNT(*)
    FROM dbo.Findings AS f
    WHERE f.Status <> 2
    GROUP BY f.Owasp2021
    ORDER BY [Count] DESC, Label;

    SELECT Label = f.Owasp2025, [Count] = COUNT(*)
    FROM dbo.Findings AS f
    WHERE f.Status <> 2
    GROUP BY f.Owasp2025
    ORDER BY [Count] DESC, Label;

    -- 7. Age of open findings
    WITH aged AS (
        SELECT AgeDays = DATEDIFF(day, f.FirstSeen, @AsOf)
        FROM dbo.Findings AS f
        WHERE f.Status NOT IN (2, 5)
    ), buckets AS (
        SELECT SortOrder, Label FROM (VALUES (1, N'0–7 days'), (2, N'8–30 days'), (3, N'31–90 days'), (4, N'91–180 days'), (5, N'Over 180 days')) AS v(SortOrder, Label)
    )
    SELECT b.Label, [Count] = COUNT(a.AgeDays)
    FROM buckets AS b
    LEFT JOIN aged AS a
        ON b.SortOrder = CASE WHEN a.AgeDays <= 7 THEN 1 WHEN a.AgeDays <= 30 THEN 2 WHEN a.AgeDays <= 90 THEN 3 WHEN a.AgeDays <= 180 THEN 4 ELSE 5 END
    GROUP BY b.SortOrder, b.Label
    ORDER BY b.SortOrder;

    -- 8. Mean time to remediate by severity (last 90 days)
    SELECT Code = f.Severity,
           ClosedCount = COUNT(*),
           MeanDays = CAST(AVG(DATEDIFF(minute, f.FirstSeen, f.ClosedAt) / 1440.0) AS decimal(9, 1))
    FROM dbo.Findings AS f
    WHERE f.Status = 5 AND f.ClosedAt >= @Since
    GROUP BY f.Severity;
END
