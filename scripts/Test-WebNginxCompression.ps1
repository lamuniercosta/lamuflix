#Requires -Version 7.0
# Companion test for docker/nginx.conf. File assertions only; no Docker or cluster is touched.
# Exit 0 when every case passes, 1 otherwise.

[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'home/_home-test-lib.ps1')

$repoRoot = Split-Path -Parent $PSScriptRoot
$conf = Get-Content -LiteralPath (Join-Path $repoRoot 'docker/nginx.conf') -Raw

Assert-Case 'gzip is on' ($conf -match '(?m)^\s*gzip on;')
Assert-Case 'gzip varies by Accept-Encoding' ($conf -match '(?m)^\s*gzip_vary on;')
Assert-Case 'proxied responses are compressed' ($conf -match '(?m)^\s*gzip_proxied any;')
Assert-Case 'gzip has a compression level' ($conf -match '(?m)^\s*gzip_comp_level \d+;')
Assert-Case 'gzip has a minimum length' ($conf -match '(?m)^\s*gzip_min_length \d+;')
Assert-Case 'gzip types cover text and CSS' (($conf -match 'gzip_types') -and ($conf -match 'text/plain') -and ($conf -match 'text/css'))
Assert-Case 'gzip types do not repeat the built-in text/html default' (-not ($conf -match 'gzip_types[^;]*text/html'))
Assert-Case 'gzip types cover JavaScript' (($conf -match 'application/javascript') -or ($conf -match 'text/javascript'))
Assert-Case 'gzip types cover JSON and problem JSON' (($conf -match 'application/json') -and ($conf -match 'application/problem\+json'))
Assert-Case 'gzip types cover SVG' ($conf -match 'image/svg\+xml')
Assert-Case 'gzip types cover the HLS playlist type the API sends' ($conf -match 'application/vnd\.apple\.mpegurl')
Assert-Case 'gzip types exclude video segments and raster images' ((-not ($conf -match 'gzip_types[^;]*video/')) -and (-not ($conf -match 'gzip_types[^;]*image/(?!svg\+xml)')))
Assert-Case '/hubs/ stays uncompressed' ($conf -match '(?s)location /hubs/ \{[^}]*gzip off;')
Assert-Case 'hashed assets are cached for one year' ($conf -match '(?s)location /assets/ \{[^}]*add_header Cache-Control "public, max-age=31536000, immutable"')
Assert-Case 'a missing asset is a plain 404, not the SPA shell' ($conf -match '(?s)location /assets/ \{[^}]*try_files \$uri =404;')
Assert-Case 'the one-year asset header is not sent on errors such as 404' ((-not ($conf -match 'add_header Cache-Control "public, max-age=31536000, immutable" always')) -and (-not ($conf -match 'immutable" always')))
Assert-Case 'index.html is not cached' ($conf -match '(?s)location = /index\.html \{[^}]*add_header Cache-Control "no-cache"')
Assert-Case 'SPA routes still fall back to index.html' ($conf -match 'try_files \$uri \$uri/ /index\.html;')
Assert-Case 'the local-play deny is preserved' ($conf -match '(?s)location ~\* \^/api/movies/\[\^/\]\+/play/\?\$ \{\s*return 403;')
Assert-Case 'the API upstream is unchanged' ($conf -match 'proxy_pass http://api:8080;')
Assert-Case 'the /api/ timeouts are preserved' ($conf -match '(?s)location /api/ \{[^}]*proxy_connect_timeout 10s;[^}]*proxy_send_timeout 360s;[^}]*proxy_read_timeout 360s;')
Assert-Case 'the /hubs/ timeout is preserved' ($conf -match 'proxy_read_timeout 3600s;')
Assert-Case 'stream paths disable proxy buffering' ($conf -match '(?s)location ~\* \^/api/movies/\[\^/\]\+/stream/\?\$ \{[^}]*proxy_buffering off;')
Assert-Case 'stream paths have a 30s read timeout' ($conf -match '(?s)location ~\* \^/api/movies/\[\^/\]\+/stream/\?\$ \{[^}]*proxy_pass http://api:8080;[^}]*proxy_connect_timeout 10s;[^}]*proxy_send_timeout 360s;[^}]*proxy_read_timeout 30s;')
Assert-Case 'HLS paths are not covered by the unbuffered stream block' (-not ($conf -match 'location ~\* \^/api/movies/\[\^/\]\+/stream\(/'))

$failures = Get-CaseFailureCount
Write-Host ''
Write-Host "WebNginxCompression companion: $failures failed"
if ($failures -gt 0) { exit 1 }
exit 0
