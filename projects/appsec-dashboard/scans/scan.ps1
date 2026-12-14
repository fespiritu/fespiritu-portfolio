<#
.SYNOPSIS
  Runs free security scanners against this repository and writes SARIF 2.1.0 to scans/results.

.DESCRIPTION
  SAST     Semgrep, registry rulesets p/csharp, p/secrets and p/javascript, metrics off.
  Secrets  gitleaks, over the whole repository folder.
  SCA      'dotnet list package --vulnerable' and 'npm audit', converted to SARIF by to-sarif.mjs.

  The results are committed, so the demo and the import page use real output. Import them with the
  dashboard's Import page or:  POST /api/imports/sarif?applicationId=<id>  (multipart field "file").

.PARAMETER ToolsDir
  Folder holding semgrep-venv\ and bin\gitleaks.exe. Defaults to the private ops tools folder.
#>
[CmdletBinding()]
param(
    [string]$ToolsDir = (Join-Path $PSScriptRoot '..\..\..\..\_ops\tools')
)

$ErrorActionPreference = 'Stop'
$project = Resolve-Path (Join-Path $PSScriptRoot '..')
$repo = Resolve-Path (Join-Path $project '..\..')
$out = Join-Path $PSScriptRoot 'results'
New-Item -ItemType Directory -Force $out | Out-Null

$semgrep = Join-Path $ToolsDir 'semgrep-venv\Scripts\semgrep.exe'
$gitleaks = Join-Path $ToolsDir 'bin\gitleaks.exe'
foreach ($tool in $semgrep, $gitleaks) {
    if (-not (Test-Path $tool)) { throw "Missing $tool. See _ops\MAINTAINING.md, 'Scanner tools'." }
}

Write-Host '== Semgrep (SAST)'
$env:PYTHONUTF8 = '1'
# Run from the repo root with a relative target, so SARIF paths are repo-relative.
Push-Location $repo
try {
    & $semgrep scan --config p/csharp --config p/secrets --config p/javascript --metrics off --quiet `
        --sarif --output (Join-Path $out 'semgrep.sarif') 'projects/appsec-dashboard/samples/vulnerable'
} finally { Pop-Location }
# Semgrep exits non-zero when it finds something; that is the point here.

Write-Host '== gitleaks (secrets)'
& $gitleaks dir $repo --no-banner --redact --report-format sarif --report-path (Join-Path $out 'gitleaks.sarif') --exit-code 0

Write-Host '== dotnet vulnerable packages (SCA)'
$legacy = Join-Path $project 'samples\vulnerable\LegacyPackages\Samples.csproj'
dotnet restore $legacy | Out-Null
$dotnetJson = Join-Path $env:TEMP 'appsec-dotnet-vulnerable.json'
dotnet list $legacy package --vulnerable --include-transitive --format json | Out-File -Encoding utf8 $dotnetJson
Push-Location $repo
try { node (Join-Path $PSScriptRoot 'to-sarif.mjs') dotnet $dotnetJson (Join-Path $out 'dotnet-packages.sarif') } finally { Pop-Location }

Write-Host '== npm audit (SCA)'
$npmJson = Join-Path $env:TEMP 'appsec-npm-audit.json'
Push-Location (Join-Path $project 'samples\vulnerable\legacy-web')
try { npm audit --json --package-lock-only 2>$null | Out-File -Encoding utf8 $npmJson } finally { Pop-Location }
$lock = Join-Path $project 'samples\vulnerable\legacy-web\package-lock.json'
Push-Location $repo
try { node (Join-Path $PSScriptRoot 'to-sarif.mjs') npm $npmJson (Join-Path $out 'npm-audit.sarif') $lock } finally { Pop-Location }

# Paths in SARIF should be repo-relative: never publish a machine's folder layout.
foreach ($file in Get-ChildItem $out -Filter *.sarif) {
    $text = Get-Content $file.FullName -Raw
    $root = ($repo.Path -replace '\\', '/')
    $text = $text.Replace("file:///$root/", '').Replace("$root/", '').Replace(($repo.Path -replace '\\', '\\'), '')
    Set-Content -Path $file.FullName -Value $text -Encoding utf8NoBOM
}

Get-ChildItem $out -Filter *.sarif | ForEach-Object {
    $runs = (Get-Content $_.FullName -Raw | ConvertFrom-Json).runs
    $count = ($runs | ForEach-Object { $_.results.Count } | Measure-Object -Sum).Sum
    '{0,-22} {1,4} result(s)' -f $_.Name, $count
}
