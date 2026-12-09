# AppSec Triage Dashboard

A vulnerability triage workbench for application security teams. It takes findings from any
scanner (as SARIF), removes duplicates, separates **severity** from **priority**, walks each finding
through an audited triage workflow, and verifies fixes by rescanning.

**[Live demo](https://GITHUB_USER.github.io/fespiritu-portfolio/appsec/)**: runs entirely in the browser on data exported from the real stack.
The full stack (API + SQL Server) runs locally; see [Run it](#run-it).

![Dashboard](docs/media/dashboard.png)

## What it does

| Analyst task | How the app handles it |
|---|---|
| Collect findings | Import SARIF 2.1.0 from any tool. The bundled **real scans of this repo** come from Semgrep, gitleaks, `dotnet list package --vulnerable` and `npm audit`. |
| De-duplicate | Each finding has a fingerprint (app + CWE + normalized path + normalized code, or package@version). The same issue from two scanners becomes **one** finding with two sources. |
| Prioritize | `Priority = 40% CVSS + 30 internet-facing + 20 sensitive data + 10 public exploit`, with a severity floor: CVSS ≥ 9.0 or CISA KEV is never below High. Every score shows its breakdown. See [RISK-MODEL.md](docs/RISK-MODEL.md). |
| Remove false positives | Requires a written justification (20+ characters) that another analyst can review. It can be reopened. |
| Hand off | Assign to the owning team and generate an Azure DevOps / Jira-style ticket (Markdown or JSON) with the SLA date, CWE/OWASP and how the fix will be verified. |
| Verify the fix | A finding in *Remediation in progress* that the same tool no longer reports on rescan is **closed as verified by rescan**. If it shows up again later, it is **reopened**. |
| Report | Totals, open critical, SLA breaches, MTTR by severity, aging, OWASP Top 10 2021 **and** 2025, all from one stored procedure. |

![A finding: CVSS 9.8 in an internal tool scores 39.2, and the severity floor keeps it at High](docs/media/finding-floor.png)

## Real scan results, honestly reported

[`samples/vulnerable/`](samples/vulnerable/) holds deliberately vulnerable training code (never built or deployed).
[`scans/scan.ps1`](scans/scan.ps1) scans the repository with free tools. The SARIF output is committed in [`scans/results/`](scans/results/).

| Planted issue | Found by | Notes |
|---|---|---|
| SQL injection, `CaseSearch.cs:15` | Semgrep ✔ | True positive: search text concatenated into the SQL string. |
| Allow-listed `ORDER BY` column, `CaseSearch.cs:42` | Semgrep ✔ (flagged) | **False positive**: the column name comes from a fixed allow-list. Both matches have the identical statement, so fingerprints carry an occurrence number to keep them as two findings. |
| Hard-coded API key, `PaymentClient.cs` | gitleaks ✔ | Fake key, redacted in the SARIF (`--redact`). |
| Anonymous controller, `NoticeController.cs` | Semgrep ✔ | No `[Authorize]`: rated Low by CVSS, raised to Medium priority because the app is internet-facing. |
| Reflected XSS, `NoticeController.cs` | **missed** | False negative: HTML built by string concatenation in a `ContentResult`. |
| IDOR, `DocumentsController.cs` | **missed** | Semgrep logged a **parse error** on the C# 12 primary constructor and skipped the file. Check the scanner's own warnings, not just its results. |
| JWT without signature/lifetime validation, `TokenSetup.cs` | **missed** | Semgrep has rules for this (CWE-347, CWE-613), but they did not match this code shape. |
| Newtonsoft.Json 12.0.1 | `dotnet list package` ✔ | GHSA-5crp-9r3c-p9vr |
| lodash 4.17.15, minimist 1.2.5 | `npm audit` ✔ | minimist (CVSS 9.8) shows the severity floor at work. |

## Architecture

Clean Architecture with CQRS via MediatR. See [ARCHITECTURE.md](docs/ARCHITECTURE.md).

```
AppSec.Domain          entities, risk engine, triage state machine, fingerprints   (no dependencies)
AppSec.Application     commands/queries + handlers, validation, SARIF reader/importer
AppSec.Infrastructure  EF Core (writes), Dapper + stored procedure (dashboard reads), migrations, seed
AppSec.Api             minimal API endpoints → IMediator only, ProblemDetails, rate limiting, headers
client/                Angular 21 (standalone, signals, zoneless), WCAG 2.1 AA
```

- **MediatR is pinned to 12.x** (`[12.5.0,13.0.0)`), the last Apache-2.0 release. Version 13 and later use a commercial license.
- **Writes:** go through domain methods, so an invalid status move is a `409` that lists the allowed next steps.
- **Reads:** the dashboard comes from one stored procedure returning 8 result sets.

## Quality

| Check | Result |
|---|---|
| Domain unit tests (risk engine edges, every allowed and forbidden status move) | 77 passing |
| SARIF reader tests against the committed real scanner output | 7 passing |
| API integration tests (real API + throwaway SQL Server DB: import → merge → verified closure → reopen, 400/404/409 contracts, dashboard proc vs hand-written SQL) | 7 passing |
| Playwright end-to-end: keyboard, focus management, sorting, triage | 6 passing |
| **axe-core, WCAG 2.1 A/AA**, on all 5 pages and an open dialog | **0 violations** |
| Production npm dependencies (`npm audit --omit=dev`) | 0 vulnerabilities |

## Run it

Requirements: .NET 10 SDK, SQL Server (developed and tested on SQL Server 2025 Developer Edition, local default instance), Node 20+.

```powershell
# API (creates the AppSecDashboard database, applies migrations and seeds it)
$env:ConnectionStrings__AppSec = 'Server=.;Database=AppSecDashboard;Trusted_Connection=True;TrustServerCertificate=True'
dotnet run --project src/AppSec.Api            # http://localhost:5112, OpenAPI at /openapi/v1.json

# Web app
cd client; npm ci; npm start                   # http://localhost:4200

# Tests
dotnet test                                    # uses the local default instance; set APPSEC_TEST_SQL for another server
cd client; npm run build:demo; npm run e2e     # Playwright + axe against the static demo build

# Rescan the repository (Semgrep, gitleaks, dotnet, npm) and refresh the demo data
./scans/scan.ps1
node scripts/export-demo-data.mjs
```

## Docs

- [ARCHITECTURE.md](docs/ARCHITECTURE.md): layers, request flow, data model, security controls
- [RISK-MODEL.md](docs/RISK-MODEL.md): the formula, the severity floor and why it exists
- [TRIAGE-PLAYBOOK.md](docs/TRIAGE-PLAYBOOK.md): how an analyst works a finding from New to Closed
- [CASE-STUDY.md](docs/CASE-STUDY.md): problem, decisions, results, next steps

Scanner names in the seed data (Checkmarx, SonarQube, Fortify, Veracode, Snyk) are labels on synthetic findings.
This project has no affiliation with, and no integration to, those products. All seed data is synthetic.
