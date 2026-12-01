# LamuFlix

[![CI](https://github.com/lamuniercosta/lamuflix/actions/workflows/ci.yml/badge.svg)](https://github.com/lamuniercosta/lamuflix/actions/workflows/ci.yml)

LamuFlix is a personal streaming and media library platform. It scans a local movie library, enriches each title with metadata from OMDb, and serves browsing, watchlist, and playback through a React single-page application backed by a .NET API.

Release history: [CHANGELOG.md](CHANGELOG.md).

![LamuFlix dark-glass library with thumbnail grid and filters](docs/images/library.png)

Library view with synthetic sample data.

This README describes the **2018 to 2026 modernization**: where the codebase started, where it is now, how the pieces fit together, and how to run and verify it.

## Features

- Library browsing, watchlist, and optional local playback.
- Library recommendations on For You and Related.
- A separate read-only **Not in your library yet** section on For You that surfaces movies outside the library ranked from locally stored recommendation links. It appears only when eligible candidates exist; the library For You grid and Related remain library-only.

## Modernization (2018 → 2026)

The original stack was .NET Framework / .NET Core 2.1 with a WinForms worker, MySQL persistence, and server-rendered MVC. The modern stack is **.NET 10** with a headless worker, PostgreSQL, a Minimal API, and a React SPA. Each row below names the decision record behind it.

| Before | After | Decided in |
|---|---|---|
| WinForms worker (`LamuFlix.Work`, .NET Framework 4.6.1) with a UI message loop | Headless .NET 10 `BackgroundService` (`QueueWorker`) consuming from RabbitMQ with graceful shutdown | [ADR-0004](docs/adr/ADR-0004.md) |
| MySQL via Pomelo, anemic models, MySQL-specific migrations, hard-coded connection string | PostgreSQL 16+ via Npgsql on EF Core 10, per-entity configurations, one fresh `Initial` migration, no data migration from MySQL | [ADR-0003](docs/adr/ADR-0003.md) |
| Reflection-based filtering and sorting (`DynamicQuery<T>`, `DynamicSort<T>`); unknown sort names threw, nullable titles sorted nulls first | Typed `MovieQuery` record with closed `MovieSort` / `SortDirection` SmartEnums, validated page ranges, `NULLS LAST` in both directions | [ADR-0009](docs/adr/ADR-0009.md) |
| `UseMvc` with an explicit `Microsoft.AspNetCore.App` metapackage and `IHostingEnvironment` | Minimal API on .NET 10 (`UseRouting`, `UseAuthorization`, endpoint routing, `AddControllersWithViews`) plus a React 19 / TypeScript / Vite SPA with a generated OpenAPI → TypeScript contract | [ADR-0007](docs/adr/ADR-0007.md) |
| Classic `task_queue` / `task_queue_dlq` with a connection per publish, no confirms, no retry delay | One `lamuflix.enrichment` exchange with three durable quorum queues (`enrichment.requested`, `enrichment.retry` with TTL, `enrichment.dead-letter`), publisher confirms with mandatory routing, and a sweeper for stranded work | [ADR-0004](docs/adr/ADR-0004.md), [ADR-0005](docs/adr/ADR-0005.md) |

Cross-cutting rules that hold across the whole modernization: explicit handlers with hand-wired decorators instead of MediatR ([ADR-0002](docs/adr/ADR-0002.md)), ports and adapters with a feature-organised core ([ADR-0001](docs/adr/ADR-0001.md)), caller-safe failure categories with raw errors kept in logs ([ADR-0006](docs/adr/ADR-0006.md)), `TimeProvider` for time with `DateTime.Now` failing the build, xUnit v3 only, and Testcontainers instead of mocked infrastructure ([ADR-0010](docs/adr/ADR-0010.md)).

## Architecture

C4 container view. The six boxes below are the whole runtime: the ticket's Web SPA, API, Worker, PostgreSQL, RabbitMQ, and OMDb.

```mermaid
C4Container
title LamuFlix - Container diagram (2026)
Person(user, "User", "Browses the library in a browser")
Container(spa, "Web SPA", "React 19, TypeScript, Vite", "Library browsing, import, details, watchlist")
Container(api, "API", "ASP.NET Core Minimal API, .NET 10", "Library, import, enrichment, watchlist, playback, facets")
Container(worker, "Enrichment worker", ".NET 10 BackgroundService", "Consumes the enrichment queue, calls OMDb, applies results")
ContainerDb(postgres, "PostgreSQL", "PostgreSQL 17, EF Core 10 + Npgsql", "Movies, people, genres, enrichment state")
Container(queue, "RabbitMQ", "RabbitMQ 4, quorum queues", "enrichment.requested, enrichment.retry, enrichment.dead-letter")
System_Ext(omdb, "OMDb", "External metadata provider")
Rel(user, spa, "Uses")
Rel(spa, api, "HTTPS/JSON, /api")
Rel(api, postgres, "Reads and writes, EF Core")
Rel(api, queue, "Publishes EnrichmentRequested")
Rel(worker, queue, "Consumes and acks; republishes retry and dead-letter")
Rel(worker, postgres, "Claims movies, applies enrichment")
Rel(worker, omdb, "Metadata lookup")
Rel(api, omdb, "Metadata lookup on the import path")
```

How enrichment flows: the API persists a movie as `Pending` and publishes `EnrichmentRequested`. The worker opens a scope per message, claims the movie (`TryClaimForEnrichmentAsync`), calls the metadata provider, and applies the result — or classifies the failure and follows the single Core retry policy (`Retry`, `RetryDelayed` through the TTL queue, `DeadLetter`). Both the claim lease and the retry delay keep a redelivered message from being refused and lost; a periodic sweeper re-enqueues stranded `Pending` movies ([ADR-0005](docs/adr/ADR-0005.md)). Trace context (`traceparent`, plus `tracestate` when present) propagates in message headers from publisher to consumer span.

## Run with Docker Compose

```bash
cp .env.example .env
pwsh -NoProfile -File scripts/New-ComposeApiSettings.ps1 -SecretSourcePath <test-keys-file>
docker compose up -d --build
```

For a secret-free developer stack backed by checked-in responses, see [Shared service fakes and operator test modes](docs/operations/shared-service-fakes.md).

Full Compose configuration: [docs/operations/docker-compose.md](docs/operations/docker-compose.md).

## Operations

- [Run with Docker Compose](docs/operations/docker-compose.md)
- [Windows daily-driver setup](docs/operations/windows-daily-driver.md)
- [Home deployment (Kubernetes and GitOps)](docs/operations/home-deployment.md)
- [Ollama embedding model](docs/operations/ollama-embeddings.md)
- [Shared service fakes and operator test modes](docs/operations/shared-service-fakes.md)
- [Operating a library-relative upgrade](docs/operations/library-relative-upgrade.md)
- [Verification & Building](docs/operations/verification.md)
- [Observability](docs/operations/observability.md)
- [Local .NET tools](docs/operations/local-dotnet-tools.md)

## Subtitles

Subtitle handling has two modes, and the default is the read-only one. Serving an existing subtitle is separate from acquiring a new one: nothing in ordinary playback or streaming ever calls a subtitle provider.

**Read-only demo (default).** `docker/api.settings.example.json` ships `Subtitles:SaveEnabled: false`, an empty `Subtitles:PreferredLanguages` array, and a placeholder-only `Subtitles:OpenSubtitles` section with an empty `ApiKey`, so the plain stack starts with acquisition disabled and unconfigured. Missing or invalid acquisition settings never block startup and never block existing-track serving. The Compose library mount stays read-only (`${LIBRARY_PATH:-./docker/sample-library}:/media/library:ro`), which is exactly what the demo needs:

| Endpoint | Behavior in the demo |
|---|---|
| `GET /api/movies/{id}/subtitles` | Lists the sidecar tracks discovered for the movie. |
| `GET /api/movies/{id}/subtitles/{trackId}/content` | Serves one track converted to WebVTT. |
| `GET /api/subtitles/languages` | Lists the supported languages with the configured preferences first. Needs no provider key. |
| `GET /api/movies/{id}/subtitles/search` | Searches the provider for ranked candidates in one language. In the demo it answers `409` because the provider is unconfigured; a read-only library still searches. |
| `POST /api/movies/{id}/subtitles/download` | Saves one chosen candidate into the movie `Subs` folder. In the demo it answers `409` because saving is disabled and the provider is unconfigured. |
| `GET /api/movies/{id}/subtitles/sidecar` | Serves an existing exact-basename `.srt` beside the primary video as `application/x-subrip`, byte-for-byte, with `X-Content-Type-Options: nosniff` and an attachment `Content-Disposition`. This path makes no provider traffic and needs no API key. |

So a library that already has `Film.srt` next to `Film.mkv` needs no configuration at all: serving works with no acquisition settings present.

**Writable daily-driver (opt-in).** Explicit acquisition is enabled deliberately, per host, in the **Api local settings channel** (user secrets or an ignored local settings file) — never in a tracked file. Four things must be true before an explicit download can save into `Subs`:

1. `Subtitles:SaveEnabled` is `true`.
2. `Subtitles:PreferredLanguages` lists the language codes you accept, in priority order. Selection never leaves this list.
3. The `Subtitles:OpenSubtitles` acquisition settings are complete and valid: `ApiKey` (secret), `BaseUrl`, `UserAgent`, `DownloadAllowedHosts`, `MaxDownloadBytes`, and `RequestTimeout`.
4. The library the Api reads is writable by the Api process.

```powershell
# Api local settings channel: user secrets, never committed
dotnet user-secrets set "Subtitles:SaveEnabled" "true" --project src/LamuFlix.Api
dotnet user-secrets set "Subtitles:PreferredLanguages:0" "<primary language code>" --project src/LamuFlix.Api
dotnet user-secrets set "Subtitles:PreferredLanguages:1" "<fallback language code>" --project src/LamuFlix.Api
dotnet user-secrets set "Subtitles:OpenSubtitles:ApiKey" "<your provider API key>" --project src/LamuFlix.Api
dotnet user-secrets set "Subtitles:OpenSubtitles:BaseUrl" "<provider https base URL>" --project src/LamuFlix.Api
dotnet user-secrets set "Subtitles:OpenSubtitles:UserAgent" "<your-application>/<version>" --project src/LamuFlix.Api
dotnet user-secrets set "Subtitles:OpenSubtitles:DownloadAllowedHosts:0" "<allowed download host>" --project src/LamuFlix.Api
dotnet user-secrets set "Subtitles:OpenSubtitles:MaxDownloadBytes" "<byte ceiling you accept>" --project src/LamuFlix.Api
dotnet user-secrets set "Subtitles:OpenSubtitles:RequestTimeout" "<timeout, e.g. HH:MM:SS>" --project src/LamuFlix.Api
```

- **No guessed numeric defaults.** Every acquisition bound above is yours to state; the app ships no fallback for `MaxDownloadBytes` or `RequestTimeout`, and an incomplete or invalid set keeps acquisition off with a `409` instead of failing startup.
- **`BaseUrl` must be HTTPS** with no plaintext exception. `DownloadAllowedHosts` is an explicit allowlist: a download URL outside it, or any redirect, is refused without contacting the destination.
- **Writable library.** The daily-driver entrypoint runs the Api as a host process, so writeability is a property of `Library:RootPath` and the account running the Api — grant the Api process write permission on that folder. The daily-driver Compose file contains only Postgres and RabbitMQ and mounts no library; the read-only `:ro` bind mount belongs to the full Compose stack and is not the writable setup.
- **Secrets stay local.** Put the API key and any machine-specific path only in the Api local settings channel. Never commit credentials or absolute library paths to `docker/api.settings.example.json`, `.env.example`, or any other tracked file.
- **What a save looks like.** On success a language-tagged sidecar appears in the movie's `Subs` folder (`Film.mkv` → `Subs/Film.pt-BR.srt`, the names BS Player autodetects) and `POST /api/movies/{id}/subtitles/download` answers `201` with the created track and the provider quota. A colliding name is never overwritten.
- **The optional-provider health check** stays Healthy in both modes. It reports sanitized local metadata only (`ready` or `disabled_or_unconfigured`), makes no network or quota calls, and is not part of `/health/live`. A green health check therefore never proves the provider is reachable.

## Architecture decisions

All decisions live in `docs/adr/`:

- [ADR-0001](docs/adr/ADR-0001.md) — Ports and adapters with a feature-organised core
- [ADR-0002](docs/adr/ADR-0002.md) — Explicit handlers and decorators instead of MediatR
- [ADR-0003](docs/adr/ADR-0003.md) — PostgreSQL persistence with a single fresh migration
- [ADR-0004](docs/adr/ADR-0004.md) — Enrichment messaging topology: quorum queues, TTL retry queue, dead-letter queue
- [ADR-0005](docs/adr/ADR-0005.md) — Dual-write mitigation: sweeper now, transactional outbox as a stretch
- [ADR-0006](docs/adr/ADR-0006.md) — Failure categories separated from exception types
- [ADR-0007](docs/adr/ADR-0007.md) — Runtime OpenAPI contract with Development-only Scalar and fail-closed drift proof
- [ADR-0008](docs/adr/ADR-0008.md) — Polling for enrichment status in P1; SignalR deferred
- [ADR-0009](docs/adr/ADR-0009.md) — Typed movie query and sort
- [ADR-0010](docs/adr/ADR-0010.md) — TimeProvider, BannedSymbols, xUnit v3, and Testcontainers
- [0013](docs/adr/0013-src-tests-solution-layout.md) — Solution layout: src/ and tests/
- [0014](docs/adr/0014-core-movie-aggregate-separate-from-ef-entity.md) — Core Movie aggregate, separate from the EF entity
- [0015](docs/adr/0015-handler-pipeline-placement.md) — Handler pipeline: contracts in Core, decorators in Infrastructure
- [0016](docs/adr/0016-stryker-mtp-runner.md) — Mutation gate runs Stryker 5 on the Microsoft Testing Platform runner
- [0017](docs/adr/0017-enrichment-decisions-in-core-handlers.md) — Enrichment decisions in Core handlers; transport in the consumer
- [0018](docs/adr/0018-observability-composition-in-service-defaults.md) — Observability composition in ServiceDefaults
- [0019](docs/adr/0019-infrastructure-consumer-delivery-proof.md) — Infrastructure consumer delivery proof
- [0020](docs/adr/0020-request-correlated-import-enrichment-proof.md) — Request-correlated import enrichment proof
- [ADR-0025](docs/adr/ADR-0025-isolated-ollama-test.md) — Isolate the real-model Ollama test

Product direction is set by [`specs/PRODUCT.md`](specs/PRODUCT.md); shared vocabulary lives in [`CONTEXT.md`](CONTEXT.md).
