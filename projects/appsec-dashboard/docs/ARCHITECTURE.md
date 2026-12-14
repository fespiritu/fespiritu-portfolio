# Architecture

## Layers

```mermaid
flowchart LR
    subgraph Client["Angular 21 client"]
        UI[Pages: dashboard, findings, detail, import, risk model]
        Demo[Demo interceptor<br/>answers /api from demo-data.json]
    end
    subgraph Api["AppSec.Api (minimal APIs)"]
        EP[Endpoints → IMediator]
        MW[ProblemDetails · rate limiting · security headers · CORS · health]
    end
    subgraph App["AppSec.Application"]
        PIPE[Pipeline: logging → validation]
        CMD[Commands: triage moves, ImportSarif, CreateTicket]
        QRY[Queries: findings, finding, lookups, dashboard]
        SARIF[SARIF reader]
    end
    subgraph Dom["AppSec.Domain (no dependencies)"]
        RISK[Risk scoring engine]
        WF[Triage state machine]
        FP[Fingerprints]
        ENT[Finding aggregate + history]
    end
    subgraph Infra["AppSec.Infrastructure"]
        EF[EF Core: writes + list queries]
        DAP[Dapper: usp_Dashboard_Metrics]
    end
    DB[(SQL Server<br/>AppSecDashboard)]

    UI -->|HTTP JSON| EP
    UI -.->|demo build only| Demo
    EP --> PIPE --> CMD & QRY
    CMD --> ENT & SARIF
    ENT --> RISK & WF & FP
    CMD & QRY --> EF --> DB
    QRY --> DAP --> DB
```

Dependencies point inward. The domain knows nothing about EF Core, HTTP or MediatR, so the risk
engine and the state machine are tested as plain functions (72 tests, no database).

## Request flow: a triage action

`POST /api/findings/42/false-positive { "justification": "…" }`

1. The **endpoint** builds `MarkFalsePositiveCommand` and sends it. Endpoints contain no rules.
2. The **validation behavior** runs FluentValidation. A justification under 20 characters → `400` with field errors.
3. The **handler** loads the finding and calls `finding.MarkFalsePositive(...)`.
4. The **domain** checks the state machine. An invalid move throws `InvalidTransitionException` → `409`, and
   the problem details list the allowed next statuses. A valid move appends a history row (who, when, from → to, note).
5. `SaveChanges`, then the endpoint returns the updated finding, so the UI redraws from what the server now holds.

## Data model

| Table | Purpose |
|---|---|
| `Findings` | One row per unique problem. Unique on `(ApplicationId, Fingerprint)`. Stores severity, CVSS, priority score and level, status, OWASP 2021/2025, CWE, location, SLA inputs. |
| `FindingSources` | Each scanner and rule that reported the finding, with first and last report time. Two tools → one finding, two sources. |
| `FindingStatusHistory` | Append-only audit trail of every status move and its note or evidence. |
| `Applications` | Context for priority: `InternetFacing`, `HandlesSensitiveData`, owning team. |
| `Teams`, `Scanners` | Lookups. `Scanners.IsRealTool` marks the tools behind the real scans. |

Enums are stored as `int` with `CHECK` constraints. A `CHECK` also requires `ClosedAt` exactly when the status is Closed.
A covering index on `(Status, PriorityScore)` serves the default "open, highest priority first" list.

## Reads vs writes

- **Writes and the findings list** use EF Core, so every change goes through the domain methods.
- **The dashboard** uses one stored procedure, `dbo.usp_Dashboard_Metrics`, which returns 8 result sets in one
  round trip: totals, by severity, by priority, by status, OWASP 2021, OWASP 2025, aging and MTTR. Dapper reads it with
  `QueryMultiple`. The procedure ships as an embedded `.sql` file applied by a migration, so it is versioned
  with the schema. An integration test compares its figures with hand-written `COUNT(*)` queries.

## SARIF import

```mermaid
flowchart TD
    F[SARIF file] --> R[SarifReader: rules, CWE tags, security-severity,<br/>snippet, repo-relative path]
    R --> K{fingerprint known<br/>for this app?}
    K -- no --> N[Create finding, status New]
    K -- yes, open --> M[Merge: add source, update LastSeen]
    K -- yes, Closed --> O[Reopen: the fix did not hold]
    R --> V{finding in Remediation In Progress,<br/>reported by this tool before,<br/>missing from this scan?}
    V -- yes --> C[Close: verified by rescan, evidence recorded]
```

- **Code fingerprint:** `SHA-256(app | CWE | normalized path | normalized code)`. Line numbers are left out
  on purpose, so a finding survives code moving up or down the file. Identical statements in one file get
  an occurrence number.
- **Package fingerprint:** `SHA-256(app | package | version)`. All advisories for one vulnerable package version
  are one work item: one upgrade fixes them.
- When a tool gives no score, CVSS is estimated from the SARIF `level`, and the description says so.

## Security controls in the API

| Control | Where |
|---|---|
| Input validation on every command and query | FluentValidation behaviors |
| Errors as RFC 9457 problem details, no stack traces | `ProblemExceptionHandler` |
| Upload limits: 10 MB, rate limit 10 imports per minute per IP | Import endpoint |
| Security headers (CSP, `X-Content-Type-Options`, `Referrer-Policy`, frame protection) | `UseSecurityHeaders` |
| CORS from configuration, explicit origins only | `Cors:Origins` |
| Parameterized SQL only (EF Core, Dapper parameters) | Infrastructure |
| Connection string from environment or user-secrets, never committed | `ConnectionStrings__AppSec` |
| Liveness and readiness (database) health checks | `/health/live`, `/health/ready` |

**Not implemented yet, and stated plainly:** authentication. The analyst name comes from an `X-Analyst`
header so the audit trail has a name. The next step is Microsoft Entra ID (OIDC) with Analyst and Viewer roles,
where only Analysts may move a status.

## Demo mode

The public demo has no server. `config.json` sets `"demo": true`, and an Angular HTTP interceptor answers the
same `/api/...` calls from `demo-data.json`. That file is exported from the real API by
`scripts/export-demo-data.mjs`, so the demo shows what the full stack produced. Triage actions in the demo
change data in memory only and reset on reload.
