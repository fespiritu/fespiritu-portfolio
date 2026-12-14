# Risk model

## Severity is not priority

- **Severity** is how bad a weakness is in general: the CVSS base score the scanner or advisory gives, in the
  standard bands (Critical ≥ 9.0, High ≥ 7.0, Medium ≥ 4.0, Low > 0).
- **Priority** is how urgent it is *here*: the severity combined with what is true about this application.

The gap between the two is what triage is for. A Medium XSS on an internet-facing portal that holds personal
data can matter more than a Critical in an internal build tool.

## Formula

```
Priority (0–100) = 0.40 × (CVSS / 10 × 100)     CVSS contributes up to 40 points
                 + 30 if the application is internet-facing
                 + 20 if it handles sensitive data (PII, CUI, payment data)
                 + 10 if a public exploit exists
```

| Priority | Score | Remediation SLA |
|---|---|---|
| Critical | 80 or more | 15 days |
| High | 60 to under 80 | 30 days |
| Medium | 40 to under 60 | 90 days |
| Low | under 40 | 180 days |

Weights, thresholds and SLA days are configuration (`Triage` section of `appsettings.json`), not code.
`GET /api/risk-policy` returns the values in force, and the UI's Risk model page renders from them.

The inputs come from different places on purpose:

| Input | Source |
|---|---|
| CVSS | The scanner or advisory. If the tool gives only a level, it is estimated and labeled as an estimate. |
| Internet-facing, sensitive data | The application inventory: facts the app owner attests to, not per-finding guesses. |
| Exploit available, CISA KEV | Threat intelligence: the advisory, KEV catalog, exploit databases. |

## The severity floor

The formula on its own has a blind spot:

> A CVSS 9.8 remote code execution on an internal application, with no sensitive data and no known exploit,
> scores 0.40 × 98 = **39.2 → Low**, with a 180-day SLA.

That is wrong. "Internal" is one firewall change, one VPN compromise or one SSRF away from "reachable",
and attackers chain internal bugs after an initial foothold. So the engine applies a floor:

- **CVSS ≥ 9.0, or listed in CISA's Known Exploited Vulnerabilities catalog → never below High.**

The floor only ever raises the priority. The UI shows "floor applied" next to the score, so the analyst can see that
the score and the band disagree and why. The findings list sorts by priority **level** first and score second,
so a floored High never sorts below a Medium.

In the real scan of this repository, `minimist 1.2.5` (prototype pollution, CVSS 9.8) lands in High on its own
score (39.2 + 30 internet-facing = 69.2). The floor is visible on seeded findings such as an internal build tool's
CVSS 9.8 package: score 39.2, priority High.

## Worked examples

| Finding | Context | Points | Priority |
|---|---|---|---|
| XSS, CVSS 6.5 | Internet-facing, PII, public exploit | 26 + 30 + 20 + 10 = 86 | Critical |
| RCE, CVSS 9.8 | Internal, no sensitive data, no exploit | 39.2 | **High (floor)** |
| SQL injection, CVSS 9.1 | Internal, sensitive data, exploit | 36.4 + 20 + 10 = 66.4 | High |
| Log injection, CVSS 4.3 | Internet-facing, no sensitive data | 17.2 + 30 = 47.2 | Medium |

All four are unit tests in `tests/AppSec.Domain.Tests/RiskScoringEngineTests.cs`, along with every band edge
(39.6 / 40, 59.6 / 60, 79.6 / 80) and the floor rules.

## Known limits and what I would add next

- **EPSS** (Exploit Prediction Scoring System) gives the probability of exploitation in the next 30 days.
  It would replace the yes/no "exploit available" with a graded factor.
- **Reachability** for dependencies: is the vulnerable function actually called? Most SCA findings are not
  reachable, and SCA tools that check this cut the noise sharply.
- **Compensating controls** (WAF rule, feature flag off, network segmentation) should lower the priority only
  with an expiry date and an owner, as a documented risk acceptance (POA&M item in federal terms), never silently.
- **CVSS v4.0** vectors, as advisories adopt them. The engine takes a score, so v4 needs no formula change.
