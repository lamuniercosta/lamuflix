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
