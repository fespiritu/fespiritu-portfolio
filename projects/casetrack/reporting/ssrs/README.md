# SSRS: case aging and timeliness report

[`CaseAgingReport.rdl`](CaseAgingReport.rdl) shows, per office and program, the applications received in a
date range: how many are still open and for how long (0–15, 16–30, 31–45, 46–60, over 60 days), how many are
past the program's processing standard, and the share decided on time.

- **Data:** `rpt.usp_Report_CaseAging`, the same procedure behind `GET /api/reports/case-aging`, so the report
  and the web page always agree. The Office drop-down comes from `rpt.usp_Report_OfficeList`.
- **Parameters:** Office (default *All offices*), Submitted from (default 90 days ago), Submitted to (default today).
  The procedure rejects ranges over 366 days.
- **Schema:** RDL 2016, so it runs on SSRS 2016–2022 and Power BI Report Server.
- **Connection:** Windows integrated security; no stored credentials. Readers need `casetrack_report_role`.
- **Accessibility:** header row repeats on every page; header and totals text contrast 11.5:1 and 14.9:1;
  overdue counts are bold rather than colored; tooltips explain the processing standard and the on-time counts;
  document map label for navigation.

## Deploy

```powershell
./deploy-report.ps1                       # Power BI Report Server on http://localhost:8081
./deploy-report.ps1 -PortalUrl http://localhost/Reports -ReportServerUrl http://localhost/ReportServer -SqlServer 'MYHOST\SQL2022'
```

The script uses the REST API v2.0 with your Windows identity. It creates the `/CaseTrack` folder, uploads
the report pointed at the server you choose, then renders a PDF to `output/CaseAgingReport.pdf` the same way
the API does (URL access, `rs:Format=PDF`).

To let the API serve the PDF, set `ReportServer__ReportServerUrl=http://localhost:8081/ReportServer`
(environment variable) and run the API under an account that can read `/CaseTrack`.

## Status

Written and checked as well-formed XML. Not yet rendered on a report server: that comes once Power BI
Report Server is installed on the development machine.
