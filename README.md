# Ferdinand Espiritu: portfolio

Full-stack .NET developer: C# / ASP.NET Core, SQL Server, Angular and TypeScript, with a focus on
secure, accessible applications. Huntington Beach, CA · [freddie.espiritu@yahoo.com](mailto:freddie.espiritu@yahoo.com) · [LinkedIn](https://www.linkedin.com/in/ferdinandoespiritu/)

**Portfolio site and live demos: https://fespiritu.github.io/fespiritu-portfolio/**

## Choose your demo

| Demo for | Live demo (runs in your browser) | Start with |
|---|---|---|
| **SQL Server and accessibility** (SSRS, SSIS, WCAG) | [CaseTrack](https://fespiritu.github.io/fespiritu-portfolio/casetrack/) | [CaseTrack README](projects/casetrack/README.md) |
| **Application security triage** | [AppSec Triage Dashboard](https://fespiritu.github.io/fespiritu-portfolio/appsec/) | [Risk model](projects/appsec-dashboard/docs/RISK-MODEL.md) |

The portfolio home page has the same choice and keeps it in the link:
[`?track=sql`](https://fespiritu.github.io/fespiritu-portfolio/?track=sql) ·
[`?track=appsec`](https://fespiritu.github.io/fespiritu-portfolio/?track=appsec).

### Run it on your machine

Requirements: .NET 10 SDK, Node 20+, and a SQL Server you can reach with Windows authentication
(developed on SQL Server 2025 Developer Edition, local default instance `.`).

```powershell
git clone https://github.com/fespiritu/fespiritu-portfolio.git
cd fespiritu-portfolio
./start-demo.ps1                 # menu: 1) SQL Server and accessibility  2) Application security triage
./start-demo.ps1 -Track sql -SqlServer 'localhost\SQLEXPRESS'   # another instance
```

Each API creates its own database on first start (`CaseTrack`, `AppSecDashboard`) from the migrations in
the repository, with synthetic data. There are no secrets to configure: connections use Windows
authentication, and no script creates a login or a password.

## Projects

### [CaseTrack](projects/casetrack/): benefits case tracker

A public-sector case tracker on SQL Server. Stored procedures with Dynamic Data Masking and least-privilege
execution, a SQL Server Reporting Services case-aging report, an SSIS import that rejects bad rows with a reason,
versioned migrations that build the whole database (200,000 synthetic applications), and an Angular front end
tested against WCAG 2.1 AA.

SQL Server 2025 · T-SQL · SSRS · SSIS · ASP.NET Core 10 + Dapper · DbUp · Angular 21 · xUnit · Playwright + axe

- [Stored procedures](projects/casetrack/database/migrations/0006_app_procedures.sql) ·
  [Masking and roles](projects/casetrack/database/migrations/0002_security.sql) ·
  [SSRS report](projects/casetrack/reporting/ssrs/) ·
  [SSIS package](projects/casetrack/etl/ssis/) ·
  [API](projects/casetrack/src/CaseTrack.Api/Program.cs) ·
  [Integration tests](projects/casetrack/tests/CaseTrack.Api.Tests/ApiTests.cs)

### [AppSec Triage Dashboard](projects/appsec-dashboard/)

Vulnerability triage for application security teams. SARIF import from any scanner, de-duplication by fingerprint,
contextual risk scoring with a severity floor, an audited triage workflow, tickets, and fixes verified by rescan.
Includes real Semgrep, gitleaks, dotnet and npm audit scans of this repository, including what the scanners
[missed](projects/appsec-dashboard/README.md#real-scan-results-honestly-reported).

ASP.NET Core 10 · Clean Architecture · CQRS (MediatR) · EF Core + Dapper · SQL Server stored procedures · Angular 21 ·
xUnit · Playwright + axe (0 WCAG 2.1 AA violations)

- [Risk scoring engine](projects/appsec-dashboard/src/AppSec.Domain/Risk/RiskScoring.cs) ·
  [Triage state machine](projects/appsec-dashboard/src/AppSec.Domain/TriageWorkflow.cs) ·
  [SARIF import](projects/appsec-dashboard/src/AppSec.Application/Sarif/ImportSarif.cs) ·
  [Dashboard stored procedure](projects/appsec-dashboard/src/AppSec.Infrastructure/Persistence/Sql/usp_Dashboard_Metrics.sql) ·
  [Case study](projects/appsec-dashboard/docs/CASE-STUDY.md) ·
  [Architecture](projects/appsec-dashboard/docs/ARCHITECTURE.md)

### Coming next

- **Production excerpts**: cleaned excerpts from a .NET / Angular product I built and run.

## Skills

[skills-matrix.md](skills-matrix.md) maps each skill to the files that demonstrate it.

## About the code

All data in these projects is synthetic. Code under `samples/vulnerable/` is deliberately insecure training
material: it is never built or deployed, and its "secrets" are fake.

Licensed under the [MIT License](LICENSE).
