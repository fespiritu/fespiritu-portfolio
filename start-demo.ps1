<#
.SYNOPSIS
  Runs one of the portfolio demos locally: its API (which creates and migrates its own database) and its web app.

.DESCRIPTION
  Demo for:
    1  SQL Server and accessibility  CaseTrack: stored procedures, SSRS report, SSIS import, WCAG 2.1 AA web app
    2  Application security triage   AppSec Triage Dashboard: SARIF findings, risk scoring, triage workflow

  Needs the .NET 10 SDK, Node 20+ and a SQL Server you can reach with Windows authentication
  (default: the local default instance "."). Each API creates its own database on first start
  (CaseTrack, AppSecDashboard) and applies the migrations in the repo. No passwords are used or stored.

  No SQL Server? The same web apps run with demo data in the browser:
  https://fespiritu.github.io/fespiritu-portfolio/

.EXAMPLE
  ./start-demo.ps1                         # menu
  ./start-demo.ps1 -Track sql
  ./start-demo.ps1 -Track appsec -SqlServer 'localhost\SQLEXPRESS'
#>
[CmdletBinding()]
param(
    [ValidateSet('sql', 'appsec')] [string] $Track,
    [string] $SqlServer = '.'
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot

if (-not $Track) {
    Write-Host ''
    Write-Host 'Demo for:'
    Write-Host '  1) SQL Server and accessibility (SSRS, SSIS, WCAG) - CaseTrack'
    Write-Host '  2) Application security triage - AppSec Triage Dashboard'
    switch (Read-Host 'Choose 1 or 2') {
        '1' { $Track = 'sql' }
        '2' { $Track = 'appsec' }
        default { throw 'Choose 1 or 2.' }
    }
}

$demo = @{
    sql    = @{ Name = 'CaseTrack'; Dir = 'projects\casetrack'; Api = 'src\CaseTrack.Api'; ApiUrl = 'http://localhost:5212'
                ConnName = 'CaseTrack'; Database = 'CaseTrack'; WebPort = 4201
                Note = 'First start creates the CaseTrack database and loads 200,000 synthetic applications (about 1-2 minutes).' }
    appsec = @{ Name = 'AppSec Triage Dashboard'; Dir = 'projects\appsec-dashboard'; Api = 'src\AppSec.Api'; ApiUrl = 'http://localhost:5112'
                ConnName = 'AppSec'; Database = 'AppSecDashboard'; WebPort = 4200
                Note = 'First start creates the AppSecDashboard database and seeds it.' }
}[$Track]

foreach ($tool in 'dotnet', 'npm') {
    if (-not (Get-Command $tool -ErrorAction SilentlyContinue)) { throw "$tool was not found on PATH. Install the .NET 10 SDK and Node 20+." }
}

if (Get-Command sqlcmd -ErrorAction SilentlyContinue) {
    sqlcmd -S $SqlServer -E -C -l 5 -b -Q 'SET NOCOUNT ON; SELECT 1' | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Cannot connect to SQL Server '$SqlServer' with Windows authentication. Pass -SqlServer <instance>." }
}

$projectDir = Join-Path $root $demo.Dir
$clientDir = Join-Path $projectDir 'client'
$connection = "Server=$SqlServer;Database=$($demo.Database);Trusted_Connection=True;TrustServerCertificate=True"
$shell = (Get-Process -Id $PID).Path

Write-Host "`nStarting $($demo.Name)"
Write-Host "  SQL Server: $SqlServer (database $($demo.Database))"
Write-Host "  $($demo.Note)"

# API in its own window. Development settings apply the migrations on startup.
$apiCommand = "`$env:ConnectionStrings__$($demo.ConnName) = '$connection'; " +
              "Set-Location '$projectDir'; dotnet run --project '$($demo.Api)'"
Start-Process $shell -ArgumentList '-NoExit', '-Command', $apiCommand

# Web app in its own window.
$webCommand = "Set-Location '$clientDir'; if (-not (Test-Path node_modules)) { npm ci }; npm start -- --port $($demo.WebPort)"
Start-Process $shell -ArgumentList '-NoExit', '-Command', $webCommand

Write-Host "  API:     $($demo.ApiUrl)  (health: $($demo.ApiUrl)/health/ready)"
Write-Host "  Web app: http://localhost:$($demo.WebPort)"
Write-Host "`nWaiting for the web app..."

$webUrl = "http://localhost:$($demo.WebPort)/"
for ($i = 0; $i -lt 180; $i++) {
    try { Invoke-WebRequest $webUrl -UseBasicParsing -TimeoutSec 2 | Out-Null; break } catch { Start-Sleep -Seconds 2 }
}
Start-Process $webUrl
Write-Host "Opened $webUrl. Close the two windows to stop the demo."
