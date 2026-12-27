#!/usr/bin/env pwsh
# Companion test for scripts/Resolve-TreeReuse.ps1.
# Each directory under scripts/fixtures/tree-reuse is one case with pulls.json,
# runs.json, jobs.json, args.json and expect.json. Offline PR fixtures carry
# head_tree_sha because the live script fetches that from the commits API.
# A case passes when exitCode, the GITHUB_OUTPUT run-id line and the output
# containment rules match expect.json. Exit 0 when all cases pass, 1 otherwise.

[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$resolve = Join-Path $PSScriptRoot 'Resolve-TreeReuse.ps1'
$fixtureRoot = Join-Path $PSScriptRoot 'fixtures/tree-reuse'

$failures = [System.Collections.Generic.List[string]]::new()
if (-not (Test-Path -LiteralPath $fixtureRoot)) {
    Write-Host "FAIL  no fixture directory $fixtureRoot" -ForegroundColor Red
    exit 1
}

$cases = @(Get-ChildItem -LiteralPath $fixtureRoot -Directory | Sort-Object Name)
if ($cases.Count -eq 0) {
    Write-Host "FAIL  no fixture cases under $fixtureRoot"
    exit 1
}

$failedCases = 0
foreach ($case in $cases) {
    $expectPath = Join-Path $case.FullName 'expect.json'
    $pullsPath = Join-Path $case.FullName 'pulls.json'
    $runsPath = Join-Path $case.FullName 'runs.json'
    $jobsPath = Join-Path $case.FullName 'jobs.json'
    $argsPath = Join-Path $case.FullName 'args.json'
    $missing = @($expectPath, $pullsPath, $runsPath, $jobsPath, $argsPath | Where-Object { -not (Test-Path -LiteralPath $_) })
    if ($missing.Count -gt 0) {
        $failedCases++
        Write-Host "FAIL  $($case.Name): missing $(($missing | ForEach-Object { Split-Path -Leaf $_ }) -join ', ')" -ForegroundColor Red
        continue
    }

    $expect = Get-Content -LiteralPath $expectPath -Raw | ConvertFrom-Json
    $args = Get-Content -LiteralPath $argsPath -Raw | ConvertFrom-Json

    $outputFile = [System.IO.Path]::GetTempFileName()
    $previousOutput = $env:GITHUB_OUTPUT
    try {
        $env:GITHUB_OUTPUT = $outputFile
        $output = & pwsh -NoProfile -File $resolve -Sha $args.sha -Repo $args.repo -Tree $args.tree -PullsFile $pullsPath -RunsFile $runsPath -JobsFile $jobsPath 2>&1
        $exitCode = $LASTEXITCODE
    }
    finally {
        $env:GITHUB_OUTPUT = $previousOutput
    }
    $written = (Get-Content -LiteralPath $outputFile -Raw)
    Remove-Item -LiteralPath $outputFile -Force -ErrorAction SilentlyContinue
    if ($null -eq $written) { $written = '' }
    $text = ($output | ForEach-Object { [string]$_ }) -join "`n"

    $problems = [System.Collections.Generic.List[string]]::new()
    if ($exitCode -ne [int]$expect.exitCode) { $problems.Add("exit $exitCode, expected $($expect.exitCode)") }
    if ($written.Trim() -ne [string]$expect.output) { $problems.Add("GITHUB_OUTPUT '$($written.Trim())', expected '$($expect.output)'") }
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
