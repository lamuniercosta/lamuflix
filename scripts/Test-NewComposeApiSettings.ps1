#Requires -Version 7.0
# Companion test for New-ComposeApiSettings.ps1. File fixtures only; no Docker or cluster is touched.
# Exit 0 when every case passes, 1 otherwise.

[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'home/_home-test-lib.ps1')

$target = Join-Path $PSScriptRoot 'New-ComposeApiSettings.ps1'
$root = New-TestRoot
$repoRoot = Split-Path -Parent $PSScriptRoot
$templatePath = Join-Path (Join-Path $repoRoot 'docker') 'api.settings.example.json'

$sourceFull = Join-Path $root 'source.env'
Write-TestText -Path $sourceFull -Text "OMDB_API_KEY=omdb-test-value`nTMDB_API_KEY=tmdb-test-value`n"
$sourceNoOmdb = Join-Path $root 'source-no-omdb.env'
Write-TestText -Path $sourceNoOmdb -Text "TMDB_API_KEY=tmdb-test-value`n"
$sourceNoTmdb = Join-Path $root 'source-no-tmdb.env'
Write-TestText -Path $sourceNoTmdb -Text "OMDB_API_KEY=omdb-test-value`n"
$sourceBlankTmdb = Join-Path $root 'source-blank-tmdb.env'
Write-TestText -Path $sourceBlankTmdb -Text "OMDB_API_KEY=omdb-test-value`nTMDB_API_KEY=   `n"
$sourceSubDl = Join-Path $root 'source-subdl.env'
Write-TestText -Path $sourceSubDl -Text "OMDB_API_KEY=omdb-test-value`nTMDB_API_KEY=tmdb-test-value`nSUBDL_API_KEY=subdl-test-value`n"
$sourceBlankSubDl = Join-Path $root 'source-blank-subdl.env'
Write-TestText -Path $sourceBlankSubDl -Text "OMDB_API_KEY=omdb-test-value`nSUBDL_API_KEY=   `n"
$sourceOpenSubs = Join-Path $root 'source-opensubs.env'
Write-TestText -Path $sourceOpenSubs -Text "OMDB_API_KEY=omdb-test-value`nOPENSUBTITLES_API_KEY=opensubs-source-value`n"
$sourceBlankOpenSubs = Join-Path $root 'source-blank-opensubs.env'
Write-TestText -Path $sourceBlankOpenSubs -Text "OMDB_API_KEY=omdb-test-value`nOPENSUBTITLES_API_KEY=   `n"
$templateSettings = Get-Content -LiteralPath $templatePath -Raw | ConvertFrom-Json

function Invoke-ComposeSettingsCase {
    param([string]$SettingsPath, [string[]]$ExtraArgs = @())
    $output = @(& pwsh -NoProfile -File $target -SettingsPath $SettingsPath @ExtraArgs 2>&1 | ForEach-Object { [string]$_ })
    return [pscustomobject]@{ ExitCode = $LASTEXITCODE; Output = ($output -join "`n") }
}

# Case 1: fresh render from the template and the shared source.
$settings1 = Join-Path $root 'case-fresh/api.settings.json'
$r1 = Invoke-ComposeSettingsCase -SettingsPath $settings1 -ExtraArgs @('-SecretSourcePath', $sourceFull)
Assert-Case 'fresh render: exit 0' ($r1.ExitCode -eq 0) "exit $($r1.ExitCode)"
Assert-Case 'fresh render: settings file created' (Test-Path -LiteralPath $settings1)
if (Test-Path -LiteralPath $settings1) {
    $s1 = Get-Content -LiteralPath $settings1 -Raw | ConvertFrom-Json
    Assert-Case 'fresh render: OMDb key copied from source' ([string]$s1.Omdb.ApiKey -eq 'omdb-test-value')
    Assert-Case 'fresh render: TMDb key copied from source' ([string]$s1.Tmdb.ApiKey -eq 'tmdb-test-value')
    Assert-Case 'fresh render: TMDb enablement from the template' (([bool]$s1.Tmdb.Enabled) -eq $true)
    Assert-Case 'fresh render: compose key set is test' ([string]$s1.ProviderKeys.KeySet -eq 'test')
    Assert-Case 'fresh render: connection string from the template' ([string]$s1.ConnectionStrings.DefaultConnection -match '^Host=postgres')
    Assert-Case 'fresh render: template has no secret values' ((Get-Content -LiteralPath $templatePath -Raw) -notmatch 'omdb-test-value|tmdb-test-value|subdl-test-value')
    Assert-Case 'fresh render: SubDL off without a source key' ((([bool]$s1.Subtitles.SubDl.Enabled) -eq $false) -and ([string]$s1.Subtitles.SubDl.ApiKey -eq '') -and ($s1.Subtitles.SubDl.PSObject.Properties.Name -contains 'ApiKey'))
}

# Case 2: existing settings keep their non-provider values; provider keys are replaced from the source.
$settings2 = Join-Path $root 'case-keep/api.settings.json'
$existing = Get-Content -LiteralPath $templatePath -Raw | ConvertFrom-Json
$existing.ConnectionStrings.DefaultConnection = 'Host=postgres;Database=lamuflix;Username=local-user;Password=fix-pw'
$existing.RabbitMq.Password = 'local-rabbit'
$existing.Library.RootPath = '/media/videos'
$existing.Subtitles.OpenSubtitles.ApiKey = 'subs-test-value'
$existing.Omdb.ApiKey = 'stale-omdb'
$existing.Tmdb.ApiKey = 'stale-tmdb'
$existing.Subtitles.SubDl.ApiKey = 'stale-subdl'
$existing.Subtitles.SubDl.Enabled = $true
New-Item -ItemType Directory -Force -Path (Split-Path $settings2) | Out-Null
[System.IO.File]::WriteAllText($settings2, ($existing | ConvertTo-Json -Depth 20), [System.Text.UTF8Encoding]::new($false))
$r2 = Invoke-ComposeSettingsCase -SettingsPath $settings2 -ExtraArgs @('-SecretSourcePath', $sourceFull)
Assert-Case 'existing settings: exit 0' ($r2.ExitCode -eq 0) "exit $($r2.ExitCode)"
if ($r2.ExitCode -eq 0) {
    $s2 = Get-Content -LiteralPath $settings2 -Raw | ConvertFrom-Json
    Assert-Case 'existing settings: OMDb key replaced from source' ([string]$s2.Omdb.ApiKey -eq 'omdb-test-value')
    Assert-Case 'existing settings: TMDb key replaced from source' ([string]$s2.Tmdb.ApiKey -eq 'tmdb-test-value')
    Assert-Case 'existing settings: connection string preserved' ([string]$s2.ConnectionStrings.DefaultConnection -eq 'Host=postgres;Database=lamuflix;Username=local-user;Password=fix-pw')
    Assert-Case 'existing settings: broker password preserved' ([string]$s2.RabbitMq.Password -eq 'local-rabbit')
    Assert-Case 'existing settings: library root preserved' ([string]$s2.Library.RootPath -eq '/media/videos')
    Assert-Case 'existing settings: subtitle key preserved' ([string]$s2.Subtitles.OpenSubtitles.ApiKey -eq 'subs-test-value')
    Assert-Case 'existing settings: compose key set is test' ([string]$s2.ProviderKeys.KeySet -eq 'test')
    Assert-Case 'existing settings: SubDL key cleared when the source has none' (([string]$s2.Subtitles.SubDl.ApiKey -eq '') -and (([bool]$s2.Subtitles.SubDl.Enabled) -eq $false))
}

# Case 3: OMDb key absent from the source; fail closed without touching the settings file.
$before3 = Get-Content -LiteralPath $settings2 -Raw
$r3 = Invoke-ComposeSettingsCase -SettingsPath $settings2 -ExtraArgs @('-SecretSourcePath', $sourceNoOmdb)
Assert-Case 'missing OMDb key: exit 1' ($r3.ExitCode -eq 1) "exit $($r3.ExitCode)"
Assert-Case 'missing OMDb key: names the key, not a value' ($r3.Output -match 'OMDB_API_KEY')
Assert-Case 'missing OMDb key: settings file untouched' ((Get-Content -LiteralPath $settings2 -Raw) -eq $before3)

# Case 4: TMDb key absent; explicit empty key, exit 0.
$settings4 = Join-Path $root 'case-no-tmdb/api.settings.json'
$r4 = Invoke-ComposeSettingsCase -SettingsPath $settings4 -ExtraArgs @('-SecretSourcePath', $sourceNoTmdb)
Assert-Case 'missing TMDb key: exit 0' ($r4.ExitCode -eq 0) "exit $($r4.ExitCode)"
if ($r4.ExitCode -eq 0) {
    $s4 = Get-Content -LiteralPath $settings4 -Raw | ConvertFrom-Json
    Assert-Case 'missing TMDb key: explicit empty key' (([string]$s4.Tmdb.ApiKey) -eq '')
    Assert-Case 'missing TMDb key: key property present' ($s4.Tmdb.PSObject.Properties.Name -contains 'ApiKey')
}

# Case 5: blank TMDb key renders the same explicit empty key.
$settings5 = Join-Path $root 'case-blank-tmdb/api.settings.json'
$r5 = Invoke-ComposeSettingsCase -SettingsPath $settings5 -ExtraArgs @('-SecretSourcePath', $sourceBlankTmdb)
Assert-Case 'blank TMDb key: exit 0' ($r5.ExitCode -eq 0) "exit $($r5.ExitCode)"
if ($r5.ExitCode -eq 0) {
    $s5 = Get-Content -LiteralPath $settings5 -Raw | ConvertFrom-Json
    Assert-Case 'blank TMDb key: explicit empty key' (([string]$s5.Tmdb.ApiKey) -eq '')
}

# Case 6: missing source file fails closed.
$settings6 = Join-Path $root 'case-no-source/api.settings.json'
$r6 = Invoke-ComposeSettingsCase -SettingsPath $settings6 -ExtraArgs @('-SecretSourcePath', (Join-Path $root 'does-not-exist.env'))
Assert-Case 'missing source file: exit 1' ($r6.ExitCode -eq 1) "exit $($r6.ExitCode)"
Assert-Case 'missing source file: nothing written' (-not (Test-Path -LiteralPath $settings6))

# Case 7: omitting -SecretSourcePath fails closed without touching the settings file.
$settings7 = Join-Path $root 'case-no-source-arg/api.settings.json'
$r7 = Invoke-ComposeSettingsCase -SettingsPath $settings7
Assert-Case 'missing -SecretSourcePath: exit 1' ($r7.ExitCode -eq 1) "exit $($r7.ExitCode)"
Assert-Case 'missing -SecretSourcePath: names the argument, not a home fallback' ($r7.Output -match 'SecretSourcePath')
Assert-Case 'missing -SecretSourcePath: nothing written' (-not (Test-Path -LiteralPath $settings7))

# Case 8: blank -SecretSourcePath fails the same way.
$settings8 = Join-Path $root 'case-blank-source-arg/api.settings.json'
$r8 = Invoke-ComposeSettingsCase -SettingsPath $settings8 -ExtraArgs @('-SecretSourcePath', '   ')
Assert-Case 'blank -SecretSourcePath: exit 1' ($r8.ExitCode -eq 1) "exit $($r8.ExitCode)"
Assert-Case 'blank -SecretSourcePath: nothing written' (-not (Test-Path -LiteralPath $settings8))

# Case 9: the ignored Compose settings path is the script default and stays out of Git.
$gitignore = Get-Content -LiteralPath (Join-Path $repoRoot '.gitignore') -Raw
Assert-Case 'compose settings path stays git-ignored' ($gitignore -match '(?m)^/docker/api\.settings\.json\s*$')

# Case 10: SUBDL_API_KEY in the source turns SubDL on; other SubDL fields come from the template.
$settings10 = Join-Path $root 'case-subdl/api.settings.json'
$r10 = Invoke-ComposeSettingsCase -SettingsPath $settings10 -ExtraArgs @('-SecretSourcePath', $sourceSubDl)
Assert-Case 'SubDL key: exit 0' ($r10.ExitCode -eq 0) "exit $($r10.ExitCode)"
if ($r10.ExitCode -eq 0) {
    $sd10 = (Get-Content -LiteralPath $settings10 -Raw | ConvertFrom-Json).Subtitles.SubDl
    $tsd = $templateSettings.Subtitles.SubDl
    Assert-Case 'SubDL key: key copied from source' ([string]$sd10.ApiKey -eq 'subdl-test-value')
    Assert-Case 'SubDL key: provider enabled' (([bool]$sd10.Enabled) -eq $true)
    Assert-Case 'SubDL key: endpoint, hosts and limits from the template' (([string]$sd10.BaseUrl -eq [string]$tsd.BaseUrl) -and ((@($sd10.SearchAllowedHosts) -join ',') -eq (@($tsd.SearchAllowedHosts) -join ',')) -and ((@($sd10.DownloadAllowedHosts) -join ',') -eq (@($tsd.DownloadAllowedHosts) -join ',')) -and ([long]$sd10.MaxCompressedArchiveBytes -eq [long]$tsd.MaxCompressedArchiveBytes) -and ([long]$sd10.MaxExpandedArchiveBytes -eq [long]$tsd.MaxExpandedArchiveBytes) -and ([int]$sd10.MaxArchiveEntries -eq [int]$tsd.MaxArchiveEntries) -and ([string]$sd10.RequestTimeout -eq [string]$tsd.RequestTimeout))
}

# Case 11: existing settings whose Subtitles section predates SubDL gain the template SubDL section.
$settings11 = Join-Path $root 'case-subdl-missing/api.settings.json'
$existing11 = Get-Content -LiteralPath $templatePath -Raw | ConvertFrom-Json
$existing11.Subtitles.PSObject.Properties.Remove('SubDl')
$existing11.Subtitles.OpenSubtitles.ApiKey = 'subs-test-value'
New-Item -ItemType Directory -Force -Path (Split-Path $settings11) | Out-Null
[System.IO.File]::WriteAllText($settings11, ($existing11 | ConvertTo-Json -Depth 20), [System.Text.UTF8Encoding]::new($false))
$r11 = Invoke-ComposeSettingsCase -SettingsPath $settings11 -ExtraArgs @('-SecretSourcePath', $sourceSubDl)
Assert-Case 'SubDL section missing: exit 0' ($r11.ExitCode -eq 0) "exit $($r11.ExitCode)"
if ($r11.ExitCode -eq 0) {
    $s11 = Get-Content -LiteralPath $settings11 -Raw | ConvertFrom-Json
    Assert-Case 'SubDL section missing: section added with the source key' (($s11.Subtitles.PSObject.Properties.Name -contains 'SubDl') -and ([string]$s11.Subtitles.SubDl.ApiKey -eq 'subdl-test-value') -and (([bool]$s11.Subtitles.SubDl.Enabled) -eq $true))
    Assert-Case 'SubDL section missing: endpoint from the template' ([string]$s11.Subtitles.SubDl.BaseUrl -eq [string]$templateSettings.Subtitles.SubDl.BaseUrl)
    Assert-Case 'SubDL section missing: OpenSubtitles key preserved' ([string]$s11.Subtitles.OpenSubtitles.ApiKey -eq 'subs-test-value')
}

# Case 12: a blank SUBDL_API_KEY leaves SubDL off.
$settings12 = Join-Path $root 'case-blank-subdl/api.settings.json'
$r12 = Invoke-ComposeSettingsCase -SettingsPath $settings12 -ExtraArgs @('-SecretSourcePath', $sourceBlankSubDl)
Assert-Case 'blank SubDL key: exit 0' ($r12.ExitCode -eq 0) "exit $($r12.ExitCode)"
if ($r12.ExitCode -eq 0) {
    $sd12 = (Get-Content -LiteralPath $settings12 -Raw | ConvertFrom-Json).Subtitles.SubDl
    Assert-Case 'blank SubDL key: provider off with an explicit empty key' ((([bool]$sd12.Enabled) -eq $false) -and ([string]$sd12.ApiKey -eq ''))
}

# Case 13: OPENSUBTITLES_API_KEY in the source overrides the existing OpenSubtitles key.
$settings13 = Join-Path $root 'case-opensubs/api.settings.json'
$existing13 = Get-Content -LiteralPath $templatePath -Raw | ConvertFrom-Json
$existing13.Subtitles.OpenSubtitles.ApiKey = 'subs-test-value'
New-Item -ItemType Directory -Force -Path (Split-Path $settings13) | Out-Null
[System.IO.File]::WriteAllText($settings13, ($existing13 | ConvertTo-Json -Depth 20), [System.Text.UTF8Encoding]::new($false))
$r13 = Invoke-ComposeSettingsCase -SettingsPath $settings13 -ExtraArgs @('-SecretSourcePath', $sourceOpenSubs)
Assert-Case 'OpenSubtitles key: exit 0' ($r13.ExitCode -eq 0) "exit $($r13.ExitCode)"
if ($r13.ExitCode -eq 0) {
    $s13 = Get-Content -LiteralPath $settings13 -Raw | ConvertFrom-Json
    Assert-Case 'OpenSubtitles key: source value replaces the existing key' ([string]$s13.Subtitles.OpenSubtitles.ApiKey -eq 'opensubs-source-value')
}

# Case 14: a blank OPENSUBTITLES_API_KEY keeps the existing OpenSubtitles key.
$settings14 = Join-Path $root 'case-blank-opensubs/api.settings.json'
$existing14 = Get-Content -LiteralPath $templatePath -Raw | ConvertFrom-Json
$existing14.Subtitles.OpenSubtitles.ApiKey = 'subs-test-value'
New-Item -ItemType Directory -Force -Path (Split-Path $settings14) | Out-Null
[System.IO.File]::WriteAllText($settings14, ($existing14 | ConvertTo-Json -Depth 20), [System.Text.UTF8Encoding]::new($false))
$r14 = Invoke-ComposeSettingsCase -SettingsPath $settings14 -ExtraArgs @('-SecretSourcePath', $sourceBlankOpenSubs)
Assert-Case 'blank OpenSubtitles key: exit 0' ($r14.ExitCode -eq 0) "exit $($r14.ExitCode)"
if ($r14.ExitCode -eq 0) {
    $s14 = Get-Content -LiteralPath $settings14 -Raw | ConvertFrom-Json
    Assert-Case 'blank OpenSubtitles key: existing key preserved' ([string]$s14.Subtitles.OpenSubtitles.ApiKey -eq 'subs-test-value')
}

# Case 15: an existing Subtitles section without OpenSubtitles gains the template section with the source key.
$settings15 = Join-Path $root 'case-opensubs-missing/api.settings.json'
$existing15 = Get-Content -LiteralPath $templatePath -Raw | ConvertFrom-Json
$existing15.Subtitles.PSObject.Properties.Remove('OpenSubtitles')
New-Item -ItemType Directory -Force -Path (Split-Path $settings15) | Out-Null
[System.IO.File]::WriteAllText($settings15, ($existing15 | ConvertTo-Json -Depth 20), [System.Text.UTF8Encoding]::new($false))
$r15 = Invoke-ComposeSettingsCase -SettingsPath $settings15 -ExtraArgs @('-SecretSourcePath', $sourceOpenSubs)
Assert-Case 'OpenSubtitles section missing: exit 0' ($r15.ExitCode -eq 0) "exit $($r15.ExitCode)"
if ($r15.ExitCode -eq 0) {
    $s15 = Get-Content -LiteralPath $settings15 -Raw | ConvertFrom-Json
    Assert-Case 'OpenSubtitles section missing: section added with the source key' (($s15.Subtitles.PSObject.Properties.Name -contains 'OpenSubtitles') -and ([string]$s15.Subtitles.OpenSubtitles.ApiKey -eq 'opensubs-source-value'))
    Assert-Case 'OpenSubtitles section missing: BaseUrl from the template' ([string]$s15.Subtitles.OpenSubtitles.BaseUrl -eq [string]$templateSettings.Subtitles.OpenSubtitles.BaseUrl)
}

$combined = $r1.Output + "`n" + $r2.Output + "`n" + $r3.Output + "`n" + $r4.Output + "`n" + $r5.Output + "`n" + $r6.Output + "`n" + $r7.Output + "`n" + $r8.Output + "`n" + $r10.Output + "`n" + $r11.Output + "`n" + $r12.Output + "`n" + $r13.Output + "`n" + $r14.Output + "`n" + $r15.Output
Assert-Case 'secret values are never printed' (-not ($combined.Contains('omdb-test-value') -or $combined.Contains('tmdb-test-value') -or $combined.Contains('subs-test-value') -or $combined.Contains('fix-pw') -or $combined.Contains('local-rabbit') -or $combined.Contains('subdl-test-value') -or $combined.Contains('stale-subdl') -or $combined.Contains('opensubs-source-value')))

Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction SilentlyContinue
$failures = Get-CaseFailureCount
Write-Host ''
Write-Host "New-ComposeApiSettings companion: $failures failed"
if ($failures -gt 0) { exit 1 }
exit 0
