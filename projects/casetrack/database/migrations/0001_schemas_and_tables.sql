-- 0001: schemas and tables.
-- app = the case-management system, rpt = reporting (SSRS), etl = loads (SSIS).
-- All data is synthetic. Personal data columns use Dynamic Data Masking (see 0003 for who can unmask).

CREATE SCHEMA app AUTHORIZATION dbo;
GO
CREATE SCHEMA rpt AUTHORIZATION dbo;
GO
CREATE SCHEMA etl AUTHORIZATION dbo;
GO

CREATE TABLE app.Office
(
    OfficeId    smallint      IDENTITY(1,1) NOT NULL CONSTRAINT PK_Office PRIMARY KEY,
    OfficeCode  char(3)       NOT NULL CONSTRAINT UQ_Office_Code UNIQUE,
    Name        nvarchar(80)  NOT NULL,
    County      nvarchar(40)  NOT NULL
);

CREATE TABLE app.Caseworker
(
    CaseworkerId int           IDENTITY(1,1) NOT NULL CONSTRAINT PK_Caseworker PRIMARY KEY,
    OfficeId     smallint      NOT NULL CONSTRAINT FK_Caseworker_Office REFERENCES app.Office (OfficeId),
    FullName     nvarchar(80)  NOT NULL,
    IsActive     bit           NOT NULL CONSTRAINT DF_Caseworker_IsActive DEFAULT (1)
);

-- ProcessingDays: the standard of promptness used for "overdue" (e.g. SNAP 30 days, Medicaid 45 days).
CREATE TABLE app.Program
(
    ProgramCode    varchar(10)   NOT NULL CONSTRAINT PK_Program PRIMARY KEY,
    Name           nvarchar(80)  NOT NULL,
    ProcessingDays smallint      NOT NULL CONSTRAINT CK_Program_Days CHECK (ProcessingDays BETWEEN 1 AND 365)
);

CREATE TABLE app.ApplicationStatus
(
    StatusCode varchar(20)  NOT NULL CONSTRAINT PK_ApplicationStatus PRIMARY KEY,
    Name       nvarchar(40) NOT NULL,
    IsFinal    bit          NOT NULL,
    SortOrder  tinyint      NOT NULL
);

-- The allowed status moves. The update procedure checks this table; the API never decides alone.
CREATE TABLE app.StatusTransition
(
    FromStatus   varchar(20) NOT NULL CONSTRAINT FK_Transition_From REFERENCES app.ApplicationStatus (StatusCode),
    ToStatus     varchar(20) NOT NULL CONSTRAINT FK_Transition_To   REFERENCES app.ApplicationStatus (StatusCode),
    RequiresNote bit         NOT NULL CONSTRAINT DF_Transition_RequiresNote DEFAULT (0),
    CONSTRAINT PK_StatusTransition PRIMARY KEY (FromStatus, ToStatus),
    CONSTRAINT CK_StatusTransition_NotSame CHECK (FromStatus <> ToStatus)
);

CREATE TABLE app.Applicant
(
    ApplicantId int           IDENTITY(1,1) NOT NULL CONSTRAINT PK_Applicant PRIMARY KEY,
    FirstName   nvarchar(50)  NOT NULL,
    LastName    nvarchar(50)  NOT NULL,
    Ssn         char(11)      MASKED WITH (FUNCTION = 'partial(0,"XXX-XX-",4)') NOT NULL,
    DateOfBirth date          MASKED WITH (FUNCTION = 'default()') NOT NULL,
    Email       varchar(120)  MASKED WITH (FUNCTION = 'email()') NULL,
    ZipCode     char(5)       NOT NULL,
    CONSTRAINT UQ_Applicant_Ssn UNIQUE (Ssn),
    CONSTRAINT CK_Applicant_Ssn CHECK (Ssn LIKE '[0-9][0-9][0-9]-[0-9][0-9]-[0-9][0-9][0-9][0-9]'),
    CONSTRAINT CK_Applicant_Zip CHECK (ZipCode LIKE '[0-9][0-9][0-9][0-9][0-9]')
);

CREATE TABLE app.Application
(
    ApplicationId int            IDENTITY(1,1) NOT NULL CONSTRAINT PK_Application PRIMARY KEY,
    CaseNumber    varchar(14)    NOT NULL CONSTRAINT UQ_Application_CaseNumber UNIQUE,
    ApplicantId   int            NOT NULL CONSTRAINT FK_Application_Applicant  REFERENCES app.Applicant (ApplicantId),
    ProgramCode   varchar(10)    NOT NULL CONSTRAINT FK_Application_Program    REFERENCES app.Program (ProgramCode),
    OfficeId      smallint       NOT NULL CONSTRAINT FK_Application_Office     REFERENCES app.Office (OfficeId),
    CaseworkerId  int            NULL     CONSTRAINT FK_Application_Caseworker REFERENCES app.Caseworker (CaseworkerId),
    StatusCode    varchar(20)    NOT NULL CONSTRAINT FK_Application_Status     REFERENCES app.ApplicationStatus (StatusCode)
                                          CONSTRAINT DF_Application_Status DEFAULT ('Submitted'),
    SubmittedOn   date           NOT NULL,
    DecidedOn     date           NULL,
    HouseholdSize tinyint        NOT NULL CONSTRAINT CK_Application_Household CHECK (HouseholdSize BETWEEN 1 AND 20),
    MonthlyIncome decimal(9,2)   NOT NULL CONSTRAINT CK_Application_Income CHECK (MonthlyIncome >= 0),
    UpdatedAt     datetime2(0)   NOT NULL CONSTRAINT DF_Application_UpdatedAt DEFAULT (SYSUTCDATETIME()),
    RowVer        rowversion     NOT NULL,
    CONSTRAINT CK_Application_CaseNumber CHECK (CaseNumber LIKE 'CT-[0-9][0-9][0-9][0-9]-[0-9][0-9][0-9][0-9][0-9][0-9]'),
    CONSTRAINT CK_Application_Decided CHECK (DecidedOn IS NULL OR DecidedOn >= SubmittedOn)
);

-- Append-only audit trail of every status change.
CREATE TABLE app.StatusHistory
(
    StatusHistoryId bigint        IDENTITY(1,1) NOT NULL CONSTRAINT PK_StatusHistory PRIMARY KEY,
    ApplicationId   int           NOT NULL CONSTRAINT FK_StatusHistory_Application REFERENCES app.Application (ApplicationId),
    FromStatus      varchar(20)   NULL,
    ToStatus        varchar(20)   NOT NULL,
    ChangedAt       datetime2(0)  NOT NULL CONSTRAINT DF_StatusHistory_ChangedAt DEFAULT (SYSUTCDATETIME()),
    ChangedBy       nvarchar(120) NOT NULL,
    Note            nvarchar(500) NULL
);

-- SSIS lands the CSV here as text, exactly as received; etl.usp_Applications_Merge validates it.
CREATE TABLE etl.ApplicationStaging
(
    StagingId     int IDENTITY(1,1) NOT NULL CONSTRAINT PK_ApplicationStaging PRIMARY KEY,
    BatchId       uniqueidentifier NULL,
    CaseNumber    nvarchar(50)  NULL,
    FirstName     nvarchar(100) NULL,
    LastName      nvarchar(100) NULL,
    Ssn           nvarchar(50)  NULL,
    DateOfBirth   nvarchar(50)  NULL,
    ZipCode       nvarchar(50)  NULL,
    ProgramCode   nvarchar(50)  NULL,
    OfficeCode    nvarchar(50)  NULL,
    SubmittedOn   nvarchar(50)  NULL,
    HouseholdSize nvarchar(50)  NULL,
    MonthlyIncome nvarchar(50)  NULL,
    LoadedAt      datetime2(0)  NOT NULL CONSTRAINT DF_ApplicationStaging_LoadedAt DEFAULT (SYSUTCDATETIME())
);

CREATE TABLE etl.ImportLog
(
    ImportLogId  int IDENTITY(1,1) NOT NULL CONSTRAINT PK_ImportLog PRIMARY KEY,
    BatchId      uniqueidentifier NOT NULL,
    SourceName   nvarchar(260) NULL,
    StartedAt    datetime2(0)  NOT NULL,
    FinishedAt   datetime2(0)  NULL,
    RowsRead     int NOT NULL CONSTRAINT DF_ImportLog_RowsRead DEFAULT (0),
    RowsInserted int NOT NULL CONSTRAINT DF_ImportLog_RowsInserted DEFAULT (0),
    RowsSkipped  int NOT NULL CONSTRAINT DF_ImportLog_RowsSkipped DEFAULT (0),
    RowsRejected int NOT NULL CONSTRAINT DF_ImportLog_RowsRejected DEFAULT (0)
);

CREATE TABLE etl.ImportError
(
    ImportErrorId int IDENTITY(1,1) NOT NULL CONSTRAINT PK_ImportError PRIMARY KEY,
    BatchId       uniqueidentifier NOT NULL,
    CaseNumber    nvarchar(50)  NULL,
    Reason        nvarchar(200) NOT NULL,
    LoggedAt      datetime2(0)  NOT NULL CONSTRAINT DF_ImportError_LoggedAt DEFAULT (SYSUTCDATETIME())
);
