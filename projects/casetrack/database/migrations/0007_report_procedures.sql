-- 0007: reporting procedures. Used by the SSRS report (reporting/ssrs/CaseAgingReport.rdl) and by
-- the API's /api/reports/case-aging endpoint, so the report and the web page always agree.

-- Parameter list for the report's Office drop-down, with an "All offices" choice first.
CREATE PROCEDURE rpt.usp_Report_OfficeList
AS
BEGIN
    SET NOCOUNT ON;
    SELECT 'ALL' AS OfficeCode, N'All offices' AS Name, 0 AS SortKey
    UNION ALL
    SELECT OfficeCode, Name, 1 FROM app.Office
    ORDER BY SortKey, Name;
END
GO

/*
  Case aging and timeliness, per office and program, for applications submitted in a date range.
    Open_*        open applications by days open (0-15, 16-30, 31-45, 46-60, over 60)
    OverdueOpen   open applications past the program's processing standard
    DecidedOnTime decided within the processing standard; TimelinessPct = on time / decided
  The date range is capped at 366 days so a public caller cannot ask for an unbounded scan.
*/
CREATE PROCEDURE rpt.usp_Report_CaseAging
    @OfficeCode    varchar(3) = 'ALL',
    @SubmittedFrom date,
    @SubmittedTo   date
AS
BEGIN
    SET NOCOUNT ON;

    IF @SubmittedFrom IS NULL OR @SubmittedTo IS NULL OR @SubmittedFrom > @SubmittedTo
        THROW 50020, 'Choose a start date on or before the end date.', 1;
    IF DATEDIFF(DAY, @SubmittedFrom, @SubmittedTo) > 366
        THROW 50021, 'The date range can be at most one year.', 1;
    IF @OfficeCode <> 'ALL' AND NOT EXISTS (SELECT 1 FROM app.Office WHERE OfficeCode = @OfficeCode)
        THROW 50022, 'Unknown office.', 1;

    DECLARE @today date = CAST(SYSDATETIME() AS date);

    WITH scoped AS
    (
        SELECT a.OfficeId, a.ProgramCode, s.IsFinal, a.SubmittedOn, a.DecidedOn, a.StatusCode,
               DATEDIFF(DAY, a.SubmittedOn, @today) AS DaysOpen,
               pr.ProcessingDays
        FROM app.Application AS a
        JOIN app.ApplicationStatus AS s ON s.StatusCode = a.StatusCode
        JOIN app.Program AS pr          ON pr.ProgramCode = a.ProgramCode
        JOIN app.Office AS o            ON o.OfficeId = a.OfficeId
        WHERE a.SubmittedOn >= @SubmittedFrom
          AND a.SubmittedOn <= @SubmittedTo
          AND (@OfficeCode = 'ALL' OR o.OfficeCode = @OfficeCode)
    )
    SELECT o.OfficeCode,
           o.Name                                                                   AS OfficeName,
           pr.ProgramCode,
           pr.Name                                                                  AS ProgramName,
           pr.ProcessingDays,
           COUNT(*)                                                                 AS Received,
           SUM(CASE WHEN x.IsFinal = 0 THEN 1 ELSE 0 END)                           AS OpenCount,
           SUM(CASE WHEN x.IsFinal = 0 AND x.DaysOpen <= 15 THEN 1 ELSE 0 END)      AS Open_0_15,
           SUM(CASE WHEN x.IsFinal = 0 AND x.DaysOpen BETWEEN 16 AND 30 THEN 1 ELSE 0 END) AS Open_16_30,
           SUM(CASE WHEN x.IsFinal = 0 AND x.DaysOpen BETWEEN 31 AND 45 THEN 1 ELSE 0 END) AS Open_31_45,
           SUM(CASE WHEN x.IsFinal = 0 AND x.DaysOpen BETWEEN 46 AND 60 THEN 1 ELSE 0 END) AS Open_46_60,
           SUM(CASE WHEN x.IsFinal = 0 AND x.DaysOpen > 60 THEN 1 ELSE 0 END)       AS Open_Over60,
           SUM(CASE WHEN x.IsFinal = 0 AND x.DaysOpen > x.ProcessingDays THEN 1 ELSE 0 END) AS OverdueOpen,
           SUM(CASE WHEN x.IsFinal = 1 THEN 1 ELSE 0 END)                           AS Decided,
           SUM(CASE WHEN x.IsFinal = 1 AND DATEDIFF(DAY, x.SubmittedOn, x.DecidedOn) <= x.ProcessingDays
                    THEN 1 ELSE 0 END)                                              AS DecidedOnTime,
           CAST(100.0 * SUM(CASE WHEN x.IsFinal = 1 AND DATEDIFF(DAY, x.SubmittedOn, x.DecidedOn) <= x.ProcessingDays
                                 THEN 1 ELSE 0 END)
                / NULLIF(SUM(CASE WHEN x.IsFinal = 1 THEN 1 ELSE 0 END), 0) AS decimal(5,1)) AS TimelinessPct,
           CAST(AVG(CASE WHEN x.IsFinal = 1 THEN 1.0 * DATEDIFF(DAY, x.SubmittedOn, x.DecidedOn) END)
                AS decimal(6,1))                                                    AS AvgDaysToDecision
    FROM scoped AS x
    JOIN app.Office AS o   ON o.OfficeId = x.OfficeId
    JOIN app.Program AS pr ON pr.ProgramCode = x.ProgramCode
    GROUP BY o.OfficeCode, o.Name, pr.ProgramCode, pr.Name, pr.ProcessingDays
    ORDER BY o.Name, pr.Name;
END
GO
