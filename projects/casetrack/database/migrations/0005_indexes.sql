-- 0005: indexes, created after the bulk seed (faster than maintaining them row by row).
-- Each one serves a named query; see database/tuning/README.md for the measured effect.

-- Caseworker queue and search: office + status, newest first. Covers the search procedure's columns.
CREATE INDEX IX_Application_Office_Status_Submitted
    ON app.Application (OfficeId, StatusCode, SubmittedOn DESC)
    INCLUDE (ProgramCode, ApplicantId, CaseworkerId, DecidedOn, CaseNumber);

-- Case aging report (SSRS): filtered by submission date range, grouped by office and program.
CREATE INDEX IX_Application_Submitted
    ON app.Application (SubmittedOn)
    INCLUDE (OfficeId, ProgramCode, StatusCode, DecidedOn);

CREATE INDEX IX_Application_Applicant ON app.Application (ApplicantId);

-- Name search is a prefix search (LIKE 'Gar%'), which can seek on this index.
CREATE INDEX IX_Applicant_Name ON app.Applicant (LastName, FirstName);

CREATE INDEX IX_StatusHistory_Application ON app.StatusHistory (ApplicationId, ChangedAt);
