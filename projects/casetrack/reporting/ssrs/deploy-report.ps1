<#
.SYNOPSIS
  Deploys CaseAgingReport.rdl to SSRS 2017+ or Power BI Report Server and renders a PDF to prove it works.

.DESCRIPTION
  Uses the report server REST API v2.0 with your Windows identity. No user names or passwords are
  stored anywhere: the report's data source uses Windows integrated security, so the report runs
  as the person (or service account) viewing it, who needs casetrack_report_role in the database.

.EXAMPLE
  ./deploy-report.ps1                                   # local Power BI Report Server on port 8081
  ./deploy-report.ps1 -PortalUrl http://localhost/Reports -SqlServer 'MYHOST\SQL2022'
#>
[CmdletBinding()]
param(
    # Web portal URL (the REST API lives under <PortalUrl>/api/v2.0).
    [string] $PortalUrl = 'http://localhost:8081/Reports',
    # Web service URL, used for the test render through URL access.
    [string] $ReportServerUrl = 'http://localhost:8081/ReportServer',
    [string] $Folder = 'CaseTrack',
    # SQL Server instance the report should query. '.' is the local default instance.
    [string] $SqlServer = '.',
    [string] $Database = 'CaseTrack',
    [switch] $SkipRender
)

$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$api = "$($PortalUrl.TrimEnd('/'))/api/v2.0"

# Windows authentication over http is fine for localhost; PowerShell 7 makes you say so explicitly.
$auth = @{ UseDefaultCredentials = $true }
if ($PSVersionTable.PSVersion.Major -ge 7) { $auth.AllowUnencryptedAuthentication = $true }

function Invoke-Rs([string] $Method, [string] $Path, $Body) {
    $req = @{ Method = $Method; Uri = "$api/$Path"; ContentType = 'application/json; charset=utf-8' } + $auth
    if ($null -ne $Body) { $req.Body = [Text.Encoding]::UTF8.GetBytes(($Body | ConvertTo-Json -Depth 6)) }
    Invoke-RestMethod @req
}

function Test-CatalogItem([string] $ItemPath) {
    try { Invoke-Rs GET "CatalogItems(Path='$ItemPath')" $null | Out-Null; $true }
    catch {
        if ($_.Exception.Response -and [int]$_.Exception.Response.StatusCode -eq 404) { $false } else { throw }
    }
}

Write-Host "Report server: $api"

# 1. Folder
$folderPath = "/$Folder"
if (Test-CatalogItem $folderPath) {
    Write-Host "Folder $folderPath exists"
} else {
    Invoke-Rs POST 'Folders' @{ Name = $Folder; Path = '/' } | Out-Null
    Write-Host "Created folder $folderPath"
}

# 2. Report definition, pointed at the requested server (the file itself says Data Source=.)
$rdlPath = Join-Path $here 'CaseAgingReport.rdl'
$rdl = Get-Content $rdlPath -Raw
$connect = "Data Source=$SqlServer;Initial Catalog=$Database"
$rdl = $rdl -replace '<ConnectString>[^<]*</ConnectString>', "<ConnectString>$([Security.SecurityElement]::Escape($connect))</ConnectString>"

$reportPath = "$folderPath/CaseAgingReport"
if (Test-CatalogItem $reportPath) {
    Invoke-Rs DELETE "CatalogItems(Path='$reportPath')" $null | Out-Null
    Write-Host "Replaced existing $reportPath"
}
Invoke-Rs POST 'Reports' @{
    '@odata.type' = '#Model.Report'
    Name          = 'CaseAgingReport'
    Path          = $folderPath
    Description   = 'Open applications by age, overdue counts and decision timeliness per office and program (synthetic data).'
    Content       = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($rdl))
    ContentType   = ''
} | Out-Null
Write-Host "Deployed $reportPath (data source: $connect, Windows integrated security)"

if ($SkipRender) { return }

# 3. Render through URL access, the same way the API does, and keep the PDF as evidence.
$to = Get-Date -Format 'yyyy-MM-dd'
$from = (Get-Date).AddDays(-90).ToString('yyyy-MM-dd')
$out = Join-Path $here 'output'
New-Item -ItemType Directory -Force $out | Out-Null
$pdf = Join-Path $out 'CaseAgingReport.pdf'
$url = "$($ReportServerUrl.TrimEnd('/'))?$([Uri]::EscapeDataString($reportPath))&rs:Command=Render&rs:Format=PDF" +
       "&OfficeCode=ALL&SubmittedFrom=$from&SubmittedTo=$to"
Invoke-WebRequest -Uri $url -OutFile $pdf @auth
$head = [Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($pdf), 0, 5)
if ($head -ne '%PDF-') { throw "The render did not return a PDF. See $pdf" }
Write-Host ("Rendered {0} ({1:N0} bytes), submitted {2} to {3}" -f $pdf, (Get-Item $pdf).Length, $from, $to)
