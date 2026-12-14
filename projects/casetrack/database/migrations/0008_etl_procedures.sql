-- 0008: ETL. The SSIS package (etl/ssis/ImportApplications.dtsx) loads a CSV into
-- etl.ApplicationStaging as text, then calls this procedure to validate and apply it.

/*
  Validate staged rows, reject bad ones with a reason, and add the good ones.
  - Every value arrives as text; TRY_CONVERT turns bad values into NULL instead of failing the batch.
  - A row is rejected (etl.ImportError) for the first rule it breaks; good rows still load.
  - A case number already in the system is skipped, so re-running the same file is safe (idempotent).
  - Applicants are matched by SSN; new ones are added. This uses INSERT ... WHERE NOT EXISTS under
    a serializable lock rather than the MERGE statement, which has known concurrency and
    filtered-index pitfalls.
  - One transaction: the whole batch applies or none of it does. Returns one summary row.
*/
CREATE PROCEDURE etl.usp_Applications_Merge
    @SourceName nvarchar(260) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @batch uniqueidentifier = NEWID(), @started datetime2(0) = SYSUTCDATETIME(),
            @today date = CAST(SYSDATETIME() AS date);

    BEGIN TRY
        BEGIN TRANSACTION;

        UPDATE etl.ApplicationStaging SET BatchId = @batch WHERE BatchId IS NULL;

        SELECT st.StagingId,
               LTRIM(RTRIM(st.CaseNumber))                         AS CaseNumber,
               LTRIM(RTRIM(st.FirstName))                          AS FirstName,
               LTRIM(RTRIM(st.LastName))                           AS LastName,
               LTRIM(RTRIM(st.Ssn))                                AS Ssn,
               TRY_CONVERT(date, st.DateOfBirth, 23)               AS DateOfBirth,
               LTRIM(RTRIM(st.ZipCode))                            AS ZipCode,
               UPPER(LTRIM(RTRIM(st.ProgramCode)))                 AS ProgramCode,
               UPPER(LTRIM(RTRIM(st.OfficeCode)))                  AS OfficeCode,
               TRY_CONVERT(date, st.SubmittedOn, 23)               AS SubmittedOn,
               TRY_CONVERT(tinyint, st.HouseholdSize)              AS HouseholdSize,
               TRY_CONVERT(decimal(9,2), st.MonthlyIncome)         AS MonthlyIncome,
               ROW_NUMBER() OVER (PARTITION BY LTRIM(RTRIM(st.CaseNumber)) ORDER BY st.StagingId) AS DupInFile
        INTO #rows
        FROM etl.ApplicationStaging AS st
        WHERE st.BatchId = @batch;

        SELECT r.*,
               CASE
                   WHEN r.DupInFile > 1 THEN N'Case number appears more than once in the file.'
                   WHEN r.CaseNumber IS NULL OR r.CaseNumber NOT LIKE 'CT-[0-9][0-9][0-9][0-9]-[0-9][0-9][0-9][0-9][0-9][0-9]'
                        THEN N'Case number is missing or not in the format CT-YYYY-NNNNNN.'
                   WHEN NULLIF(r.FirstName, N'') IS NULL OR NULLIF(r.LastName, N'') IS NULL THEN N'First and last name are required.'
                   WHEN LEN(r.FirstName) > 50 OR LEN(r.LastName) > 50 THEN N'Name is longer than 50 characters.'
                   WHEN r.Ssn IS NULL OR r.Ssn NOT LIKE '[0-9][0-9][0-9]-[0-9][0-9]-[0-9][0-9][0-9][0-9]' THEN N'SSN is missing or not in the format NNN-NN-NNNN.'
                   WHEN r.DateOfBirth IS NULL OR r.DateOfBirth > @today THEN N'Date of birth is missing or not a valid past date (YYYY-MM-DD).'
                   WHEN r.ZipCode IS NULL OR r.ZipCode NOT LIKE '[0-9][0-9][0-9][0-9][0-9]' THEN N'ZIP code must be 5 digits.'
                   WHEN NOT EXISTS (SELECT 1 FROM app.Program AS p WHERE p.ProgramCode = r.ProgramCode) THEN N'Unknown program code.'
                   WHEN NOT EXISTS (SELECT 1 FROM app.Office AS o WHERE o.OfficeCode = r.OfficeCode) THEN N'Unknown office code.'
                   WHEN r.SubmittedOn IS NULL OR r.SubmittedOn > @today THEN N'Submitted date is missing or in the future.'
                   WHEN r.HouseholdSize IS NULL OR r.HouseholdSize NOT BETWEEN 1 AND 20 THEN N'Household size must be 1 to 20.'
                   WHEN r.MonthlyIncome IS NULL OR r.MonthlyIncome < 0 THEN N'Monthly income must be a number of 0 or more.'
               END AS Reason
        INTO #checked
        FROM #rows AS r;

        INSERT etl.ImportError (BatchId, CaseNumber, Reason)
        SELECT @batch, LEFT(c.CaseNumber, 50), c.Reason FROM #checked AS c WHERE c.Reason IS NOT NULL;

        SELECT c.* INTO #good
        FROM #checked AS c
        WHERE c.Reason IS NULL
          AND NOT EXISTS (SELECT 1 FROM app.Application AS a WHERE a.CaseNumber = c.CaseNumber);

        INSERT app.Applicant (FirstName, LastName, Ssn, DateOfBirth, ZipCode)
        SELECT g.FirstName, g.LastName, g.Ssn, g.DateOfBirth, g.ZipCode
        FROM (SELECT *, ROW_NUMBER() OVER (PARTITION BY Ssn ORDER BY StagingId) AS rn FROM #good) AS g
        WHERE g.rn = 1
          AND NOT EXISTS (SELECT 1 FROM app.Applicant AS p WITH (UPDLOCK, HOLDLOCK) WHERE p.Ssn = g.Ssn);

        DECLARE @inserted TABLE (ApplicationId int);

        INSERT app.Application (CaseNumber, ApplicantId, ProgramCode, OfficeId, StatusCode, SubmittedOn, HouseholdSize, MonthlyIncome)
        OUTPUT inserted.ApplicationId INTO @inserted
        SELECT g.CaseNumber, p.ApplicantId, g.ProgramCode, o.OfficeId, 'Submitted', g.SubmittedOn, g.HouseholdSize, g.MonthlyIncome
        FROM #good AS g
        JOIN app.Applicant AS p ON p.Ssn = g.Ssn
        JOIN app.Office AS o    ON o.OfficeCode = g.OfficeCode;

        INSERT app.StatusHistory (ApplicationId, FromStatus, ToStatus, ChangedBy, Note)
        SELECT i.ApplicationId, NULL, 'Submitted', N'ssis-import', CONCAT(N'Imported from ', COALESCE(@SourceName, N'file'))
        FROM @inserted AS i;

        DECLARE @read int = (SELECT COUNT(*) FROM #rows),
                @ins  int = (SELECT COUNT(*) FROM @inserted),
                @rej  int = (SELECT COUNT(*) FROM #checked WHERE Reason IS NOT NULL);

        INSERT etl.ImportLog (BatchId, SourceName, StartedAt, FinishedAt, RowsRead, RowsInserted, RowsSkipped, RowsRejected)
        VALUES (@batch, @SourceName, @started, SYSUTCDATETIME(), @read, @ins, @read - @ins - @rej, @rej);

        DELETE etl.ApplicationStaging WHERE BatchId = @batch;

        COMMIT TRANSACTION;

        SELECT @batch AS BatchId, @read AS RowsRead, @ins AS RowsInserted, @read - @ins - @rej AS RowsSkipped, @rej AS RowsRejected;
    END TRY
    BEGIN CATCH
        IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
GO
