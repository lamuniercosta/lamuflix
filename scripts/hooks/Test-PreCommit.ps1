#!/usr/bin/env pwsh
# Self-test for pre-commit and pre-commit.ps1 (LamuFlix-local).
#
#   pwsh ./scripts/hooks/Test-PreCommit.ps1
#
# Exit 0 when every case matches, 1 otherwise.

param(
    [string]$ShellHookPath = (Join-Path $PSScriptRoot 'pre-commit'),
    [string]$PsHookPath = (Join-Path $PSScriptRoot 'pre-commit.ps1')
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$failures = 0

function Assert-Case {
    param([string]$Name, [bool]$Condition, [string]$Detail = '')
    if ($Condition) { Write-Host "PASS $Name"; return }
    $suffix = if ($Detail) { " ($Detail)" } else { '' }
    Write-Host "FAIL $Name$suffix"
    $script:failures++
}

function Find-Sh {
    if (-not $IsWindows) {
        $cmd = Get-Command sh -ErrorAction SilentlyContinue
        if ($cmd) { return $cmd.Source }
    }
    $gitCmd = Get-Command git -ErrorAction SilentlyContinue
    if ($gitCmd) {
        $gitRoot = Split-Path (Split-Path $gitCmd.Source -Parent) -Parent
        foreach ($candidate in @(
            (Join-Path $gitRoot 'bin\sh.exe'),
            (Join-Path $gitRoot 'usr\bin\sh.exe')
        )) {
            if (Test-Path -LiteralPath $candidate -PathType Leaf) { return $candidate }
        }
    }
    $shCmd = Get-Command sh -ErrorAction SilentlyContinue
    if ($shCmd) { return $shCmd.Source }
    throw 'Could not locate sh executable for testing pre-commit.'
}

function Invoke-CapturedProcess {
    param(
        [string]$FilePath,
        [string[]]$Arguments,
        [string]$WorkingDirectory = ''
    )
    $psi = [System.Diagnostics.ProcessStartInfo]::new()
    $psi.FileName = $FilePath
    foreach ($arg in $Arguments) { [void]$psi.ArgumentList.Add($arg) }
    if ($WorkingDirectory) { $psi.WorkingDirectory = $WorkingDirectory }
    $psi.UseShellExecute = $false
    $psi.CreateNoWindow = $true
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true

    $proc = [System.Diagnostics.Process]::Start($psi)
    $stdout = $proc.StandardOutput.ReadToEnd()
    $stderr = $proc.StandardError.ReadToEnd()
    $proc.WaitForExit()
    return [PSCustomObject]@{
        ExitCode = $proc.ExitCode
        StdOut   = $stdout.Trim()
        StdErr   = $stderr.Trim()
    }
}

$tempDir = Join-Path ([System.IO.Path]::GetTempPath()) ('pre-commit-test-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tempDir | Out-Null

try {
    $sh = Find-Sh

    $shCopy = Join-Path $tempDir 'pre-commit'
    $psCopy = Join-Path $tempDir 'pre-commit.ps1'
    Copy-Item -LiteralPath $ShellHookPath -Destination $shCopy -Force
    Copy-Item -LiteralPath $PsHookPath -Destination $psCopy -Force

    # Case 1: pre-commit blocks with exit 1 and stderr naming pwsh when pwsh is missing.
    $shCopyUnix = $shCopy -replace '\\', '/'
    $shResult = Invoke-CapturedProcess -FilePath $sh -Arguments @('-c', "PATH=/nonexistent-dir; . '$shCopyUnix'") -WorkingDirectory $tempDir
    Assert-Case 'pre-commit exits 1 when pwsh is missing' ($shResult.ExitCode -eq 1) "exit=$($shResult.ExitCode)"
    Assert-Case 'pre-commit writes message naming pwsh to stderr when pwsh is missing' ($shResult.StdErr -match 'pwsh') "stderr='$($shResult.StdErr)'"

    # Case 2: pre-commit.ps1 blocks with exit 1 and stderr naming secret-scan.ps1 when scanner is missing.
    $pwshExe = (Get-Process -Id $PID).Path
    $psResult = Invoke-CapturedProcess -FilePath $pwshExe -Arguments @('-NoProfile', '-WindowStyle', 'Hidden', '-ExecutionPolicy', 'Bypass', '-File', $psCopy) -WorkingDirectory $tempDir
    Assert-Case 'pre-commit.ps1 exits 1 when secret-scan.ps1 is missing' ($psResult.ExitCode -eq 1) "exit=$($psResult.ExitCode)"
    Assert-Case 'pre-commit.ps1 writes message naming secret-scan.ps1 to stderr when scanner is missing' ($psResult.StdErr -match 'secret-scan\.ps1') "stderr='$($psResult.StdErr)'"
} finally {
    Remove-Item -LiteralPath $tempDir -Recurse -Force -ErrorAction SilentlyContinue
}

if ($failures -gt 0) {
    Write-Host "$failures pre-commit check(s) failed."
    exit 1
}
Write-Host 'All pre-commit checks passed.'
exit 0
