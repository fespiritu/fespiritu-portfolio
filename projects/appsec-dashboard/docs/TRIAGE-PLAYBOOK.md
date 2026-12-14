# Triage playbook

How an analyst works a finding from New to Closed in this tool, and the judgment behind each step.

```mermaid
stateDiagram-v2
    [*] --> New: scan reports it
    New --> Validated: confirmed real
    New --> FalsePositive: justified (20+ chars)
    Validated --> Assigned: owning team + ticket
    Validated --> FalsePositive
    Assigned --> RemediationInProgress
    RemediationInProgress --> Closed: rescan no longer reports it, or manual evidence
    FalsePositive --> New: justification challenged
    Closed --> Validated: reported again (automatic reopen)
```

## 1. New → Validated or False Positive

Start from the default view: open findings, highest priority first, with SLA breaches marked.

For each finding, answer three questions before deciding:

1. **Is the code path real?** Open the location. Does the flagged statement exist, and is it compiled and deployed?
   (Test code, samples and dead code are common sources of noise.)
2. **Does untrusted input reach the sink?** Trace the data back. Request parameters, headers, files and
   messages are untrusted. Constants, enum values and allow-listed values are not.
3. **Is there a control that already stops it?** Parameterization, output encoding by the framework, an
   authorization policy at a higher level. A control must be on the actual path, not just somewhere in the app.

**Validate** when input reaches the sink with no effective control. Write what you confirmed (the note goes
in the audit trail and the ticket).

**Mark false positive** only with a justification another analyst can check, for example:

> `CaseSearch.cs:42`: the only concatenated text is the ORDER BY column, looked up in the fixed
> `SortColumns` dictionary (three names, unknown keys fall back to `FullName`). The search value is a
> `SqlParameter`. Request input never reaches the SQL string. Not exploitable.

Weak justifications ("not real", "tool is noisy", "internal app") are rejected by the 20-character minimum
or should be rejected in review. A false positive can be reopened if the justification is challenged.

## 2. Validated → Assigned

- Assign to the **owning team** of the application.
- **Create the ticket.** It carries the priority and SLA date, the exact location, CWE and OWASP category,
  how to fix it, and how closure will be verified. Paste it into Azure DevOps or Jira, or attach the JSON.

## 3. Explaining a finding to the app team

Lead with impact and the fix, not the scanner name:

1. **What an attacker can do:** "Anyone on the internet can read other applicants' records by changing the search text."
2. **Where:** file and line, and the request that reaches it.
3. **The fix:** the specific change ("use a `SqlParameter` for the search term"), with a link to the CWE / OWASP cheat sheet.
4. **The deadline and why:** "High priority because the portal is internet-facing and holds PII: 30-day SLA."
5. **How we'll verify:** "After you deploy, we rescan. The ticket closes when the scan no longer reports it."

Be ready to say what would change the priority: proof the endpoint is not reachable, or an existing control.

## 4. Remediation in progress → Closed

Closure needs evidence:

- **Rescan (preferred):** import the next scan from the same tool. A finding in Remediation in progress that the
  tool reported before but not now is closed automatically, with the scan named as evidence.
- **Manual:** a short note on how it was verified (a retest request and its result, or a config screenshot reference).
  Use this when the scanner cannot see the fix, for example a WAF or infrastructure change.

If a later scan reports the same fingerprint again, the finding **reopens** to Validated, with history
showing it came back. That catches regressions and fixes that only moved the code.

## 5. When a scanner is silent

No finding is not the same as no vulnerability. In the real scan of this repository:

- **Semgrep skipped a file** because it could not parse a C# 12 primary constructor. It logs this as a warning
  in the SARIF `invocations`, not as a result. The IDOR in that file went unreported.
- Reflected XSS built with string concatenation, and a JWT setup without signature validation, were not matched.

Read the scanner's warnings, combine tool types (SAST, SCA, secrets, DAST), and keep manual review for
authorization logic, which pattern-based tools rarely understand.

## Quick reference

| Situation | Action |
|---|---|
| Same issue from two scanners | Already merged: one finding, two sources. Triage once. |
| Scanner score vs app context disagree | Trust priority for scheduling; severity stays visible for reporting. |
| CVSS ≥ 9 on an internal app | Floor keeps it at least High: do not argue it down without a documented risk acceptance. |
| Vulnerable package, several advisories | One finding per package version: one upgrade closes all of them. |
| Fix deployed but scan not run yet | Leave in Remediation in progress; close on the rescan. |
| Risk accepted by the business | Not a false positive. Track it as a risk acceptance with an owner and an expiry (POA&M). |
