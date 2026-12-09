-- 0006: procedures used by the API. All run AS casetrack_app (see 0002): least privilege, and
-- personal data leaves the database masked.

CREATE PROCEDURE app.usp_Lookups
WITH EXECUTE AS 'casetrack_app'
AS
BEGIN
    SET NOCOUNT ON;
    SELECT OfficeCode, Name, County FROM app.Office ORDER BY Name;
    SELECT ProgramCode, Name, ProcessingDays FROM app.Program ORDER BY Name;
    SELECT StatusCode, Name, IsFinal FROM app.ApplicationStatus ORDER BY SortOrder;
END
GO

/*
  Paged search with optional filters.

  - Sort column and direction come from an allow-list and are the ONLY text concatenated into the
    statement; every value is a parameter passed to sp_executesql. (Concatenating a request value
    here would be SQL injection; an allow-listed column name is not.)
  - Only the filters actually supplied are added to the WHERE clause, so each combination gets a
    plan shaped for it, and the optimizer can seek on IX_Application_Office_Status_Submitted.
  - Name search is a prefix search (LIKE N'Gar%'), which can use an index; '%Gar%' could not.
*/
CREATE PROCEDURE app.usp_Application_Search
    @Search        nvarchar(50) = NULL,   -- case number prefix (CT-...) or last name prefix
    @OfficeCode    char(3)      = NULL,
    @ProgramCode   varchar(10)  = NULL,
    @StatusCode    varchar(20)  = NULL,
    @SubmittedFrom date         = NULL,
    @SubmittedTo   date         = NULL,
    @OverdueOnly   bit          = 0,
    @SortBy        varchar(20)  = 'SubmittedOn',
    @SortDesc      bit          = 1,
    @Page          int          = 1,
    @PageSize      int          = 25
WITH EXECUTE AS 'casetrack_app'
AS
BEGIN
    SET NOCOUNT ON;

    IF @Page < 1 OR @PageSize NOT BETWEEN 1 AND 100
        THROW 50010, 'Page must be 1 or more and page size between 1 and 100.', 1;

    DECLARE @orderColumn nvarchar(60) =
        CASE @SortBy
            WHEN 'CaseNumber'  THEN N'a.CaseNumber'
            WHEN 'Applicant'   THEN N'p.LastName, p.FirstName'
            WHEN 'Program'     THEN N'a.ProgramCode'
            WHEN 'Office'      THEN N'o.Name'
            WHEN 'Status'      THEN N's.SortOrder'
            WHEN 'DaysOpen'    THEN N'a.SubmittedOn'     -- older = more days open
            ELSE                    N'a.SubmittedOn'
        END;
    DECLARE @direction nvarchar(4) =
        CASE WHEN (@SortBy = 'DaysOpen' AND @SortDesc = 1) OR (@SortBy <> 'DaysOpen' AND @SortDesc = 0)
             THEN N'ASC' ELSE N'DESC' END;

    DECLARE @isCaseNumber bit = CASE WHEN @Search LIKE N'CT-%' THEN 1 ELSE 0 END;
    DECLARE @prefix nvarchar(51) = REPLACE(REPLACE(REPLACE(@Search, N'[', N'[[]'), N'%', N'[%]'), N'_', N'[_]') + N'%';

    DECLARE @sql nvarchar(max) = N'
        SELECT a.ApplicationId, a.CaseNumber,
               p.LastName + N'', '' + p.FirstName AS ApplicantName,
               a.ProgramCode, pr.Name AS ProgramName,
               o.OfficeCode, o.Name AS OfficeName,
               a.StatusCode, s.Name AS StatusName,
               a.SubmittedOn, a.DecidedOn,
               DATEDIFF(DAY, a.SubmittedOn, COALESCE(a.DecidedOn, CAST(SYSDATETIME() AS date))) AS DaysOpen,
               DATEADD(DAY, pr.ProcessingDays, a.SubmittedOn) AS DueOn,
               CAST(CASE WHEN s.IsFinal = 0 AND DATEADD(DAY, pr.ProcessingDays, a.SubmittedOn) < CAST(SYSDATETIME() AS date)
                         THEN 1 ELSE 0 END AS bit) AS IsOverdue,
               c.FullName AS CaseworkerName,
               COUNT(*) OVER () AS TotalCount
        FROM app.Application AS a
        JOIN app.Applicant AS p          ON p.ApplicantId = a.ApplicantId
        JOIN app.Program AS pr           ON pr.ProgramCode = a.ProgramCode
        JOIN app.Office AS o             ON o.OfficeId = a.OfficeId
        JOIN app.ApplicationStatus AS s  ON s.StatusCode = a.StatusCode
        LEFT JOIN app.Caseworker AS c    ON c.CaseworkerId = a.CaseworkerId
        WHERE 1 = 1';

    IF @Search IS NOT NULL AND @isCaseNumber = 1 SET @sql += N' AND a.CaseNumber LIKE @prefix';
    IF @Search IS NOT NULL AND @isCaseNumber = 0 SET @sql += N' AND p.LastName LIKE @prefix';
    IF @OfficeCode    IS NOT NULL SET @sql += N' AND o.OfficeCode = @OfficeCode';
    IF @ProgramCode   IS NOT NULL SET @sql += N' AND a.ProgramCode = @ProgramCode';
    IF @StatusCode    IS NOT NULL SET @sql += N' AND a.StatusCode = @StatusCode';
    IF @SubmittedFrom IS NOT NULL SET @sql += N' AND a.SubmittedOn >= @SubmittedFrom';
    IF @SubmittedTo   IS NOT NULL SET @sql += N' AND a.SubmittedOn <= @SubmittedTo';
    IF @OverdueOnly = 1 SET @sql += N' AND s.IsFinal = 0 AND a.SubmittedOn < DATEADD(DAY, -pr.ProcessingDays, CAST(SYSDATETIME() AS date))';

    SET @sql += N'
        ORDER BY ' + @orderColumn + N' ' + @direction + N', a.ApplicationId ' + @direction + N'
        OFFSET (@Page - 1) * @PageSize ROWS FETCH NEXT @PageSize ROWS ONLY;';

    EXEC sys.sp_executesql @sql,
        N'@prefix nvarchar(51), @OfficeCode char(3), @ProgramCode varchar(10), @StatusCode varchar(20),
          @SubmittedFrom date, @SubmittedTo date, @Page int, @PageSize int',
        @prefix, @OfficeCode, @ProgramCode, @StatusCode, @SubmittedFrom, @SubmittedTo, @Page, @PageSize;
END
GO

-- One application: details (personal data masked), history, and the statuses it may move to.
CREATE PROCEDURE app.usp_Application_Get
    @ApplicationId int
WITH EXECUTE AS 'casetrack_app'
AS
BEGIN
    SET NOCOUNT ON;

    SELECT a.ApplicationId, a.CaseNumber,
           p.FirstName, p.LastName, p.Ssn, p.DateOfBirth, p.Email, p.ZipCode,
           a.ProgramCode, pr.Name AS ProgramName, pr.ProcessingDays,
           o.OfficeCode, o.Name AS OfficeName,
           a.StatusCode, s.Name AS StatusName, s.IsFinal,
           a.SubmittedOn, a.DecidedOn,
           DATEADD(DAY, pr.ProcessingDays, a.SubmittedOn) AS DueOn,
           a.HouseholdSize, a.MonthlyIncome,
           c.FullName AS CaseworkerName,
           a.RowVer
    FROM app.Application AS a
    JOIN app.Applicant AS p         ON p.ApplicantId = a.ApplicantId
    JOIN app.Program AS pr          ON pr.ProgramCode = a.ProgramCode
    JOIN app.Office AS o            ON o.OfficeId = a.OfficeId
    JOIN app.ApplicationStatus AS s ON s.StatusCode = a.StatusCode
    LEFT JOIN app.Caseworker AS c   ON c.CaseworkerId = a.CaseworkerId
    WHERE a.ApplicationId = @ApplicationId;

    SELECT h.FromStatus, h.ToStatus, h.ChangedAt, h.ChangedBy, h.Note
    FROM app.StatusHistory AS h
    WHERE h.ApplicationId = @ApplicationId
    ORDER BY h.ChangedAt, h.StatusHistoryId;

    SELECT t.ToStatus AS StatusCode, s.Name, t.RequiresNote
    FROM app.Application AS a
    JOIN app.StatusTransition AS t  ON t.FromStatus = a.StatusCode
    JOIN app.ApplicationStatus AS s ON s.StatusCode = t.ToStatus
    WHERE a.ApplicationId = @ApplicationId
    ORDER BY s.SortOrder;
END
GO

/*
  Status change, all or nothing:
  - optimistic concurrency: the caller sends the RowVer it read; if someone changed the row since,
    nothing is written and error 50002 is raised;
  - the move must exist in app.StatusTransition (50001), with a note where required (50003);
  - the update and the history row commit together, or neither does.
  Errors 50001-50003 map to HTTP 409 / 422 in the API.
*/
CREATE PROCEDURE app.usp_Application_UpdateStatus
    @ApplicationId int,
    @ToStatus      varchar(20),
    @Note          nvarchar(500) = NULL,
    @ChangedBy     nvarchar(120),
    @RowVer        binary(8)
WITH EXECUTE AS 'casetrack_app'
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    BEGIN TRY
        BEGIN TRANSACTION;

        DECLARE @from varchar(20), @current binary(8), @requiresNote bit, @isFinal bit;

        SELECT @from = a.StatusCode, @current = a.RowVer
        FROM app.Application AS a WITH (UPDLOCK, HOLDLOCK)
        WHERE a.ApplicationId = @ApplicationId;

        IF @from IS NULL
            THROW 50004, 'Application not found.', 1;

        IF @current <> @RowVer
            THROW 50002, 'This application was changed by someone else. Reload it and try again.', 1;

        SELECT @requiresNote = t.RequiresNote
        FROM app.StatusTransition AS t
        WHERE t.FromStatus = @from AND t.ToStatus = @ToStatus;

        IF @requiresNote IS NULL
        BEGIN
            DECLARE @msg nvarchar(200) = CONCAT(N'An application cannot move from ', @from, N' to ', @ToStatus, N'.');
            THROW 50001, @msg, 1;
        END

        IF @requiresNote = 1 AND LEN(LTRIM(RTRIM(COALESCE(@Note, N'')))) < 10
            THROW 50003, 'This change needs a note of at least 10 characters explaining the reason.', 1;

        SELECT @isFinal = IsFinal FROM app.ApplicationStatus WHERE StatusCode = @ToStatus;

        UPDATE app.Application
        SET StatusCode = @ToStatus,
            DecidedOn  = CASE WHEN @isFinal = 1 THEN CAST(SYSDATETIME() AS date) ELSE NULL END,
            UpdatedAt  = SYSUTCDATETIME()
        WHERE ApplicationId = @ApplicationId;

        INSERT app.StatusHistory (ApplicationId, FromStatus, ToStatus, ChangedBy, Note)
        VALUES (@ApplicationId, @from, @ToStatus, @ChangedBy, NULLIF(LTRIM(RTRIM(@Note)), N''));

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
GO
