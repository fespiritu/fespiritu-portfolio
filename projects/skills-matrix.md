# Skills matrix

Each row points to the files that demonstrate the skill. New projects add links to the same rows.

## Application security

| Skill | Evidence |
|---|---|
| SAST / SCA / secrets scanning (Semgrep, gitleaks, dotnet, npm audit) | [scans/scan.ps1](appsec-dashboard/scans/scan.ps1), [scans/results/](appsec-dashboard/scans/results/) |
| SARIF 2.1.0 parsing and import | [SarifReader.cs](appsec-dashboard/src/AppSec.Application/Sarif/SarifReader.cs), [ImportSarif.cs](appsec-dashboard/src/AppSec.Application/Sarif/ImportSarif.cs) |
| Triage: true/false positives, false negatives | [TRIAGE-PLAYBOOK.md](appsec-dashboard/docs/TRIAGE-PLAYBOOK.md), [samples/vulnerable/](appsec-dashboard/samples/vulnerable/) |
| Risk-based prioritization (CVSS, exposure, data, exploit, CISA KEV floor) | [RiskScoring.cs](appsec-dashboard/src/AppSec.Domain/Risk/RiskScoring.cs), [RISK-MODEL.md](appsec-dashboard/docs/RISK-MODEL.md) |
| CWE and OWASP Top 10 (2021 and 2025) mapping | [OwaspMap.cs](appsec-dashboard/src/AppSec.Application/Common/OwaspMap.cs) |
| De-duplication across scanners | [Fingerprint.cs](appsec-dashboard/src/AppSec.Domain/Fingerprint.cs) |
| Remediation tickets and verification by rescan | [CreateTicket.cs](appsec-dashboard/src/AppSec.Application/Tickets/CreateTicket.cs), [ImportSarif.cs](appsec-dashboard/src/AppSec.Application/Sarif/ImportSarif.cs) |
| Secure API defaults (validation, problem details, rate limiting, security headers, CORS) | [Program.cs](appsec-dashboard/src/AppSec.Api/Program.cs), [Infrastructure.cs](appsec-dashboard/src/AppSec.Api/Infrastructure.cs) |

## .NET and architecture

| Skill | Evidence |
|---|---|
| ASP.NET Core minimal APIs, OpenAPI, health checks | [Endpoints.cs](appsec-dashboard/src/AppSec.Api/Endpoints/Endpoints.cs), [Program.cs](appsec-dashboard/src/AppSec.Api/Program.cs) |
| Clean Architecture, CQRS with MediatR, pipeline behaviors | [ARCHITECTURE.md](appsec-dashboard/docs/ARCHITECTURE.md), [Behaviors.cs](appsec-dashboard/src/AppSec.Application/Common/Behaviors.cs) |
| Domain model with a state machine and audit trail | [Finding.cs](appsec-dashboard/src/AppSec.Domain/Entities/Finding.cs), [TriageWorkflow.cs](appsec-dashboard/src/AppSec.Domain/TriageWorkflow.cs) |
| Unit and integration testing (xUnit, WebApplicationFactory, real SQL Server) | [Domain tests](appsec-dashboard/tests/AppSec.Domain.Tests/), [API tests](appsec-dashboard/tests/AppSec.Api.Tests/ApiTests.cs), [CaseTrack API tests](casetrack/tests/CaseTrack.Api.Tests/ApiTests.cs) |

## SQL Server

| Skill | Evidence |
|---|---|
| Stored procedures, multiple result sets, set-based metrics | [usp_Dashboard_Metrics.sql](appsec-dashboard/src/AppSec.Infrastructure/Persistence/Sql/usp_Dashboard_Metrics.sql), [DashboardMetricsReader.cs](appsec-dashboard/src/AppSec.Infrastructure/Persistence/DashboardMetricsReader.cs) |
| Schema design: constraints, unique and covering indexes, migrations | [AppSecDbContext.cs](appsec-dashboard/src/AppSec.Infrastructure/Persistence/AppSecDbContext.cs), [Migrations/](appsec-dashboard/src/AppSec.Infrastructure/Persistence/Migrations/) |
| Stored procedures: parameterized dynamic SQL with an allow-listed sort, transactions, `THROW` codes mapped to HTTP, row-version concurrency | [0006_app_procedures.sql](casetrack/database/migrations/0006_app_procedures.sql), [CaseRepository.cs](casetrack/src/CaseTrack.Api/Data/CaseRepository.cs) |
| PII protection: Dynamic Data Masking, `EXECUTE AS` a user without login, role-based least privilege, no stored passwords | [0002_security.sql](casetrack/database/migrations/0002_security.sql), [database/README.md](casetrack/database/README.md) |
| Versioned migrations (DbUp) that build the database from a clone, set-based synthetic data (200,000 rows) | [migrations/](casetrack/database/migrations/), [DatabaseMigrator.cs](casetrack/src/CaseTrack.Api/Data/DatabaseMigrator.cs), [0004_seed_synthetic_data.sql](casetrack/database/migrations/0004_seed_synthetic_data.sql) |
| Reporting procedures shared by SSRS and the API | [0007_report_procedures.sql](casetrack/database/migrations/0007_report_procedures.sql) |
| SSRS: parameterized RDL report, REST API deployment, server-side PDF rendering through the API | [CaseAgingReport.rdl](casetrack/reporting/ssrs/CaseAgingReport.rdl), [deploy-report.ps1](casetrack/reporting/ssrs/deploy-report.ps1), [ReportServerClient.cs](casetrack/src/CaseTrack.Api/Reporting/ReportServerClient.cs) |
| SSIS: flat file to staging, validate and merge with row-level rejects, idempotent re-runs, DTExec | [etl/ssis/](casetrack/etl/ssis/), [build-package.ps1](casetrack/etl/ssis/build-package.ps1), [0008_etl_procedures.sql](casetrack/database/migrations/0008_etl_procedures.sql) |
| EF Core and Dapper side by side | [Queries.cs](appsec-dashboard/src/AppSec.Application/Findings/Queries.cs), [DashboardMetricsReader.cs](appsec-dashboard/src/AppSec.Infrastructure/Persistence/DashboardMetricsReader.cs) |

## Front end and accessibility (WCAG 2.1 AA / Section 508)

| Skill | Evidence |
|---|---|
| Angular 21: standalone components, signals, zoneless, interceptors | [client/src/app/](appsec-dashboard/client/src/app/) |
| Accessible data tables: `aria-sort`, captions, live result counts | [findings.html](appsec-dashboard/client/src/app/pages/findings/findings.html), [applications/](casetrack/client/src/app/pages/applications/) |
| Accessible charts: values as text and a real table, never color alone | [bar-table.ts](appsec-dashboard/client/src/app/shared/bar-table.ts) |
| Focus management, skip link, native `<dialog>` forms with error messages | [app.ts](appsec-dashboard/client/src/app/app.ts), [finding-detail.html](appsec-dashboard/client/src/app/pages/finding-detail/finding-detail.html) |
| Automated accessibility testing (axe-core + Playwright) | [e2e/a11y.spec.ts](appsec-dashboard/client/e2e/a11y.spec.ts), [e2e/triage.spec.ts](appsec-dashboard/client/e2e/triage.spec.ts), [CaseTrack a11y.spec.ts](casetrack/client/e2e/a11y.spec.ts) |
| Accessible forms: error summary with focus and field links, `aria-describedby`, live success messages, concurrency conflict recovery | [application-detail/](casetrack/client/src/app/pages/application-detail/), [casework.spec.ts](casetrack/client/e2e/casework.spec.ts) |
| Accessible report table: caption, row and column headers, totals in `<tfoot>`, overdue shown as text | [case-aging/](casetrack/client/src/app/pages/case-aging/) |
| Contrast-checked design tokens | [styles.scss](appsec-dashboard/client/src/styles.scss) |

## Delivery

| Skill | Evidence |
|---|---|
| CI/CD with GitHub Actions: every change runs the .NET tests, both demo builds and Playwright + axe before it deploys to Pages | [e2e/](appsec-dashboard/client/e2e/), [CaseTrack e2e/](casetrack/client/e2e/) |
| One-command local run with a choice of demo | [start-demo.ps1](start-demo.ps1) |
| Runtime configuration, one build for every environment | [runtime-config.ts](appsec-dashboard/client/src/app/core/runtime-config.ts) |
