<#
.SYNOPSIS
  Runs ImportApplications.dtsx with DTExec (file-based), then shows what the import did.

.DESCRIPTION
  Loads the CSV into etl.ApplicationStaging, then etl.usp_Applications_Merge validates it: good rows
  become applications, bad rows go to etl.ImportError with a reason, and case numbers that already
  exist are skipped, so running the same file twice adds nothing the second time.

.EXAMPLE
  ./run-package.ps1
  ./run-package.ps1 -CsvPath C:\data\applications.csv -SqlServer 'MYHOST\SQL2022'
#>
[CmdletBinding()]
param(
    [string] $CsvPath,
    [string] $SqlServer = '.'
)

$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
if (-not $CsvPath) { $CsvPath = Join-Path $here 'sample-data\applications-2026-12.csv' }
$CsvPath = (Resolve-Path $CsvPath).Path
$package = Join-Path $here 'ImportApplications.dtsx'

# Newest DTExec first (170 = SQL Server 2025, 160 = 2022).
$dtexec = '170', '160', '150' |
    ForEach-Object { "$env:ProgramFiles\Microsoft SQL Server\$_\DTS\Binn\DTExec.exe" } |
    Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $dtexec) { throw 'DTExec.exe not found. Install SQL Server Integration Services.' }

$connection = "Data Source=$SqlServer;Initial Catalog=CaseTrack;Provider=MSOLEDBSQL19;Integrated Security=SSPI;Use Encryption for Data=Optional;"
Write-Host "Running $package`n  file:   $CsvPath`n  server: $SqlServer`n  dtexec: $dtexec`n"

& $dtexec /File $package `
    /Set "\Package.Variables[User::SourceFile].Properties[Value];$CsvPath" `
    /Conn "CaseTrack;$connection" `
    /Reporting EW
$exit = $LASTEXITCODE
if ($exit -ne 0) { throw "DTExec failed with exit code $exit (1 = failure, 3 = cancelled, 4 = package not found, 5 = load failed, 6 = syntax error)." }

Write-Host "`nLatest import:"
sqlcmd -S $SqlServer -d CaseTrack -E -C -W -s ' | ' -Q @"
SET NOCOUNT ON;
SELECT TOP (1) SourceName, RowsRead, RowsInserted, RowsSkipped, RowsRejected, FinishedAt FROM etl.ImportLog ORDER BY ImportLogId DESC;
SELECT e.CaseNumber, e.Reason FROM etl.ImportError AS e
WHERE e.BatchId = (SELECT TOP (1) BatchId FROM etl.ImportLog ORDER BY ImportLogId DESC) ORDER BY e.ImportErrorId;
"@
