# CaseTrack: benefits case tracker

A public-sector case tracker built on SQL Server: caseworkers search and update benefit applications
(SNAP, Medicaid, TANF, LIHEAP), supervisors read a case-aging report, and a nightly-style import loads
new applications from a file. All 200,000 applications and 150,000 applicants are **synthetic**.

| Area | What to look at |
|---|---|
| **T-SQL** | [Stored procedures](database/migrations/0006_app_procedures.sql): parameterized dynamic search with an allow-listed sort, a status change with a transaction, row-version concurrency and `THROW` codes the API maps to HTTP |
| **Security in the database** | [Dynamic Data Masking + least privilege](database/migrations/0002_security.sql): procedures run as a user without a login and without `UNMASK`, so SSN, date of birth and email leave the database masked even for a sysadmin |
| **Migrations** | [`database/migrations/`](database/migrations/): numbered scripts applied by DbUp on startup and journaled in `dbo.SchemaVersions`. A clone builds the whole database, including the synthetic data |
| **SSRS** | [`reporting/ssrs/`](reporting/ssrs/): case aging and timeliness report (RDL 2016 schema) and a REST deploy script |
| **SSIS** | [`etl/ssis/`](etl/ssis/): CSV → staging → validate and merge; bad rows are rejected with a reason, and re-running a file is safe |
| **API** | [`src/CaseTrack.Api/`](src/CaseTrack.Api/): ASP.NET Core 10 minimal API, Dapper on stored procedures only, ProblemDetails errors, rate limiting and output caching on the report endpoint, health probes |
| **Accessibility** | [`client/`](client/): Angular 21 front end tested with Playwright + axe against WCAG 2.1 AA |
| **Tests** | [`tests/CaseTrack.Api.Tests/`](tests/CaseTrack.Api.Tests/): integration tests against a freshly migrated throwaway database |

## Run it

Requirements: .NET 10 SDK, Node 20+, and a SQL Server you can reach with Windows authentication.
Developed and tested on SQL Server 2025 Developer Edition (local default instance `.`).

```powershell
# From the repository root: menu, starts the API and the web app, opens the browser
./start-demo.ps1 -Track sql

# Or by hand
dotnet run --project src/CaseTrack.Api          # http://localhost:5212; creates and migrates the CaseTrack database
cd client; npm ci; npm start                    # http://localhost:4201
```

The first start creates the `CaseTrack` database and applies every migration, including the synthetic data
(about a minute). To use another server, set the connection string in an environment variable (never in a file):

```powershell
$env:ConnectionStrings__CaseTrack = 'Server=MYHOST\SQL2022;Database=CaseTrack;Trusted_Connection=True;TrustServerCertificate=True'
```

To apply migrations without starting the API (for a deployment pipeline): `dotnet run --project src/CaseTrack.Api -- --migrate-only`.

### Tests

```powershell
dotnet test                                     # 16 integration tests; creates and drops CaseTrack_Test_<id>
$env:CASETRACK_TEST_SQL = 'MYHOST\SQL2022'      # optional: another server
cd client; npm run build:demo; npm run e2e      # Playwright + axe against the demo build
```

## How the pieces fit

```
CSV file ──SSIS──▶ etl.ApplicationStaging ──etl.usp_Applications_Merge──▶ app.* tables
                                                                              │
Angular client ──▶ ASP.NET Core API ──Dapper──▶ app.usp_* procedures ─────────┤  (run AS casetrack_app: masked, least privilege)
                        │                                                     │
                        └──▶ /api/reports/case-aging      ──▶ rpt.usp_Report_CaseAging ◀── SSRS CaseAgingReport.rdl
                        └──▶ /api/reports/case-aging.pdf  ──▶ SSRS URL access (server-side), PDF streamed back
```

The web page and the SSRS report call the **same** stored procedure, so their numbers always agree.

### API

| Method | Path | Notes |
|---|---|---|
| GET | `/api/lookups` | Offices, programs, statuses |
| GET | `/api/applications` | Search: `search`, `office`, `program`, `status`, `submittedFrom`, `submittedTo`, `overdueOnly`, `sort`, `descending`, `page`, `pageSize` (≤ 100) |
| GET | `/api/applications/{id}` | Detail with masked PII, history, allowed next statuses, `rowVersion` |
| PUT | `/api/applications/{id}/status` | `{ toStatus, note, rowVersion }`, header `X-Caseworker`. 409 for a move the workflow forbids or a stale `rowVersion`, 422 when a note is required |
| GET | `/api/reports/case-aging` | `office`, `from`, `to` (≤ 366 days) |
| GET | `/api/reports/case-aging.pdf` | Rendered by SSRS. 10 requests per minute per client, cached 5 minutes; 503 when no report server is configured |
| GET | `/health/live`, `/health/ready` | Liveness, and readiness including a database check |

OpenAPI document (Development): `/openapi/v1.json`.

## Secrets

There are none to find. Every connection uses Windows authentication: the committed connection string is
`Server=.;Database=CaseTrack;Trusted_Connection=True`. The migrations create **no logins and no passwords**:
they create roles, and you map your own login at deploy time ([database/README.md](database/README.md)).
The SSRS data source and the SSIS package also use Windows authentication, and the package is saved with
`DontSaveSensitive`.

## Status

| Piece | State |
|---|---|
| Database, migrations, procedures, masking | Done; applied on SQL Server 2025 |
| API + 16 integration tests | Done, passing |
| SSIS package | Done; run with DTExec 2025: 14 rows read, 8 inserted, 6 rejected with reasons; second run inserts 0 |
| SSRS report | RDL and deploy script written and XML-checked. **Not yet rendered on a report server** (one is being installed); the API's PDF endpoint returns 503 until then |
| Angular client | Done: search, detail with status change, case aging report; 19 Playwright tests including axe (0 WCAG 2.1 A/AA violations on every page) and a keyboard-only flow; demo build answers from 552 exported synthetic applications in the browser |
