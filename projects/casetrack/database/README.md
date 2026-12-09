# CaseTrack database

The database is built entirely by the numbered scripts in [`migrations/`](migrations/). The API applies
them with [DbUp](https://dbup.readthedocs.io/) when it starts in Development (or with `--migrate-only`),
in name order, one transaction per script, and records each one in `dbo.SchemaVersions`. A change to the
schema is a **new** script; scripts that have run are never edited.

| Script | Contents |
|---|---|
| `0001_schemas_and_tables.sql` | Schemas `app`, `rpt`, `etl`; tables with foreign keys and CHECK constraints; Dynamic Data Masking on SSN, date of birth and email; `rowversion` for optimistic concurrency |
| `0002_security.sql` | `casetrack_app` (user without login) and the three roles below |
| `0003_reference_data.sql` | Offices (fictional), programs with processing standards, statuses and allowed transitions, caseworkers |
| `0004_seed_synthetic_data.sql` | 150,000 applicants and 200,000 applications with history, set-based (no loops). SSNs start with 9, which the SSA never issues, and dates are relative to the day it runs |
| `0005_indexes.sql` | Covering index for the office/status/date search, plus supporting indexes |
| `0006_app_procedures.sql` | Lookups, search, detail, status change |
| `0007_report_procedures.sql` | Case aging report and its office list (used by SSRS and the API) |
| `0008_etl_procedures.sql` | Validate and merge the staged import |

## Security model

No script creates a login or contains a password.

| Principal | Rights | Who uses it |
|---|---|---|
| `casetrack_app` (user **without login**) | SELECT/INSERT/UPDATE on schema `app`, DELETE denied, no `UNMASK` | Nobody signs in as it. The `app` procedures run `WITH EXECUTE AS 'casetrack_app'`, so dynamic SQL gets only these rights and masked columns stay masked, even for a sysadmin caller |
| `casetrack_api_role` | EXECUTE on schema `app` only (no table access) | The API's account |
| `casetrack_report_role` | EXECUTE on schema `rpt` | The SSRS data source account, or report readers when the data source uses Windows integrated security |
| `casetrack_etl_role` | EXECUTE on schema `etl`; load and clear the staging table | The SSIS account |

Map an account at deploy time, for example for an API running as an IIS app pool identity:

```sql
CREATE LOGIN [IIS APPPOOL\CaseTrack] FROM WINDOWS;
CREATE USER  [IIS APPPOOL\CaseTrack] FOR LOGIN [IIS APPPOOL\CaseTrack];
ALTER ROLE casetrack_api_role ADD MEMBER [IIS APPPOOL\CaseTrack];
```

## Remove it

```sql
ALTER DATABASE CaseTrack SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
DROP DATABASE CaseTrack;
```
