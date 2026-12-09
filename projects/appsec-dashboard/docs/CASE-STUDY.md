# Case study: AppSec Triage Dashboard

## Problem

An application security team runs several scanners across many applications. The raw output is the
problem, not the solution:

- The same weakness arrives from two or three tools in different formats.
- Scanner severity ignores context, so the queue is sorted by the wrong thing.
- False positives get closed without a record, and come back on the next scan.
- "Fixed" is whatever the developer says, unless someone checks.
- Leadership asks for MTTR and SLA numbers that nobody can produce consistently.

## Constraints

- **Any scanner:** accept the format they all export (SARIF 2.1.0) rather than one integration per product.
- **Auditable:** every decision has a name, a time and a reason.
- **Explainable scoring:** an app team should be able to see why their finding is Critical.
- **Accessible:** usable with a keyboard and a screen reader (WCAG 2.1 AA), as federal work requires.
- **Demonstrable without infrastructure:** a public demo with no server, built from real output.

## Design decisions

| Decision | Why |
|---|---|
| Separate **severity** (CVSS) from **priority** (CVSS + exposure + data + exploit) | Triage is the gap between the two. Showing both, with the points behind priority, makes the ranking arguable on facts. |
| A **severity floor** (CVSS ≥ 9 or CISA KEV → at least High) | The weighted formula alone ranks an internal CVSS 9.8 RCE as Low. One rule fixes the blind spot without hiding it ("floor applied" is shown). |
| **Fingerprints** without line numbers | Findings survive code moving. Two tools reporting the same code merge into one finding with two sources. |
| **State machine in the domain**, invalid move → 409 with allowed moves | Rules live in one place, are unit-tested, and the API can't be used to skip validation. |
| **Closure by rescan** | Closing needs evidence. The importer closes in-progress findings the same tool no longer reports, and reopens them if they return. |
| **EF Core for writes, a stored procedure for the dashboard** | Domain methods guard every change. Metrics are set-based SQL, one round trip, checked against hand-written counts in a test. |
| **MediatR pinned to 12.x** | The last Apache-2.0 version: licensing is part of supply-chain hygiene. |
| **Scan the portfolio itself** | Real tool output, including its mistakes, is a better test of triage than synthetic data alone. |

## Results

- **Real scans of this repo** (Semgrep, gitleaks, dotnet, npm audit): 11 results imported as 7 findings
  (the 5 lodash advisories collapse into one package finding).
- **One deliberate false positive** (allow-listed ORDER BY column) is flagged by Semgrep, and the playbook shows
  the justification that clears it.
- **Three false negatives** found and explained, including a file Semgrep silently skipped because it could
  not parse C# 12 syntax. It shows up only as a warning in the SARIF.
- **Tests:** 77 domain, 7 SARIF reader (against the committed real output), 7 API integration tests on a throwaway
  SQL Server database, 6 Playwright end-to-end tests.
- **Accessibility:** axe-core reports 0 WCAG 2.1 A/AA violations on every page and on an open dialog. Keyboard paths,
  focus management, `aria-sort` and live regions are tested.

## What I would do next

1. **Authentication and roles** with Microsoft Entra ID: Analysts change status, Viewers read.
2. **CI security gate:** run the scans in Azure DevOps / GitHub Actions, upload SARIF, and fail the build on any
   new Critical finding not already accepted.
3. **EPSS and reachability** as scoring factors, to cut SCA noise.
4. **Risk acceptance** as its own status, with an owner and an expiry date (POA&M).
5. **Trend charts:** open findings and MTTR over time, per team.
