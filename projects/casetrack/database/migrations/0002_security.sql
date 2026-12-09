-- 0002: least-privilege security. No logins and no passwords are created here.
--
-- casetrack_app is a database user WITHOUT LOGIN. The app's procedures run AS this user
-- (WITH EXECUTE AS 'casetrack_app'), so:
--   * dynamic SQL in the search procedure runs with only the rights below, not the caller's;
--   * Dynamic Data Masking applies: casetrack_app has no UNMASK, so SSN, date of birth and email
--     leave the database masked, even when the caller is a sysadmin.
--
-- Roles for real accounts (map a Windows or SQL login at deploy time; see database/README.md):
--   casetrack_api_role     EXECUTE on app procedures only: no direct table access
--   casetrack_report_role  EXECUTE on rpt procedures (SSRS data source account)
--   casetrack_etl_role     load staging + run the merge (SSIS account)

CREATE USER casetrack_app WITHOUT LOGIN;
GRANT SELECT, INSERT, UPDATE ON SCHEMA::app TO casetrack_app;
DENY  DELETE ON SCHEMA::app TO casetrack_app;          -- history is append-only; nothing is deleted
GO

CREATE ROLE casetrack_api_role;
GRANT EXECUTE ON SCHEMA::app TO casetrack_api_role;

CREATE ROLE casetrack_report_role;
GRANT EXECUTE ON SCHEMA::rpt TO casetrack_report_role;

CREATE ROLE casetrack_etl_role;
GRANT EXECUTE ON SCHEMA::etl TO casetrack_etl_role;
GRANT SELECT, INSERT, DELETE ON etl.ApplicationStaging TO casetrack_etl_role;
GO
