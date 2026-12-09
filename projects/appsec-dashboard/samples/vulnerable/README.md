# Deliberately vulnerable training code

**Do not copy this code. It is wrong on purpose.**

These files exist so the free scanners in [`../../scans/scan.ps1`](../../scans/scan.ps1) find **real** findings to import and triage, instead of only seed data. They are never compiled into the application: `Samples.csproj` is not in `AppSec.slnx`, and nothing references it.

| File | Planted problem | CWE | Expected verdict |
|---|---|---|---|
| `CaseSearch.cs` → `SearchByName` | SQL built by string concatenation from request input | CWE-89 | True positive |
| `CaseSearch.cs` → `SearchSorted` | SQL concatenation of a column name **from a fixed allowlist** | CWE-89 | **False positive** (the trap: practise writing the justification) |
| `NoticeController.cs` | Request value written to HTML without encoding | CWE-79 | True positive |
| `DocumentsController.cs` | Endpoint returns any document by id, no authorization check | CWE-862 | True positive |
| `TokenSetup.cs` | JWT signature and lifetime validation switched off | CWE-347 | True positive |
| `PaymentClient.cs` | Hard-coded API key (fake value, generic format) | CWE-798 | True positive |
| `LegacyPackages/Samples.csproj` | Newtonsoft.Json 12.0.1 (CVE-2024-21907) | CWE-1104 | True positive (upgrade) |
| `legacy-web/package.json` | Old npm packages with published advisories | CWE-1104 | True positive (upgrade) |

The key in `PaymentClient.cs` is random text in a generic format, not a credential for any real service, and not in a format GitHub push protection blocks.
