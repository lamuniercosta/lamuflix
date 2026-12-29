#!/usr/bin/env pwsh
<#
  Builds (or resets) the self-contained test library used by the local Maestri stack.

    pwsh scripts/Get-TestLibrary.ps1                      # fetch + transcode anything missing
    pwsh scripts/Get-TestLibrary.ps1 -Only Sintel,Frankenstein
    pwsh scripts/Get-TestLibrary.ps1 -ResetSubtitles      # delete every Subs folder and sidecar subtitle
    pwsh scripts/Get-TestLibrary.ps1 -WhatIf              # show what would be fetched

  The film list, sources, licences and expected metadata live in docker/test-library/manifest.json.
  Videos are NOT tracked in git: they are re-encoded here to 480p H.264/AAC (small, full length, so real
  subtitles keep their timing). Needs ffmpeg and ffprobe on PATH and curl.exe (Windows 10+).
  Exit 0 when every selected film is present and verified, 1 otherwise.
#>

[CmdletBinding(SupportsShouldProcess)]
param(
    [ValidateNotNullOrEmpty()]
    [string]$LibraryPath = 'F:\Dev\lamuflix-test-library',

    [ValidateNotNullOrEmpty()]
    [string]$StagingPath = 'F:\Dev\lamuflix-test-staging',

    [ValidateNotNullOrEmpty()]
    [string]$ReferencePath = 'F:\Dev\lamuflix-test-reference',

    [string]$ManifestPath = (Join-Path $PSScriptRoot '..\docker\test-library\manifest.json'),

    # Substring filter on the film folder name.
    [string[]]$Only = @(),

    # Allowed drift between the manifest duration and the encoded file, in seconds.
    [ValidateRange(0, 30)]
    [double]$DurationToleranceSeconds = 2,

    [switch]$ResetSubtitles
)

$ErrorActionPreference = 'Stop'
$subtitleExtensions = '.srt', '.vtt', '.ass', '.ssa', '.sub'

function Get-Selected($films) {
    if ($Only.Count -eq 0) { return $films }
    $films | Where-Object { $name = $_.folder; $Only | Where-Object { $name -like "*$_*" } }
}

function Get-DurationSeconds([string]$file) {
    $text = & ffprobe -v error -show_entries format=duration -of default=nw=1:nk=1 $file
    if ($LASTEXITCODE -ne 0) { return $null }
    [double]::Parse($text.Trim(), [Globalization.CultureInfo]::InvariantCulture)
}

function Test-Encoded([string]$file, $film) {
    if (-not (Test-Path -LiteralPath $file -PathType Leaf)) { return $false }
    $seconds = Get-DurationSeconds $file
    $null -ne $seconds -and [math]::Abs($seconds - $film.expectedDurationSeconds) -le $DurationToleranceSeconds
}

function Save-Source($film) {
    $name = [IO.Path]::GetFileName(([uri]$film.source.url).LocalPath)
    $target = Join-Path $StagingPath $name
    if (-not (Test-Path -LiteralPath $target)) {
        & curl.exe -L --fail -C - --retry 5 --retry-delay 10 -o $target $film.source.url
        if ($LASTEXITCODE -ne 0) { throw "Download failed ($LASTEXITCODE): $($film.source.url)" }
    }
    if ($film.source.zipEntry) {
        $entry = Join-Path $StagingPath $film.source.zipEntry
        if (-not (Test-Path -LiteralPath $entry)) { Expand-Archive -LiteralPath $target -DestinationPath $StagingPath -Force }
        return $entry
    }
    $target
}

function Convert-Film($film, [string]$source, [string]$destination) {
    New-Item -ItemType Directory -Force -Path (Split-Path $destination) | Out-Null
    & ffmpeg -hide_banner -loglevel error -y -i $source -map 0:v:0 '-map' '0:a:0?' -sn -dn -map_chapters -1 `
        -vf 'scale=-2:480' -c:v libx264 -preset medium -crf 26 -pix_fmt yuv420p `
        -c:a aac -b:a 96k -ac 2 -movflags +faststart $destination
    if ($LASTEXITCODE -ne 0) { throw "ffmpeg failed ($LASTEXITCODE) for $($film.folder)" }
}

function Save-ReferenceSubtitles($film) {
    foreach ($reference in @($film.referenceSubtitles)) {
        if (-not $reference) { continue }
        $directory = Join-Path $ReferencePath $film.referenceFolder
        $target = Join-Path $directory ([IO.Path]::GetFileName(([uri]$reference).LocalPath))
        if (Test-Path -LiteralPath $target) { continue }
        if (-not $PSCmdlet.ShouldProcess($target, 'Download reference subtitle')) { continue }
        New-Item -ItemType Directory -Force -Path $directory | Out-Null
        & curl.exe -L --fail --retry 3 -o $target $reference
        if ($LASTEXITCODE -ne 0) { throw "Reference subtitle download failed: $reference" }
    }
}

function Clear-Subtitles {
    foreach ($directory in Get-ChildItem -LiteralPath $LibraryPath -Directory) {
        $subs = Join-Path $directory.FullName 'Subs'
        if ((Test-Path -LiteralPath $subs) -and $PSCmdlet.ShouldProcess($subs, 'Remove Subs folder')) {
            Remove-Item -LiteralPath $subs -Recurse -Force
        }
        foreach ($file in Get-ChildItem -LiteralPath $directory.FullName -File | Where-Object { $subtitleExtensions -contains $_.Extension.ToLowerInvariant() }) {
            if ($PSCmdlet.ShouldProcess($file.FullName, 'Remove sidecar subtitle')) { Remove-Item -LiteralPath $file.FullName -Force }
        }
    }
}

$manifest = Get-Content -LiteralPath $ManifestPath -Raw | ConvertFrom-Json
$films = @(Get-Selected $manifest.films)
if ($films.Count -eq 0) { throw 'No film matches -Only.' }

if ($ResetSubtitles) { Clear-Subtitles; return }

foreach ($tool in 'ffmpeg', 'ffprobe', 'curl.exe') {
    if (-not (Get-Command $tool -ErrorAction SilentlyContinue)) { throw "$tool is required on PATH." }
}

$failures = 0
foreach ($film in $films) {
    $destination = Join-Path (Join-Path $LibraryPath $film.folder) "$($film.folder).mp4"
    try {
        if (Test-Encoded $destination $film) { Write-Host "ok      $($film.folder)"; Save-ReferenceSubtitles $film; continue }
        if (-not $PSCmdlet.ShouldProcess($film.folder, 'Fetch and transcode')) { continue }
        New-Item -ItemType Directory -Force -Path $LibraryPath, $StagingPath | Out-Null
        Write-Host "fetch   $($film.folder)"
        Convert-Film $film (Save-Source $film) $destination
        if (-not (Test-Encoded $destination $film)) { throw "Duration check failed for $($film.folder)" }
        Save-ReferenceSubtitles $film
        Write-Host "built   $($film.folder)"
    }
    catch {
        $failures++
        Write-Host "FAILED  $($film.folder): $($_.Exception.Message)"
    }
}
exit ($failures -gt 0 ? 1 : 0)
