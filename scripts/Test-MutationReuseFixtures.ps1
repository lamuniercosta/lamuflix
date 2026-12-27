#!/usr/bin/env pwsh
# Companion test for scripts/Resolve-MutationReuse.ps1.
# Each directory under scripts/fixtures/mutation-reuse is one case with
# runs.json (ci.yml workflow runs), jobs.json (run id -> jobs), artifacts.json
# (run id -> artifacts), args.json (sha, currentRunId, maxAgeDays, now) and
# expect.json (exitCode, runId, mustContain, mustNotContain). A case passes
# when the script exits with expect.json exitCode, writes exactly run-id=<runId>
# to GITHUB_OUTPUT and prints it, and its output contains every mustContain line
# and none of the mustNotContain lines. The run also fails when ci.yml no longer
# contains the Merge shard reports step name or the stryker-report-core artifact
# name that the resolver depends on.
# Exit 0 when all cases pass, 1 otherwise.

[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$resolver = Join-Path $PSScriptRoot 'Resolve-MutationReuse.ps1'
$fixtureRoot = Join-Path $PSScriptRoot 'fixtures/mutation-reuse'
$ciPath = Join-Path $repoRoot '.github/workflows/ci.yml'

$failures = [System.Collections.Generic.List[string]]::new()

$ciText = Get-Content -LiteralPath $ciPath -Raw
$hasMergeStep = [regex]::IsMatch($ciText, '(?m)^\s*-\s*name:\s*Merge shard reports\s*$')
$hasArtifact = [regex]::IsMatch($ciText, '(?m)^\s*name:\s*stryker-report-core\s*$')
if (-not $hasMergeStep) {
    $failures.Add("ci.yml contract: missing step name 'Merge shard reports'")
}
if (-not $hasArtifact) {
    $failures.Add("ci.yml contract: missing artifact name 'stryker-report-core'")
}
if ($hasMergeStep -and $hasArtifact) {
    Write-Host 'PASS  ci.yml contract has Merge shard reports and stryker-report-core'
}
else {
    Write-Host 'FAIL  ci.yml contract missing Merge shard reports or stryker-report-core' -ForegroundColor Red
}

$cases = @(Get-ChildItem -LiteralPath $fixtureRoot -Directory | Sort-Object Name)
if ($cases.Count -eq 0) {
    Write-Host "FAIL  no fixture cases under $fixtureRoot"
    exit 1
}

$failedCases = 0
foreach ($case in $cases) {
    $expectPath = Join-Path $case.FullName 'expect.json'
    $runsPath = Join-Path $case.FullName 'runs.json'
    $jobsPath = Join-Path $case.FullName 'jobs.json'
    $artifactsPath = Join-Path $case.FullName 'artifacts.json'
    $argsPath = Join-Path $case.FullName 'args.json'
    $missingFile = $false
    foreach ($p in @($expectPath, $runsPath, $jobsPath, $artifactsPath, $argsPath)) {
        if (-not (Test-Path -LiteralPath $p)) {
            Write-Host "FAIL  $($case.Name): missing $($p | Split-Path -Leaf)"
            $failedCases++
            $missingFile = $true
            break
        }
    }
    if ($missingFile) { continue }

    $expect = Get-Content -LiteralPath $expectPath -Raw | ConvertFrom-Json
    $caseArgs = Get-Content -LiteralPath $argsPath -Raw | ConvertFrom-Json
    # ConvertFrom-Json turns the "now" string into a DateTime; pass it back as UTC ISO text
    # so the resolver does not read it as local time.
    $caseNow = if ($caseArgs.now -is [DateTime]) { $caseArgs.now.ToUniversalTime().ToString('o') } else { [string]$caseArgs.now }

    $outputFile = Join-Path ([System.IO.Path]::GetTempPath()) ("mutation-reuse-" + [guid]::NewGuid().ToString('N') + '.out')
    if (Test-Path -LiteralPath $outputFile) { Remove-Item -LiteralPath $outputFile -Force }
    $previousOutput = $env:GITHUB_OUTPUT
    $env:GITHUB_OUTPUT = $outputFile
    try {
        $output = & pwsh -NoProfile -File $resolver `
            -Sha ([string]$caseArgs.sha) `
            -CurrentRunId ([string]$caseArgs.currentRunId) `
            -MaxAgeDays ([int]$caseArgs.maxAgeDays) `
            -RunsFile $runsPath `
            -JobsFile $jobsPath `
            -ArtifactsFile $artifactsPath `
            -Now $caseNow 2>&1
        $exitCode = $LASTEXITCODE
    }
    finally {
        if ($null -eq $previousOutput) {
            Remove-Item Env:GITHUB_OUTPUT -ErrorAction SilentlyContinue
        }
        else {
            $env:GITHUB_OUTPUT = $previousOutput
        }
    }
    $text = ($output | ForEach-Object { [string]$_ }) -join "`n"

    $problems = [System.Collections.Generic.List[string]]::new()
    if ($exitCode -ne [int]$expect.exitCode) { $problems.Add("exit $exitCode, expected $($expect.exitCode)") }

    $expectedId = [string]$expect.runId
    $stdoutIds = @([regex]::Matches($text, '(?m)^run-id=(.*)$') | ForEach-Object { $_.Groups[1].Value.Trim() })
    if ($stdoutIds.Count -ne 1) {
        $problems.Add("expected one run-id line on stdout, got $($stdoutIds.Count)")
    }
    elseif ($stdoutIds[0] -ne $expectedId) {
        $problems.Add("stdout run-id '$($stdoutIds[0])', expected '$expectedId'")
    }

    if (-not (Test-Path -LiteralPath $outputFile)) {
        $problems.Add('GITHUB_OUTPUT file was not written')
    }
    else {
        $written = (Get-Content -LiteralPath $outputFile -Raw).Trim()
        if ($written -ne "run-id=$expectedId") {
            $problems.Add("GITHUB_OUTPUT '$written', expected 'run-id=$expectedId'")
        }
    }
    Remove-Item -LiteralPath $outputFile -Force -ErrorAction SilentlyContinue

    foreach ($line in @($expect.mustContain)) {
        if (-not $text.Contains([string]$line)) { $problems.Add("output lacks '$line'") }
    }
    foreach ($line in @($expect.mustNotContain)) {
        if ($text.Contains([string]$line)) { $problems.Add("output contains forbidden '$line'") }
    }

    if ($problems.Count -eq 0) {
        Write-Host "PASS  $($case.Name) (exit $exitCode)"
    }
    else {
        $failedCases++
        Write-Host "FAIL  $($case.Name): $($problems -join '; ')" -ForegroundColor Red
        Write-Host $text
    }
}

Write-Host ''
Write-Host "$($cases.Count) cases, $failedCases failed"
if ($failedCases -gt 0 -or $failures.Count -gt 0) {
    foreach ($f in $failures) { Write-Host "FAIL  $f" -ForegroundColor Red }
    exit 1
}
exit 0
