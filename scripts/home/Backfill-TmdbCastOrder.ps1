#Requires -Version 7.0
# Backfills the first ten unique TMDb cast names in billing order for home catalog movies.
# Usage: pwsh -NoProfile -File scripts/home/Backfill-TmdbCastOrder.ps1 [-ConfigPath <path>] [-WhatIf]

[CmdletBinding()]
param(
    [string]$ConfigPath,
    [string]$ClusterName,
    [string]$KubeconfigPath,
    [switch]$WhatIf
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_home-common.ps1')
if ([string]::IsNullOrWhiteSpace($ConfigPath)) { $ConfigPath = Get-HomeConfigPathDefault }

$AppNamespace = 'lamuflix-home'
$PostgresPod = 'postgres-0'
$DatabaseName = 'lamuflix'

function Invoke-Postgres {
    param($Cfg, [string]$DbUser, [string]$Sql)
    $arguments = @('--context', "kind-$($Cfg.ClusterName)", '-n', $AppNamespace, 'exec', $PostgresPod, '--',
        'psql', '-X', '-qAt', '-v', 'ON_ERROR_STOP=1', '-U', $DbUser, '-d', $DatabaseName, '-F', '|', '-c', $Sql)
    return Invoke-Kube -Cfg $Cfg -KubeArgs $arguments
}

function Get-ApiKey {
    param($Cfg)
    if (-not [string]::IsNullOrWhiteSpace($env:TMDB_API_KEY)) { return $env:TMDB_API_KEY.Trim() }
    return (Read-ProviderKey -Path $Cfg.SecretSourcePath -Key 'TMDB_API_KEY')
}

function Get-CastOrder {
    param([int]$TmdbId, [string]$ApiKey)
    $uri = "https://api.themoviedb.org/3/movie/$TmdbId/credits?api_key=$([uri]::EscapeDataString($ApiKey))"
    try { $response = Invoke-RestMethod -Method Get -Uri $uri -TimeoutSec 30 }
    catch { throw "TMDb credits request failed for movie $TmdbId" }
    $payloadId = 0
    if ($null -eq $response -or $null -eq $response.id -or -not [int]::TryParse([string]$response.id, [ref]$payloadId) -or $payloadId -ne $TmdbId -or
        $null -eq $response.cast -or $response.cast -isnot [System.Collections.IEnumerable] -or $response.cast -is [string]) {
        throw "TMDb credits response for movie $TmdbId had an invalid identity or no cast array"
    }

    $ordered = @($response.cast | ForEach-Object {
        $order = 0
        $personId = 0
        if ($null -eq $_.id -or -not [int]::TryParse([string]$_.id, [ref]$personId) -or $personId -le 0 -or
            $_.name -isnot [string] -or [string]::IsNullOrWhiteSpace($_.name) -or
            $null -eq $_.order -or -not [int]::TryParse([string]$_.order, [ref]$order) -or $order -lt 0) {
            throw "TMDb credits response for movie $TmdbId had an invalid cast entry"
        }
        [pscustomobject]@{ Order = $order; Name = $_.name.Trim() }
    } | Sort-Object -Stable Order)

    $seen = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::OrdinalIgnoreCase)
    $names = [System.Collections.Generic.List[string]]::new()
    foreach ($person in $ordered) {
        if ($seen.Add($person.Name)) { $names.Add($person.Name) }
        if ($names.Count -eq 10) { break }
    }
    return ,$names.ToArray()
}

$exitCode = 0
try {
    $cfg = Read-HomeConfig -Path $ConfigPath -ClusterName $ClusterName -KubeconfigPath $KubeconfigPath
    if (-not (Test-ClusterExists -Cfg $cfg)) { throw "no kind cluster named $($cfg.ClusterName)" }
    $dbUser = Read-EnvValue -Path (Join-Path (Join-Path $cfg.OpsRoot 'secrets') 'postgres.env') -Key 'POSTGRES_USER'
    if (-not $dbUser) { throw 'POSTGRES_USER not found in secrets\postgres.env; run New-HomeCluster.ps1 first' }
    $apiKey = Get-ApiKey -Cfg $cfg
    if ([string]::IsNullOrWhiteSpace($apiKey)) { throw 'TMDB_API_KEY is not available in the environment or configured secretSourcePath' }

    $schemaSql = @"
select case when to_regclass('public.movies') is not null
 and exists (select 1 from information_schema.columns where table_schema='public' and table_name='movies' and column_name='id' and data_type='integer')
 and exists (select 1 from information_schema.columns where table_schema='public' and table_name='movies' and column_name='tmdb_id' and data_type='integer')
 and exists (select 1 from information_schema.columns where table_schema='public' and table_name='movies' and column_name='tmdb_cast_order' and data_type='ARRAY' and udt_name='_text')
 then 'ready' else 'invalid' end
"@
    $schema = Invoke-Postgres -Cfg $cfg -DbUser $dbUser -Sql $schemaSql
    if ($schema.ExitCode -ne 0 -or (@($schema.Output) -join '').Trim() -ne 'ready') {
        throw 'home catalog schema is unavailable or lacks movies.id, movies.tmdb_id, or movies.tmdb_cast_order; apply the catalog migration first'
    }

    $rows = Invoke-Postgres -Cfg $cfg -DbUser $dbUser -Sql 'select id, tmdb_id from public.movies where tmdb_id is not null and tmdb_cast_order is null order by id'
    if ($rows.ExitCode -ne 0) { throw 'could not list movies missing TMDb cast order' }
    $targets = @($rows.Output | Where-Object { -not [string]::IsNullOrWhiteSpace($_) } | ForEach-Object {
        $parts = $_.Trim() -split '\|', 2
        $tmdbId = 0
        $movieId = 0
        if ($parts.Count -ne 2 -or -not [int]::TryParse($parts[0], [ref]$movieId) -or $movieId -le 0 -or -not [int]::TryParse($parts[1], [ref]$tmdbId) -or $tmdbId -le 0) {
            throw 'database returned an invalid movie identity; stopping without continuing'
        }
        [pscustomobject]@{ Id = $movieId; TmdbId = $tmdbId }
    })
    Write-HomeInfo "eligible movies: $($targets.Count)"
    if ($WhatIf) {
        Write-HomeInfo 'WhatIf: no TMDb requests or database changes made.'
        exit 0
    }

    foreach ($movie in $targets) {
        $names = Get-CastOrder -TmdbId $movie.TmdbId -ApiKey $apiKey
        $json = ConvertTo-Json -InputObject @($names) -Compress -Depth 3
        $hex = [Convert]::ToHexString([System.Text.UTF8Encoding]::new($false).GetBytes($json)).ToLowerInvariant()
        $update = "update public.movies set tmdb_cast_order = ARRAY(SELECT value FROM jsonb_array_elements_text(convert_from(decode('$hex','hex'),'UTF8')::jsonb) WITH ORDINALITY AS entries(value, ordinal) ORDER BY ordinal) where id = $($movie.Id) and tmdb_id = $($movie.TmdbId) and tmdb_cast_order is null returning id"
        $result = Invoke-Postgres -Cfg $cfg -DbUser $dbUser -Sql $update
        if ($result.ExitCode -ne 0) { throw "database update failed for movie $($movie.Id); rerun to resume" }
        $updatedId = 0
        if (-not [int]::TryParse((@($result.Output) -join '').Trim(), [ref]$updatedId) -or $updatedId -ne $movie.Id) {
            throw "movie $($movie.Id) changed identity or was updated during the run; rerun to resume"
        }
    }
    Write-HomeInfo "backfilled $($targets.Count) movies"
}
catch {
    Write-HomeFail $_.Exception.Message
    $exitCode = 1
}
exit $exitCode
