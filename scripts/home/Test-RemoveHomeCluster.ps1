#Requires -Version 7.0
# Companion test for Remove-HomeCluster.ps1. kind, kubectl and docker are stubs; no cluster is touched.
# Exit 0 when every case passes, 1 otherwise.

[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_home-test-lib.ps1')
. (Join-Path $PSScriptRoot '_home-common.ps1')

$target = Join-Path $PSScriptRoot 'Remove-HomeCluster.ps1'
$root = New-TestRoot
$bin = New-StubBin -Dir (Join-Path $root 'bin')
$rules = Join-Path $root 'rules.json'
$library = Join-Path $root 'library'
New-Item -ItemType Directory -Force -Path $library | Out-Null

function New-RemoveOps {
    param([string]$Name)
    $ops = Join-Path $root $Name
    $secrets = Join-Path $ops 'secrets'
    $backups = Join-Path $ops 'backups'
    New-Item -ItemType Directory -Force -Path $secrets, $backups | Out-Null
    Write-TestText -Path (Join-Path $secrets 'postgres.env') -Text "POSTGRES_USER=lamuflix_test`n"
    $kube = Join-Path $ops 'kubeconfig'
    Write-TestText -Path $kube -Text ''
    $cfg = Write-TestConfig -Path (Join-Path $ops 'home.config.json') -LibraryPath $library -BackupPath $backups -KubeconfigPath $kube
    return [pscustomobject]@{ Config = $cfg; Backups = $backups }
}

function Get-FileHashText {
    param([string]$Path)
    return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash
}

function Count-LogLines {
    param($Result, [string]$Pattern)
    return @(@($Result.Log) | Where-Object { $_ -match $Pattern }).Count
}

function Get-LogIndex {
    param($Result, [string]$Pattern)
    $lines = @($Result.Log)
    for ($i = 0; $i -lt $lines.Count; $i++) {
        if ($lines[$i] -match $Pattern) { return $i }
    }
    return -1
}

# Rules for a cluster that exists. CopyLeavesFile false simulates a "kubectl cp" that produces no file.
function Get-RemoveRules {
    param([int]$DumpExit = 0, [bool]$CopyLeavesFile = $true, [int]$VerifyExit = 0, [int]$CopyAgeMinutes = 0)
    return @(
        @{ tool = 'kind'; match = '^get clusters'; stdout = 'lamuflix-home' },
        @{ tool = 'kubectl'; match = 'pg_dump'; exit = $DumpExit },
        @{ tool = 'kubectl'; match = ' cp postgres-0:'; createFromLastArg = $CopyLeavesFile; createFromLastArgAgeMinutes = $CopyAgeMinutes },
        @{ tool = 'docker'; match = ' -l /restore/'; exit = $VerifyExit },
        @{ tool = 'kind'; match = '^delete cluster'; exit = 0 }
    )
}

# Case 1: no arguments; refused before any tool is called
$o1 = New-RemoveOps 'case-noconfirm'
Write-StubRules -Path $rules -Rules @()
$r1 = Invoke-HomeCase -Script $target -Arguments @() -BinDir $bin -LogPath (Join-Path $root 'c1.log') -RulesPath $rules
Assert-Case 'no arguments: exit 1' ($r1.ExitCode -eq 1) "exit $($r1.ExitCode)"
Assert-Case 'no arguments: refused with a message' ($r1.Output -match 'refusing')
Assert-Case 'no arguments: cannot reach kind delete' (-not (Test-LogHas $r1 '^kind delete'))
Assert-Case 'no arguments: no tool was called' (@($r1.Log).Count -eq 0)

# Case 2: no -ClusterName; refused before any tool is called, even with -Confirm. The config's cluster is never a default.
$o2 = New-RemoveOps 'case-noname'
Write-StubRules -Path $rules -Rules (Get-RemoveRules)
$r2 = Invoke-HomeCase -Script $target -Arguments @('-ConfigPath', $o2.Config, '-Confirm') -BinDir $bin -LogPath (Join-Path $root 'c2.log') -RulesPath $rules
Assert-Case 'no -ClusterName: exit 1' ($r2.ExitCode -eq 1) "exit $($r2.ExitCode)"
Assert-Case 'no -ClusterName: refused and says why' ($r2.Output -match 'refusing to remove a cluster without -ClusterName')
Assert-Case 'no -ClusterName: no tool was called' (@($r2.Log).Count -eq 0)

# Case 3: the named cluster is absent; nothing to back up or remove, exit 0
$o3 = New-RemoveOps 'case-absent'
Write-StubRules -Path $rules -Rules @(@{ tool = 'kind'; match = '^get clusters'; stdout = '' })
$r3 = Invoke-HomeCase -Script $target -Arguments @('-ConfigPath', $o3.Config, '-ClusterName', 'lamuflix-home', '-Confirm') -BinDir $bin -LogPath (Join-Path $root 'c3.log') -RulesPath $rules
Assert-Case 'cluster absent: exit 0' ($r3.ExitCode -eq 0) "exit $($r3.ExitCode): $($r3.Output)"
Assert-Case 'cluster absent: says nothing to remove' ($r3.Output -match 'nothing to remove')
Assert-Case 'cluster absent: no delete, kubectl or docker calls' (-not (Test-LogHas $r3 'delete|^kubectl|^docker'))

# Case 4: happy path. The catalog is backed up and verified before the one kind delete; sentinels survive.
$o4 = New-RemoveOps 'case-happy'
$sentinel4 = Join-Path $o4.Backups 'keep-me.txt'
Write-TestText -Path $sentinel4 -Text 'sentinel'
$hash4 = Get-FileHashText $sentinel4
$libSentinel = Join-Path $library 'library-sentinel.txt'
Write-TestText -Path $libSentinel -Text 'library sentinel'
$libHash = Get-FileHashText $libSentinel
Write-StubRules -Path $rules -Rules (Get-RemoveRules)
$r4 = Invoke-HomeCase -Script $target -Arguments @('-ConfigPath', $o4.Config, '-ClusterName', 'lamuflix-home', '-Confirm') -BinDir $bin -LogPath (Join-Path $root 'c4.log') -RulesPath $rules
$dump4 = @(Get-ChildItem -LiteralPath $o4.Backups -Filter 'lamuflix-home-preremove-*.dump' -File)
Assert-Case 'happy: exit 0' ($r4.ExitCode -eq 0) "exit $($r4.ExitCode): $($r4.Output)"
Assert-Case 'happy: exactly one pre-removal dump in the backups folder' ($dump4.Count -eq 1)
Assert-Case 'happy: pg_dump ran in postgres-0' (Test-LogHas $r4 'exec postgres-0 -- pg_dump -U lamuflix_test -d lamuflix -Fc')
Assert-Case 'happy: pg_dump uses the named cluster context' (Test-LogHas $r4 '^kubectl .*--context kind-lamuflix-home -n lamuflix-home exec postgres-0 -- pg_dump')
Assert-Case 'happy: kubectl cp uses the named cluster context' (Test-LogHas $r4 '^kubectl .*--context kind-lamuflix-home -n lamuflix-home cp postgres-0:')
Assert-Case 'happy: temporary dump cleanup uses the named cluster context' (Test-LogHas $r4 '^kubectl .*--context kind-lamuflix-home -n lamuflix-home exec postgres-0 -- rm -f /tmp/preremove\.dump')
Assert-Case 'happy: dump verified with pg_restore -l' (Test-LogHas $r4 '^docker .* -l /restore/lamuflix-home-preremove-')
Assert-Case 'happy: temp dump removed inside postgres only' (Test-LogHas $r4 'rm -f /tmp/preremove\.dump')
$iDump = Get-LogIndex $r4 'pg_dump'
$iVerify = Get-LogIndex $r4 '^docker .* -l /restore/'
$iDelete = Get-LogIndex $r4 '^kind delete cluster'
Assert-Case 'happy: backup and verify come before the delete' (($iDump -ge 0) -and ($iVerify -gt $iDump) -and ($iDelete -gt $iVerify))
Assert-Case 'happy: exactly one kind delete, for the named cluster' ((Count-LogLines $r4 '^kind delete') -eq 1 -and (Test-LogHas $r4 '^kind delete cluster --name lamuflix-home --kubeconfig '))
Assert-Case 'happy: reports the backup and how to restore it' (($r4.Output -match 'catalog backed up and verified') -and ($r4.Output -match 'Restore-HomeCatalog\.ps1 -DumpPath'))
Assert-Case 'happy: backups sentinel and library sentinel survive' (((Get-FileHashText $sentinel4) -eq $hash4) -and ((Get-FileHashText $libSentinel) -eq $libHash))
Assert-Case 'happy: host folders were not touched' ($r4.Output -match 'host folders, E:\\Filmes and the backups folder were not touched')

# Case 5: pg_dump fails; the cluster is NOT removed
$o5 = New-RemoveOps 'case-dumpfail'
Write-StubRules -Path $rules -Rules (Get-RemoveRules -DumpExit 1)
$r5 = Invoke-HomeCase -Script $target -Arguments @('-ConfigPath', $o5.Config, '-ClusterName', 'lamuflix-home', '-Confirm') -BinDir $bin -LogPath (Join-Path $root 'c5.log') -RulesPath $rules
Assert-Case 'pg_dump fails: exit 1' ($r5.ExitCode -eq 1) "exit $($r5.ExitCode): $($r5.Output)"
Assert-Case 'pg_dump fails: says the cluster was not removed' ($r5.Output -match 'cluster NOT removed')
Assert-Case 'pg_dump fails: no kind delete' (-not (Test-LogHas $r5 '^kind delete'))

# Case 6: the dump is rejected by pg_restore -l; the cluster is NOT removed
$o6 = New-RemoveOps 'case-verifyfail'
Write-StubRules -Path $rules -Rules (Get-RemoveRules -VerifyExit 1)
$r6 = Invoke-HomeCase -Script $target -Arguments @('-ConfigPath', $o6.Config, '-ClusterName', 'lamuflix-home', '-Confirm') -BinDir $bin -LogPath (Join-Path $root 'c6.log') -RulesPath $rules
Assert-Case 'verify fails: exit 1' ($r6.ExitCode -eq 1) "exit $($r6.ExitCode): $($r6.Output)"
Assert-Case 'verify fails: reports the rejection and no removal' (($r6.Output -match 'pg_restore -l rejected') -and ($r6.Output -match 'cluster NOT removed'))
Assert-Case 'verify fails: no kind delete' (-not (Test-LogHas $r6 '^kind delete'))

# Case 7: kubectl cp leaves no file behind; the cluster is NOT removed
$o7 = New-RemoveOps 'case-nofile'
Write-StubRules -Path $rules -Rules (Get-RemoveRules -CopyLeavesFile $false)
$r7 = Invoke-HomeCase -Script $target -Arguments @('-ConfigPath', $o7.Config, '-ClusterName', 'lamuflix-home', '-Confirm') -BinDir $bin -LogPath (Join-Path $root 'c7.log') -RulesPath $rules
Assert-Case 'missing dump file: exit 1' ($r7.ExitCode -eq 1) "exit $($r7.ExitCode): $($r7.Output)"
Assert-Case 'missing dump file: reports it and no removal' (($r7.Output -match 'missing or empty') -and ($r7.Output -match 'cluster NOT removed'))
Assert-Case 'missing dump file: no kind delete' (-not (Test-LogHas $r7 '^kind delete'))

# Case 8: a stale copied dump is rejected and the cluster is NOT removed.
$oStale = New-RemoveOps 'case-stale-dump'
Write-StubRules -Path $rules -Rules (Get-RemoveRules -CopyAgeMinutes 11)
$rStale = Invoke-HomeCase -Script $target -Arguments @('-ConfigPath', $oStale.Config, '-ClusterName', 'lamuflix-home', '-Confirm') -BinDir $bin -LogPath (Join-Path $root 'c-stale.log') -RulesPath $rules
Assert-Case 'stale copied dump: exit 1' ($rStale.ExitCode -eq 1) "exit $($rStale.ExitCode): $($rStale.Output)"
Assert-Case 'stale copied dump: reports age refusal' ($rStale.Output -match 'backup is older than 10 minutes')
Assert-Case 'stale copied dump: no kind delete' (-not (Test-LogHas $rStale '^kind delete'))

# Case 8: -WhatIf prints the plan and changes nothing (no backup, no delete)
$o8 = New-RemoveOps 'case-whatif'
Write-StubRules -Path $rules -Rules (Get-RemoveRules)
$r8 = Invoke-HomeCase -Script $target -Arguments @('-ConfigPath', $o8.Config, '-ClusterName', 'lamuflix-home', '-Confirm', '-WhatIf') -BinDir $bin -LogPath (Join-Path $root 'c8.log') -RulesPath $rules
Assert-Case 'WhatIf: exit 0' ($r8.ExitCode -eq 0) "exit $($r8.ExitCode): $($r8.Output)"
Assert-Case 'WhatIf: prints the backup and delete plan' (($r8.Output -match 'WhatIf: would back up the catalog') -and ($r8.Output -match 'WhatIf: would then run: kind delete cluster'))
Assert-Case 'WhatIf: no delete, kubectl or docker calls' (-not (Test-LogHas $r8 'delete cluster|^kubectl|^docker'))
Assert-Case 'WhatIf: no dump written' (@(Get-ChildItem -LiteralPath $o8.Backups -Filter '*.dump' -File).Count -eq 0)

# Case 9: a scratch cluster name that is absent; the home cluster in the list is not touched
$o9 = New-RemoveOps 'case-scratch'
Write-StubRules -Path $rules -Rules @(@{ tool = 'kind'; match = '^get clusters'; stdout = 'lamuflix-home' })
$r9 = Invoke-HomeCase -Script $target -Arguments @('-ConfigPath', $o9.Config, '-ClusterName', 'lamuflix-scratch-absent', '-Confirm') -BinDir $bin -LogPath (Join-Path $root 'c9.log') -RulesPath $rules
Assert-Case 'scratch absent: exit 0' ($r9.ExitCode -eq 0) "exit $($r9.ExitCode): $($r9.Output)"
Assert-Case 'scratch absent: nothing to remove' ($r9.Output -match 'no kind cluster named lamuflix-scratch-absent; nothing to remove')
Assert-Case 'scratch absent: no delete calls' (-not (Test-LogHas $r9 'delete'))

# Case 10: the dump-age refusal. Test-DumpFresh takes a fixed clock, so no real waiting is needed.
$freshDump = Join-Path $root 'fresh.dump'
Write-TestText -Path $freshDump -Text 'x'
$written = (Get-Item -LiteralPath $freshDump).LastWriteTime
Assert-Case 'fresh dump: accepted at its own time' (Test-DumpFresh -DumpPath $freshDump -MaxAgeMinutes 10 -Now $written)
Assert-Case 'fresh dump: accepted 5 minutes later' (Test-DumpFresh -DumpPath $freshDump -MaxAgeMinutes 10 -Now $written.AddMinutes(5))
Assert-Case 'old dump: refused 2 hours later' (-not (Test-DumpFresh -DumpPath $freshDump -MaxAgeMinutes 10 -Now $written.AddHours(2)))
Assert-Case 'old dump: refused just past the limit' (-not (Test-DumpFresh -DumpPath $freshDump -MaxAgeMinutes 10 -Now $written.AddMinutes(10.5)))
Assert-Case 'missing dump: refused' (-not (Test-DumpFresh -DumpPath (Join-Path $root 'none.dump') -MaxAgeMinutes 10 -Now $written))

Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction SilentlyContinue
$failures = Get-CaseFailureCount
Write-Host ''
Write-Host "Remove companion: $failures failed"
if ($failures -gt 0) { exit 1 }
exit 0
