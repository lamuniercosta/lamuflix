# LamuFlix

[![CI](https://github.com/lamuniercosta/lamuflix/actions/workflows/ci.yml/badge.svg)](https://github.com/lamuniercosta/lamuflix/actions/workflows/ci.yml)

LamuFlix is a personal streaming and media library platform. It scans a local movie library, enriches each title with metadata from OMDb and TMDb, and serves browsing, watchlist, and playback through a React single-page application backed by a .NET API.

![LamuFlix dark-glass library with thumbnail grid and filters](docs/images/library.png)

Library view with the synthetic stand-in library (placeholder movies, not real data).

## Quick start

Prepare the ignored Compose settings and provider keys as described in [Run with Docker Compose](docs/operations/docker-compose.md).

```bash
git clone https://github.com/lamuniercosta/lamuflix.git
cd lamuflix
docker compose up -d --build
```

The SPA is served at http://localhost:3000. Current release: [v0.1.0 in CHANGELOG.md](CHANGELOG.md).

## What it does today

- Library browse, details, and watchlist.
- OMDb and TMDb enrichment.
- Recommendations on For You and Related.
- In-browser playback with subtitles.
- Local playback behind the `Features:LocalPlay` opt-in.
- Home deployment on a kind cluster under Argo CD.

## What it does not do

- No sign-in or second user.
- No requesting or downloading new movies.
- No video transcoding.
- Movies only.
- Loopback only.

## Operations

- [Run with Docker Compose](docs/operations/docker-compose.md)
- [Windows daily-driver setup](docs/operations/windows-daily-driver.md)
- [Home deployment (Kubernetes and GitOps)](docs/operations/home-deployment.md)
- [Subtitles](docs/operations/subtitles.md)
- [Ollama embedding model](docs/operations/ollama-embeddings.md)
- [Shared service fakes and operator test modes](docs/operations/shared-service-fakes.md)
- [Operating a library-relative upgrade](docs/operations/library-relative-upgrade.md)
- [Verification & Building](docs/operations/verification.md)
- [Observability](docs/operations/observability.md)
- [Local .NET tools](docs/operations/local-dotnet-tools.md)

### SubDL subtitle acquisition (opt-in)

SubDL is a movie-only subtitle provider behind the existing subtitle search and download surfaces. Enable it deliberately with `Subtitles:SubDl` settings; the tracked `docker/api.settings.example.json` ships an empty `Subtitles:SubDl:ApiKey` and `Subtitles:SubDl:Enabled: false`.

| Setting | Purpose |
| --- | --- |
| `Subtitles:SubDl:Enabled` | Opt-in switch; `false` leaves the provider off. |
| `Subtitles:SubDl:ApiKey` | Secret sent as `X-API-Key` only to the validated HTTPS origin; never committed. |
| `Subtitles:SubDl:BaseUrl` | Absolute HTTPS provider origin; its bare host must appear in both allowlists. |
| `Subtitles:SubDl:SearchAllowedHosts` | Bare hosts allowed for search requests. |
| `Subtitles:SubDl:DownloadAllowedHosts` | Bare hosts allowed for ZIP downloads and credential-free redirects. |
| `Subtitles:SubDl:MaxCompressedArchiveBytes` | Required positive compressed cap; example and home value `8388608` (8 MiB). |
| `Subtitles:SubDl:MaxExpandedArchiveBytes` | Required positive aggregate expanded cap; example and home value `33554432` (32 MiB). |
| `Subtitles:SubDl:MaxArchiveEntries` | Required positive entry cap; example and home value `128`. |
| `Subtitles:SubDl:RequestTimeout` | Positive request timeout, for example `00:00:15`. |

With `Enabled=false` or an empty or blank `ApiKey`, SubDL is effectively disabled: no startup failure and zero outbound calls. Enabled with a key but invalid settings (non-HTTPS `BaseUrl`, missing allowed host, or missing or non-positive cap) still allows startup, makes zero outbound calls, and reports a redacted misconfigured provider state; the key is never shown. Settings are validated before any outbound use.

Supply the key only through an approved credential channel. For `dotnet run`, set the whole `Subtitles:SubDl` section with `dotnet user-secrets` (for example `dotnet user-secrets set "Subtitles:SubDl:ApiKey" "<your key>" --project src/LamuFlix.Api`), because `src/LamuFlix.Api/appsettings.json` has no SubDL defaults. For Compose, put `SUBDL_API_KEY` in the test-key file passed to `scripts/New-ComposeApiSettings.ps1`, which renders it into the ignored `docker/api.settings.json`. For the home cluster, put `SUBDL_API_KEY` in the `secretSourcePath` file that `scripts/home/New-HomeCluster.ps1` renders into the home Kubernetes `api-settings` Secret. Both scripts set `Subtitles:SubDl:Enabled: true` only when `SUBDL_API_KEY` is non-blank, and render SubDL off with an explicit empty key otherwise. Never commit a key value to `docker/api.settings.example.json`, `.env.example`, or any other tracked file.

## Data sources

- OMDb — "All content licensed under CC BY-NC 4.0." and "This site is not endorsed by or affiliated with IMDb.com." ([terms](https://www.omdbapi.com/legal.htm), [site](https://www.omdbapi.com/)).
- TMDb — "This [website, program, service, application, product] uses TMDB and the TMDB APIs but is not endorsed, certified, or otherwise approved by TMDB." ([API terms of use](https://www.themoviedb.org/api-terms-of-use)).

## Architecture

- [Modernization story and inline C4](docs/architecture/modernization.md)
- [C4 container view](docs/architecture/c4-container.md)
- [C4 component view](docs/architecture/c4-component.md)

Architecture decisions: [docs/adr/](docs/adr/) — ports and adapters, feature-organised core, explicit handlers with decorators.

## Features

- Library browsing, watchlist, and optional local playback.
- Library recommendations on For You and Related.
- A separate read-only **Not in your library yet** section on For You that surfaces movies outside the library ranked from locally stored recommendation links. It appears only when eligible candidates exist; the library For You grid and Related remain library-only.

Product direction is set by [`specs/PRODUCT.md`](specs/PRODUCT.md); shared vocabulary lives in [`CONTEXT.md`](CONTEXT.md).
