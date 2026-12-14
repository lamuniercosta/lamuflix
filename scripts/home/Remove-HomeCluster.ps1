#Requires -Version 7.0
# Removes the home kind cluster and nothing else.
#
# Safeguards, in order:
#   1. -Confirm is required.
#   2. -ClusterName is required and must be typed out. The script never falls back to the cluster named in
#      home.config.json, so a bare run, a probe or a "what does the default resolve to" check cannot hit the live one.
#   3. The catalog is always backed up first (pg_dump from postgres-0 into the backups folder, verified with
#      pg_restore -l). If the backup cannot be taken or verified the cluster is NOT removed, and there is no flag to skip it.
#      A cluster that is already absent has nothing to back up and exits 0.
#
# The catalog lives in a PersistentVolumeClaim inside the cluster, so removing the cluster discards it; restore it
# afterwards with Restore-HomeCatalog.ps1 from the backup this script reports.
# Host folders, E:\Filmes and existing dumps in the backups folder are never touched.
# -WhatIf prints the plan and changes nothing (no backup is taken).
#
# Usage: pwsh -NoProfile -File scripts/home/Remove-HomeCluster.ps1 -ClusterName <name> -Confirm [-ConfigPath <file>] [-WhatIf]
# Exit 0 when removed or when there is nothing to remove, 1 on refusal or failure.

[CmdletBinding()]
param(
    [string]$ConfigPath,
    [string]$ClusterName,
    [string]$KubeconfigPath,
    [switch]$Confirm,
    [switch]$WhatIf
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_home-common.ps1')
if ([string]::IsNullOrWhiteSpace($ConfigPath)) { $ConfigPath = Get-HomeConfigPathDefault }

function Remove-KindCluster {
    param($Cfg)
    $result = Invoke-Tool -Exe $Cfg.Kind -Arguments @('delete', 'cluster', '--name', $Cfg.ClusterName, '--kubeconfig', $Cfg.Kubeconfig)
    if ($result.ExitCode -ne 0) { throw "kind delete cluster failed (exit $($result.ExitCode))" }
}

$exitCode = 0
try {
    if (-not $Confirm) { throw 'refusing to remove the cluster without -Confirm' }
    if ([string]::IsNullOrWhiteSpace($ClusterName)) {
        throw 'refusing to remove a cluster without -ClusterName <name>; the script never defaults to the cluster in the config file'
    }

    $cfg = Read-HomeConfig -Path $ConfigPath -ClusterName $ClusterName -KubeconfigPath $KubeconfigPath
    if (-not (Test-ClusterExists -Cfg $cfg)) {
        Write-HomeInfo "no kind cluster named $($cfg.ClusterName); nothing to remove"
        exit 0
    }

    if ($WhatIf) {
        Write-HomeInfo "WhatIf: would back up the catalog from postgres-0 into $($cfg.BackupPath) and verify it with pg_restore -l"
        Write-HomeInfo "WhatIf: would then run: kind delete cluster --name $($cfg.ClusterName) --kubeconfig <scratch kubeconfig>"
        Write-HomeInfo 'WhatIf: no change made. Host folders, E:\Filmes and the backups folder are never touched.'
        exit 0
    }

    try {
        $backup = New-CatalogBackup -Cfg $cfg -Label 'preremove'
    }
    catch {
        throw "pre-removal backup failed, cluster NOT removed: $($_.Exception.Message)"
    }
    Write-HomeInfo "catalog backed up and verified: $backup"

    Remove-KindCluster -Cfg $cfg
    Write-HomeInfo "removed kind cluster $($cfg.ClusterName)"
    Write-HomeInfo 'host folders, E:\Filmes and the backups folder were not touched'
    Write-HomeInfo "restore the catalog after New-HomeCluster.ps1 with: Restore-HomeCatalog.ps1 -DumpPath $backup"
}
catch {
    Write-HomeFail $_.Exception.Message
    $exitCode = 1
}
exit $exitCode
