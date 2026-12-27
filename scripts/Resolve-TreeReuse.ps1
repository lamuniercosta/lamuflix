#!/usr/bin/env pwsh
# Decides whether a push to main can reuse the CI run that already passed on the
# identical tree in a merged pull request. Prints the decision and writes
# run-id=<id> (or run-id=) to GITHUB_OUTPUT. Any error keeps run-id= and exits 0,
# because failing to prove reuse must never skip tests.

[CmdletBinding()]
param(
    [string]$Sha,
    [string]$Repo,
    [string]$Tree = '',
    [string]$PullsFile = '',
    [string]$RunsFile = '',
    [string]$JobsFile = ''
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$RequiredJobs = @('build-test-format', 'web-lint-typecheck-test-build', 'e2e-smoke', 'container-build')

function Get-OptionalProp {
    param($Object, [string]$Name)
    if ($null -eq $Object) { return $null }
    $prop = $Object.PSObject.Properties[$Name]
    if ($null -eq $prop) { return $null }
    return $prop.Value
}

function Write-Decision {
    param([string]$RunId, [string]$Message, [switch]$Warn)
    if ($env:GITHUB_OUTPUT) {
        [System.IO.File]::AppendAllText($env:GITHUB_OUTPUT, "run-id=$RunId`n")
    }
    if ($Warn) { Write-Host "::warning::$Message" }
    Write-Host $Message
}

function Invoke-Gh {
    param([string[]]$Arguments)
    $errFile = [System.IO.Path]::GetTempFileName()
    try {
        $out = & gh @Arguments 2>$errFile
        $code = $LASTEXITCODE
        $err = if (Test-Path -LiteralPath $errFile) { (Get-Content -LiteralPath $errFile -Raw) } else { '' }
        if ($code -ne 0) {
            throw "gh $($Arguments -join ' ') failed: $($err.Trim())"
        }
        return ((@($out) | ForEach-Object { [string]$_ }) -join "`n").Trim()
    }
    finally {
        Remove-Item -LiteralPath $errFile -Force -ErrorAction SilentlyContinue
    }
}

function Get-JsonFile {
    param([string]$Path)
    $raw = Get-Content -LiteralPath $Path -Raw
    return ($raw | ConvertFrom-Json)
}

function Get-PushedTree {
    param([string]$OfflineTree, [string]$RepoName, [string]$CommitSha)
    if ($OfflineTree -ne '') { return $OfflineTree.Trim() }
    if ($script:Offline) { throw 'offline mode needs -Tree' }
    return (Invoke-Gh @('api', "repos/$RepoName/git/commits/$CommitSha", '--jq', '.tree.sha')).Trim()
}

function Get-PrHeadTree {
    param($Pull, [string]$RepoName)
    if ($script:Offline) {
        $offlineTree = Get-OptionalProp $Pull 'head_tree_sha'
        if ($null -eq $offlineTree) { throw "fixture PR has no head_tree_sha" }
        return ([string]$offlineTree).Trim()
    }
    $headSha = [string](Get-OptionalProp (Get-OptionalProp $Pull 'head') 'sha')
    return (Invoke-Gh @('api', "repos/$RepoName/git/commits/$headSha", '--jq', '.tree.sha')).Trim()
}

# A pull_request run tests the merge of the PR head with main, not the head itself.
# When the head already contains the commit that main was on just before the merge,
# that merge result is the head tree, so a passing run did test the pushed tree.
function Test-HeadContainsBase {
    param($Pull, [string]$RepoName, [string]$CommitSha, [string]$HeadSha)
    if ($script:Offline) {
        $contains = Get-OptionalProp $Pull 'head_contains_base'
        if ($null -eq $contains) { throw "fixture PR has no head_contains_base" }
        return [bool]$contains
    }
    $parent = Invoke-Gh @('api', "repos/$RepoName/git/commits/$CommitSha", '--jq', '.parents[0].sha')
    if ($parent -notmatch '^[0-9a-f]{40}$') { throw "commit $CommitSha has no parent" }
    $behind = Invoke-Gh @('api', "repos/$RepoName/compare/$parent...$HeadSha", '--jq', '.behind_by')
    return $behind -eq '0'
}

function Get-Pulls {
    param([string]$RepoName, [string]$CommitSha)
    if ($script:Offline) {
        return @(Get-JsonFile $script:PullsFile)
    }
    $json = Invoke-Gh @('api', "repos/$RepoName/commits/$CommitSha/pulls")
    return @($json | ConvertFrom-Json)
}

function Get-RunsForHead {
    param([string]$RepoName, [string]$HeadSha)
    if ($script:Offline) {
        $all = @(Get-JsonFile $script:RunsFile)
        $eligible = [System.Collections.Generic.List[object]]::new()
        foreach ($run in $all) {
            if ([string](Get-OptionalProp $run 'head_sha') -ne $HeadSha) { continue }
            if ([string](Get-OptionalProp $run 'event') -ne 'pull_request') { continue }
            if ([string](Get-OptionalProp $run 'status') -ne 'completed') { continue }
            $path = Get-OptionalProp $run 'path'
            if ($null -ne $path -and [string]$path -ne '.github/workflows/ci.yml') { continue }
            $eligible.Add($run)
        }
        return @($eligible | Sort-Object { [long](Get-OptionalProp $_ 'id') })
    }
    $json = Invoke-Gh @('api', "repos/$RepoName/actions/workflows/ci.yml/runs?head_sha=$HeadSha&event=pull_request&status=completed&per_page=100")
    $runs = @((($json | ConvertFrom-Json).workflow_runs))
    $eligible = [System.Collections.Generic.List[object]]::new()
    foreach ($run in $runs) {
        if ([string]$run.head_sha -ne $HeadSha) { continue }
        if ([string]$run.event -ne 'pull_request') { continue }
        if ([string]$run.status -ne 'completed') { continue }
        if ([string]$run.path -ne '.github/workflows/ci.yml') { continue }
        $eligible.Add($run)
    }
    # Run ids only grow, so the highest id is the newest run.
    return @($eligible | Sort-Object { [long]$_.id })
}

function Get-JobsForRun {
    param([string]$RepoName, $RunId)
    if ($script:Offline) {
        $map = Get-JsonFile $script:JobsFile
        $key = [string]$RunId
        $prop = $map.PSObject.Properties[$key]
        if ($null -eq $prop) { throw "jobs fixture has no entry for run $key" }
        return @($prop.Value)
    }
    $json = Invoke-Gh @('api', "repos/$RepoName/actions/runs/$RunId/jobs?per_page=100")
    return @((($json | ConvertFrom-Json).jobs))
}

function Test-JobsPassed {
    param($Jobs)
    $byName = @{}
    foreach ($job in @($Jobs)) {
        $name = [string](Get-OptionalProp $job 'name')
        if (-not $byName.ContainsKey($name)) { $byName[$name] = [System.Collections.Generic.List[object]]::new() }
        $byName[$name].Add($job)
    }
    foreach ($required in $RequiredJobs) {
        if (-not $byName.ContainsKey($required)) { return "required job $required is missing" }
        foreach ($job in $byName[$required]) {
            $conclusion = [string](Get-OptionalProp $job 'conclusion')
            if ($conclusion -ne 'success') { return "required job $required concluded '$conclusion'" }
        }
    }
    if ($byName.ContainsKey('property-tests')) {
        foreach ($job in $byName['property-tests']) {
            $conclusion = [string](Get-OptionalProp $job 'conclusion')
            if ($conclusion -ne 'success') { return "property-tests concluded '$conclusion'" }
        }
    }
    return $null
}

$script:Offline = ($PullsFile -ne '' -or $RunsFile -ne '' -or $JobsFile -ne '')
$script:PullsFile = $PullsFile
$script:RunsFile = $RunsFile
$script:JobsFile = $JobsFile

try {
    if (-not $Sha -or -not $Repo) { throw 'Resolve-TreeReuse needs -Sha and -Repo' }
    if ($script:Offline -and (-not $PullsFile -or -not $RunsFile -or -not $JobsFile)) {
        throw 'offline mode needs -PullsFile, -RunsFile and -JobsFile'
    }

    $pushedTree = Get-PushedTree $Tree $Repo $Sha
    $pulls = @(Get-Pulls $Repo $Sha)
    if ($pulls.Count -eq 0) {
        Write-Decision -RunId '' -Message "Tree reuse: running tests because no pull request references $Sha"
        exit 0
    }

    $rejections = [System.Collections.Generic.List[string]]::new()
    $candidates = [System.Collections.Generic.List[object]]::new()

    foreach ($pull in $pulls) {
        $number = [string](Get-OptionalProp $pull 'number')
        $mergedAt = Get-OptionalProp $pull 'merged_at'
        if ($null -eq $mergedAt -or [string]$mergedAt -eq '') {
            $rejections.Add("PR #$number is not merged")
            continue
        }
        $baseRef = [string](Get-OptionalProp (Get-OptionalProp $pull 'base') 'ref')
        if ($baseRef -ne 'main') {
            $rejections.Add("PR #$number targets '$baseRef', not main")
            continue
        }
        $headRepo = [string](Get-OptionalProp (Get-OptionalProp (Get-OptionalProp $pull 'head') 'repo') 'full_name')
        if ($headRepo -ne $Repo) {
            $rejections.Add("PR #$number comes from fork '$headRepo'")
            continue
        }
        $headSha = [string](Get-OptionalProp (Get-OptionalProp $pull 'head') 'sha')
        $headTree = Get-PrHeadTree $pull $Repo
        if ($headTree -ne $pushedTree) {
            $rejections.Add("PR #$number head tree $headTree differs from pushed tree $pushedTree")
            continue
        }
        if (-not (Test-HeadContainsBase $pull $Repo $Sha $headSha)) {
            $rejections.Add("PR #$number head did not contain the main commit it was merged onto")
            continue
        }

        $runs = @(Get-RunsForHead $Repo $headSha)
        if ($runs.Count -eq 0) {
            $rejections.Add("PR #$number has no completed pull_request ci.yml run for $headSha")
            continue
        }
        $run = $runs[$runs.Count - 1]
        $runId = [string](Get-OptionalProp $run 'id')
        $runConclusion = [string](Get-OptionalProp $run 'conclusion')
        if ($runConclusion -ne 'success') {
            $rejections.Add("PR #$number newest run $runId concluded '$runConclusion'")
            continue
        }
        $jobs = @(Get-JobsForRun $Repo $runId)
        $jobProblem = Test-JobsPassed $jobs
        if ($null -ne $jobProblem) {
            $rejections.Add("PR #$number run $runId is not reusable: $jobProblem")
            continue
        }
        $candidates.Add([pscustomobject]@{ Number = $number; RunId = $runId })
    }

    if ($candidates.Count -eq 0) {
        Write-Decision -RunId '' -Message "Tree reuse: running tests because no merged main PR run passed on the identical tree ($($rejections -join '; '))"
        exit 0
    }

    $newest = @($candidates | Sort-Object { [long]$_.RunId })[$candidates.Count - 1]
    Write-Decision -RunId $newest.RunId -Message "Tree reuse: reusing PR #$($newest.Number) run $($newest.RunId) because its tree matches $pushedTree"
    exit 0
}
catch {
    $message = $_.Exception.Message
    Write-Decision -RunId '' -Message "Tree reuse: running tests because the lookup failed: $message" -Warn
    exit 0
}
