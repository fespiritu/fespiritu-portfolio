# Ferdinand Espiritu: portfolio

Full-stack .NET developer: C# / ASP.NET Core, SQL Server, Angular and TypeScript, with a focus on
secure, accessible applications. Huntington Beach, CA · [LinkedIn](LINKEDIN_URL)

**Portfolio site and live demos: https://GITHUB_USER.github.io/fespiritu-portfolio/**

## Start here (5 minutes)

1. **[Open the AppSec Triage Dashboard demo](https://GITHUB_USER.github.io/fespiritu-portfolio/appsec/)**. It runs in your browser, no sign-in.
2. Read how priority is calculated: [RISK-MODEL.md](projects/appsec-dashboard/docs/RISK-MODEL.md).
3. See the real scan of this repository, including what the scanners **missed**: [AppSec README](projects/appsec-dashboard/README.md#real-scan-results-honestly-reported).
4. Skim the code that carries the logic:
   - [Risk scoring engine](projects/appsec-dashboard/src/AppSec.Domain/Risk/RiskScoring.cs)
   - [Triage state machine](projects/appsec-dashboard/src/AppSec.Domain/TriageWorkflow.cs)
   - [SARIF import: merge, reopen, verified closure](projects/appsec-dashboard/src/AppSec.Application/Sarif/ImportSarif.cs)
   - [Dashboard stored procedure](projects/appsec-dashboard/src/AppSec.Infrastructure/Persistence/Sql/usp_Dashboard_Metrics.sql)
   - [API integration tests](projects/appsec-dashboard/tests/AppSec.Api.Tests/ApiTests.cs)

## Projects

### [AppSec Triage Dashboard](projects/appsec-dashboard/)

Vulnerability triage for application security teams. SARIF import from any scanner, de-duplication by fingerprint,
contextual risk scoring with a severity floor, an audited triage workflow, tickets, and fixes verified by rescan.
Includes real Semgrep, gitleaks, dotnet and npm audit scans of this repository.

ASP.NET Core 10 · Clean Architecture · CQRS (MediatR) · EF Core + Dapper · SQL Server stored procedures · Angular 21 ·
xUnit · Playwright + axe (0 WCAG 2.1 AA violations)

[Demo](https://GITHUB_USER.github.io/fespiritu-portfolio/appsec/) · [Case study](projects/appsec-dashboard/docs/CASE-STUDY.md) · [Architecture](projects/appsec-dashboard/docs/ARCHITECTURE.md) · [Code](projects/appsec-dashboard/)

### Coming next

- **CaseTrack**: a public-sector case tracker. SQL Server tuning, stored procedures, SSRS and SSIS,
  Angular and React clients on a shared TypeScript core, Section 508 / WCAG 2.1 AA documentation, Azure DevOps.
- **Production excerpts**: cleaned excerpts from a .NET / Angular product I built and run.

## Skills

[skills-matrix.md](skills-matrix.md) maps each skill to the files that demonstrate it.

## About the code

All data in these projects is synthetic. Code under `samples/vulnerable/` is deliberately insecure training
material: it is never built or deployed, and its "secrets" are fake.

Licensed under the [MIT License](LICENSE).
