-- 0004: synthetic data, set-based (no loops): 150,000 applicants, 200,000 applications, their history.
-- Deterministic: the same row number always produces the same values, so runs are comparable.
-- Dates are relative to the day the migration runs, so the aging report always has current work.
-- SSNs all start with 9: numbers in the 9xx area are never issued as SSNs, so none can be real.

SET NOCOUNT ON;

DECLARE @today date = CAST(SYSDATETIME() AS date);

-- Number generator: 10 x 10 x 10 = 1,000 rows, squared = 1,000,000.
WITH e1(n) AS (SELECT 1 FROM (VALUES (1),(1),(1),(1),(1),(1),(1),(1),(1),(1)) AS v(n)),
     e3(n) AS (SELECT 1 FROM e1 AS a CROSS JOIN e1 AS b CROSS JOIN e1 AS c),
     nums  AS (SELECT TOP (150000) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS n FROM e3 AS a CROSS JOIN e3 AS b),
     firsts AS (SELECT ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) - 1 AS i, name FROM (VALUES
        (N'James'),(N'Maria'),(N'Wei'),(N'Aisha'),(N'Carlos'),(N'Emily'),(N'Nguyen'),(N'Fatima'),(N'David'),(N'Sofia'),
        (N'Michael'),(N'Priya'),(N'Jose'),(N'Hannah'),(N'Ahmed'),(N'Grace'),(N'Luis'),(N'Mei'),(N'Daniel'),(N'Olivia'),
        (N'Kwame'),(N'Ana'),(N'Robert'),(N'Leila'),(N'Thomas'),(N'Yuki'),(N'Miguel'),(N'Chloe'),(N'Samuel'),(N'Amara'),
        (N'Joseph'),(N'Isabel'),(N'Omar'),(N'Ruth'),(N'Andre'),(N'Lena'),(N'Victor'),(N'Zara'),(N'Peter'),(N'Elena')) AS v(name)),
     lasts AS (SELECT ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) - 1 AS i, name FROM (VALUES
        (N'Smith'),(N'Garcia'),(N'Chen'),(N'Johnson'),(N'Rodriguez'),(N'Nguyen'),(N'Williams'),(N'Martinez'),(N'Kim'),(N'Brown'),
        (N'Lopez'),(N'Patel'),(N'Davis'),(N'Hernandez'),(N'Wong'),(N'Miller'),(N'Gonzalez'),(N'Singh'),(N'Wilson'),(N'Perez'),
        (N'Anderson'),(N'Sanchez'),(N'Tran'),(N'Taylor'),(N'Ramirez'),(N'Ali'),(N'Thomas'),(N'Torres'),(N'Park'),(N'Moore'),
        (N'Flores'),(N'Khan'),(N'Jackson'),(N'Rivera'),(N'Le'),(N'White'),(N'Gomez'),(N'Okafor'),(N'Harris'),(N'Diaz'),
        (N'Martin'),(N'Reyes'),(N'Lee'),(N'Thompson'),(N'Cruz'),(N'Ahmed'),(N'Clark'),(N'Morales'),(N'Lewis'),(N'Ortiz')) AS v(name))
INSERT app.Applicant (FirstName, LastName, Ssn, DateOfBirth, Email, ZipCode)
SELECT f.name,
       l.name,
       '9' + LEFT(d.digits, 2) + '-' + SUBSTRING(d.digits, 3, 2) + '-' + RIGHT(d.digits, 4),
       DATEADD(DAY, -(6570 + (nums.n * 37) % 21900), @today),            -- age 18 to 78
       CASE WHEN nums.n % 4 = 0 THEN NULL
            ELSE LOWER(f.name) + '.' + LOWER(l.name) + CAST(nums.n AS varchar(10)) + '@example.com' END,
       '9' + RIGHT('0000' + CAST((nums.n * 13) % 10000 AS varchar(5)), 4)
FROM nums
CROSS APPLY (SELECT RIGHT('00000000' + CAST(nums.n AS varchar(10)), 8) AS digits) AS d
JOIN firsts AS f ON f.i = nums.n % 40
JOIN lasts  AS l ON l.i = (nums.n * 7) % 50;

-- Caseworkers numbered 1..8 within each office, for deterministic assignment.
SELECT CaseworkerId, OfficeId, ROW_NUMBER() OVER (PARTITION BY OfficeId ORDER BY CaseworkerId) AS rn
INTO #cw
FROM app.Caseworker;

WITH e1(n) AS (SELECT 1 FROM (VALUES (1),(1),(1),(1),(1),(1),(1),(1),(1),(1)) AS v(n)),
     e3(n) AS (SELECT 1 FROM e1 AS a CROSS JOIN e1 AS b CROSS JOIN e1 AS c),
     nums  AS (SELECT TOP (200000) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS n FROM e3 AS a CROSS JOIN e3 AS b),
     base AS
     (
        SELECT n,
               ((n - 1) % 150000) + 1                                    AS ApplicantId,
               CASE WHEN n % 10 < 5 THEN 'SNAP' WHEN n % 10 < 8 THEN 'MEDICAID'
                    WHEN n % 10 = 8 THEN 'TANF' ELSE 'LIHEAP' END         AS ProgramCode,
               CAST(((n * 7) % 6) + 1 AS smallint)                       AS OfficeId,
               (n * 7919) % 730                                          AS AgeDays,
               (n * 31) % 100                                            AS r
        FROM nums
     ),
     shaped AS
     (
        SELECT b.*,
               DATEADD(DAY, -b.AgeDays, @today) AS SubmittedOn,
               CASE
                   WHEN b.AgeDays <= 10 THEN CASE WHEN b.r < 60 THEN 'Submitted' ELSE 'InReview' END
                   WHEN b.AgeDays <= 60 THEN CASE WHEN b.r < 15 THEN 'Submitted' WHEN b.r < 55 THEN 'InReview'
                                                  WHEN b.r < 70 THEN 'PendingDocuments' WHEN b.r < 88 THEN 'Approved'
                                                  WHEN b.r < 97 THEN 'Denied' ELSE 'Withdrawn' END
                   ELSE CASE WHEN b.r < 2 THEN 'Submitted' WHEN b.r < 5 THEN 'InReview'
                             WHEN b.r < 8 THEN 'PendingDocuments' WHEN b.r < 75 THEN 'Approved'
                             WHEN b.r < 93 THEN 'Denied' ELSE 'Withdrawn' END
               END AS StatusCode
        FROM base AS b
     )
INSERT app.Application (CaseNumber, ApplicantId, ProgramCode, OfficeId, CaseworkerId, StatusCode,
                        SubmittedOn, DecidedOn, HouseholdSize, MonthlyIncome)
SELECT 'CT-' + CAST(YEAR(s.SubmittedOn) AS char(4)) + '-' + RIGHT('000000' + CAST(s.n AS varchar(10)), 6),
       s.ApplicantId,
       s.ProgramCode,
       s.OfficeId,
       CASE WHEN s.StatusCode = 'Submitted' THEN NULL ELSE cw.CaseworkerId END,
       s.StatusCode,
       s.SubmittedOn,
       CASE WHEN st.IsFinal = 1 THEN
                CASE WHEN DATEADD(DAY, 3 + (s.n * 13) % (p.ProcessingDays + 20), s.SubmittedOn) > @today
                     THEN @today
                     ELSE DATEADD(DAY, 3 + (s.n * 13) % (p.ProcessingDays + 20), s.SubmittedOn) END
       END,
       1 + (s.n * 17) % 6,
       500 + (s.n * 97) % 4500
FROM shaped AS s
JOIN app.Program AS p            ON p.ProgramCode = s.ProgramCode
JOIN app.ApplicationStatus AS st ON st.StatusCode = s.StatusCode
JOIN #cw AS cw                   ON cw.OfficeId = s.OfficeId AND cw.rn = ((s.n * 3) % 8) + 1;

-- History: every application was submitted; most moved to review; some asked for documents; some were decided.
INSERT app.StatusHistory (ApplicationId, FromStatus, ToStatus, ChangedAt, ChangedBy, Note)
SELECT a.ApplicationId, NULL, 'Submitted', CAST(a.SubmittedOn AS datetime2(0)), N'online-portal', NULL
FROM app.Application AS a;

INSERT app.StatusHistory (ApplicationId, FromStatus, ToStatus, ChangedAt, ChangedBy, Note)
SELECT a.ApplicationId, 'Submitted', 'InReview', DATEADD(HOUR, 30, CAST(a.SubmittedOn AS datetime2(0))), c.FullName, NULL
FROM app.Application AS a
JOIN app.Caseworker AS c ON c.CaseworkerId = a.CaseworkerId
WHERE a.StatusCode <> 'Submitted'
  AND NOT (a.StatusCode = 'Withdrawn' AND a.ApplicationId % 2 = 0);   -- half the withdrawals happen before review

INSERT app.StatusHistory (ApplicationId, FromStatus, ToStatus, ChangedAt, ChangedBy, Note)
SELECT a.ApplicationId, 'InReview', 'PendingDocuments', DATEADD(HOUR, 80, CAST(a.SubmittedOn AS datetime2(0))), c.FullName,
       N'Requested proof of income and residency.'
FROM app.Application AS a
JOIN app.Caseworker AS c ON c.CaseworkerId = a.CaseworkerId
WHERE a.StatusCode = 'PendingDocuments';

INSERT app.StatusHistory (ApplicationId, FromStatus, ToStatus, ChangedAt, ChangedBy, Note)
SELECT a.ApplicationId,
       CASE WHEN a.StatusCode = 'Withdrawn' AND a.ApplicationId % 2 = 0 THEN 'Submitted' ELSE 'InReview' END,
       a.StatusCode,
       DATEADD(HOUR, 15, CAST(a.DecidedOn AS datetime2(0))),
       c.FullName,
       CASE a.StatusCode WHEN 'Denied'    THEN N'Household income above the program limit.'
                         WHEN 'Withdrawn' THEN N'Applicant asked to withdraw the application.' END
FROM app.Application AS a
JOIN app.Caseworker AS c ON c.CaseworkerId = a.CaseworkerId
WHERE a.StatusCode IN ('Approved', 'Denied', 'Withdrawn');

DROP TABLE #cw;
