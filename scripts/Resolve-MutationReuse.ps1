#!/usr/bin/env pwsh
# Resolve a reusable nightly mutation report for the commit being mutated.
#
# Decides whether the nightly CI run can download and re-evaluate the merged
# stryker-report-core artifact from an earlier ci.yml schedule run on main for
# the same commit instead of running the 16 shards again. A run is reusable only
# when it is on main for this commit, was triggered by schedule or
# workflow_dispatch, is not the current run, is no older than -MaxAgeDays, its
# stryker-core-gate job has a successful "Merge shard reports" step (a run that
# reused a report has that step skipped, so reuse never chains), and it still
# has an unexpired stryker-report-core artifact. The run's and the gate job's
# conclusions are deliberately ignored: a red report is reused and stays red
# when the gate re-evaluates it.
#
# Live mode queries the GitHub API through the gh CLI. Offline mode (used by
# fixtures) reads the same shapes from JSON files: -RunsFile holds the workflow
# runs (a list or an object with workflow_runs), -JobsFile maps a run id to its
# jobs (or to an object with jobs), and -ArtifactsFile maps a run id to its
# artifacts (or to an object with artifacts).
#
# Writes one run-id= line to $env:GITHUB_OUTPUT when set and always exits 0.
# Any error warns and outputs an empty run-id so the shards run.

[CmdletBinding()]
param(
    [string]$Sha = '',
    [string]$Repo = '',
    [string]$CurrentRunId = '',
    [int]$MaxAgeDays = 7,
    [string]$RunsFile = '',
    [string]$JobsFile = '',
    [string]$ArtifactsFile = '',
    [string]$Now = ''
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Write-Decision {
    param([string]$RunId, [string]$Reason)
    Write-Host "run-id=$RunId"
    Write-Host $Reason
    if (-not [string]::IsNullOrEmpty($env:GITHUB_OUTPUT)) {
        try {
            Add-Content -LiteralPath $env:GITHUB_OUTPUT -Value "run-id=$RunId"
        }
        catch {
            Write-Host "::warning::Could not write GITHUB_OUTPUT: $($_.Exception.Message)"
        }
    }
}

function Get-UtcTimestamp {
    param([string]$Value)
    if ([string]::IsNullOrWhiteSpace($Value)) {
        return [DateTimeOffset]::UtcNow
    }
    return [DateTimeOffset]::Parse($Value, [System.Globalization.CultureInfo]::InvariantCulture).ToUniversalTime()
}

function ConvertTo-UtcDateTimeOffset {
    param($Value)
    if ($Value -is [DateTime]) {
        return [DateTimeOffset]::new($Value.ToUniversalTime())
    }
    return [DateTimeOffset]::Parse([string]$Value, [System.Globalization.CultureInfo]::InvariantCulture, [System.Globalization.DateTimeStyles]::AssumeUniversal).ToUniversalTime()
}

function Get-RunSkipReason {
    param($Run, [string]$TargetSha, [string]$CurrentId, [int]$MaxAge, [DateTimeOffset]$NowUtc)
    $id = [string]$Run.id
    if ($CurrentId -ne '' -and $id -eq $CurrentId) { return "it is the current run $CurrentId" }
    if ([string]$Run.path -ne '.github/workflows/ci.yml') { return "workflow path '$([string]$Run.path)' is not '.github/workflows/ci.yml'" }
    if ([string]$Run.head_branch -ne 'main') { return "head_branch '$([string]$Run.head_branch)' is not 'main'" }
    if ([string]$Run.head_sha -ne $TargetSha) { return "head_sha $([string]$Run.head_sha) does not match $TargetSha" }
    $triggerEvent = [string]$Run.event
    if ($triggerEvent -ne 'schedule' -and $triggerEvent -ne 'workflow_dispatch') { return "event '$triggerEvent' is not schedule or workflow_dispatch" }
    $created = ConvertTo-UtcDateTimeOffset $Run.created_at
    if ($created -lt $NowUtc.AddDays(-$MaxAge)) { return "created_at $([string]$Run.created_at) is older than $MaxAge days" }
    return ''
}

function Get-RunIneligibleReason {
    param($Jobs, $Artifacts)
    $gateJob = $null
    foreach ($job in @($Jobs)) {
        if ([string]$job.name -eq 'stryker-core-gate') { $gateJob = $job; break }
    }
    if ($null -eq $gateJob) { return 'the stryker-core-gate job is missing' }
    $mergeStep = $null
    foreach ($step in @($gateJob.steps)) {
        if ([string]$step.name -eq 'Merge shard reports') { $mergeStep = $step; break }
    }
    if ($null -eq $mergeStep) { return "the stryker-core-gate job has no 'Merge shard reports' step" }
    $conclusion = [string]$mergeStep.conclusion
    if ($conclusion -ne 'success') {
        $state = if ($conclusion -eq '') { 'missing' } else { $conclusion }
        return "the 'Merge shard reports' step concluded '$state'"
    }
    $unexpired = $false
    $expiredSeen = $false
    foreach ($artifact in @($Artifacts)) {
        if ([string]$artifact.name -ne 'stryker-report-core') { continue }
        if ([bool]$artifact.expired) { $expiredSeen = $true; continue }
        $unexpired = $true
        break
    }
    if (-not $unexpired) {
        if ($expiredSeen) { return 'the stryker-report-core artifact is expired' }
        return 'there is no stryker-report-core artifact'
    }
    return ''
}

function ConvertTo-JobList {
    param($Value)
    if ($Value -is [System.Collections.IDictionary] -and $Value.Contains('jobs')) {
        return @($Value['jobs'])
    }
    return @($Value)
}

function ConvertTo-ArtifactList {
    param($Value)
    if ($Value -is [System.Collections.IDictionary] -and $Value.Contains('artifacts')) {
        return @($Value['artifacts'])
    }
    return @($Value)
}

function Get-LiveRuns {
    param([string]$RepoName, [string]$TargetSha)
    $raw = & gh api "repos/$RepoName/actions/workflows/ci.yml/runs?branch=main&head_sha=$TargetSha&per_page=100" --jq '[.workflow_runs[] | {id, event, path, head_branch, head_sha, created_at}]'
    if ($LASTEXITCODE -ne 0) { throw "gh api workflow runs failed for commit $TargetSha" }
    return @(($raw | Out-String) | ConvertFrom-Json)
}

function Get-LiveJobs {
    param([string]$RepoName, [string]$RunId)
    $raw = @(& gh api "repos/$RepoName/actions/runs/$RunId/jobs" --paginate --jq '.jobs[] | {name, conclusion, steps: [.steps[] | {name, conclusion}]}')
    if ($LASTEXITCODE -ne 0) { throw "gh api jobs failed for run ${RunId}" }
    $jobs = [System.Collections.Generic.List[object]]::new()
    foreach ($line in $raw) {
        if ([string]::IsNullOrWhiteSpace([string]$line)) { continue }
        $jobs.Add(($line | ConvertFrom-Json))
    }
    return @($jobs)
}

function Get-LiveArtifacts {
    param([string]$RepoName, [string]$RunId)
    $raw = & gh api "repos/$RepoName/actions/runs/$RunId/artifacts?name=stryker-report-core" --jq '[.artifacts[] | {name, expired}]'
    if ($LASTEXITCODE -ne 0) { throw "gh api artifacts failed for run ${RunId}" }
    return @(($raw | Out-String) | ConvertFrom-Json)
}

function Find-ReusableRun {
    param($Runs, [string]$TargetSha, [string]$CurrentId, [int]$MaxAge, [DateTimeOffset]$NowUtc, [scriptblock]$GetJobs, [scriptblock]$GetArtifacts, [ref]$Reason)
    $candidates = [System.Collections.Generic.List[object]]::new()
    $reasons = [System.Collections.Generic.List[string]]::new()
    foreach ($run in @($Runs)) {
        $skip = Get-RunSkipReason $run $TargetSha $CurrentId $MaxAge $NowUtc
        if ($skip -ne '') {
            $reasons.Add($skip)
            continue
        }
        $created = ConvertTo-UtcDateTimeOffset $run.created_at
        $candidates.Add([pscustomobject]@{ Run = $run; Created = $created })
    }
    $sorted = @($candidates | Sort-Object -Property Created -Descending)
    foreach ($candidate in $sorted) {
        $run = $candidate.Run
        $id = [string]$run.id
        $jobs = & $GetJobs $id
        $artifacts = & $GetArtifacts $id
        $ineligible = Get-RunIneligibleReason $jobs $artifacts
        if ($ineligible -eq '') {
            $Reason.Value = ''
            return $run
        }
        $reasons.Add("run $id is not reusable because $ineligible")
    }
    if ($reasons.Count -eq 0) {
        $Reason.Value = 'there is no ci.yml run on main for this commit within the age limit'
    }
    else {
        $unique = @($reasons | Select-Object -Unique)
        $Reason.Value = $unique -join '; '
    }
    return $null
}

function Get-OfflineEntry {
    param($Map, [string]$RunId, [string]$Label)
    if (-not $Map.Contains($RunId)) { throw "$Label file has no entry for run $RunId" }
    return $Map[$RunId]
}

try {
    $offline = $RunsFile -ne ''
    if ($offline) {
        if (-not $JobsFile -or -not $ArtifactsFile) {
            throw 'offline mode needs -RunsFile, -JobsFile and -ArtifactsFile'
        }
    }
    else {
        if (-not $Sha -or -not $Repo) {
            throw 'live mode needs -Sha and -Repo'
        }
    }
    if (-not $Sha) { throw '-Sha is required' }

    $nowUtc = Get-UtcTimestamp $Now
    $selected = $null
    $reason = ''

    if ($offline) {
        $runsRaw = Get-Content -LiteralPath $RunsFile -Raw | ConvertFrom-Json
        $runs = @($runsRaw)
        $parsedProps = $runsRaw.PSObject.Properties
        if ($null -ne $parsedProps -and $null -ne $parsedProps['workflow_runs']) {
            $runs = @($parsedProps['workflow_runs'].Value)
        }
        $jobsMap = Get-Content -LiteralPath $JobsFile -Raw | ConvertFrom-Json -AsHashtable
        $artifactsMap = Get-Content -LiteralPath $ArtifactsFile -Raw | ConvertFrom-Json -AsHashtable
        $getJobs = {
            param($id)
            return @(ConvertTo-JobList (Get-OfflineEntry $jobsMap ([string]$id) 'jobs'))
        }
        $getArtifacts = {
            param($id)
            return @(ConvertTo-ArtifactList (Get-OfflineEntry $artifactsMap ([string]$id) 'artifacts'))
        }
        $selectionReason = ''
        $selected = Find-ReusableRun $runs $Sha $CurrentRunId $MaxAgeDays $nowUtc $getJobs $getArtifacts ([ref]$selectionReason)
        $reason = $selectionReason
    }
    else {
        $runs = @(Get-LiveRuns $Repo $Sha)
        $repoName = $Repo
        $getJobs = {
            param($id)
            return @(Get-LiveJobs $repoName ([string]$id))
        }
        $getArtifacts = {
            param($id)
            return @(Get-LiveArtifacts $repoName ([string]$id))
        }
        $selectionReason = ''
        $selected = Find-ReusableRun $runs $Sha $CurrentRunId $MaxAgeDays $nowUtc $getJobs $getArtifacts ([ref]$selectionReason)
        $reason = $selectionReason
    }

    if ($null -eq $selected) {
        Write-Decision '' "No reusable mutation report for commit ${Sha}: $reason. Shards will run."
        exit 0
    }

    $selectedId = [string]$selected.id
    Write-Decision $selectedId "Reusing the mutation report from CI run $selectedId for commit $Sha (created $([string]$selected.created_at), event $([string]$selected.event)). The mutation gate re-evaluates it."
    exit 0
}
catch {
    Write-Host "::warning::Mutation reuse lookup failed: $($_.Exception.Message)"
    Write-Decision '' "No reusable mutation report. Shards will run."
    exit 0
}
