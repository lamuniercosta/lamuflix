# Modernization (2018 → 2026)

The original stack was .NET Framework / .NET Core 2.1 with a WinForms worker, MySQL persistence, and server-rendered MVC. The modern stack is **.NET 10** with a headless enrichment consumer and stranded-movie sweeper in the API, PostgreSQL, a Minimal API, and a React SPA. Each row below names the decision record behind it.

| Before | After | Decided in |
|---|---|---|
| WinForms worker (`LamuFlix.Work`, .NET Framework 4.6.1) with a UI message loop | Headless .NET 10 enrichment consumer and stranded-movie sweeper hosted in the API, consuming from RabbitMQ with graceful shutdown | [ADR-0004](../adr/ADR-0004.md), [ADR-0021](../adr/0021-retire-legacy-web-and-worker-hosts.md) |
| MySQL via Pomelo, anemic models, MySQL-specific migrations, hard-coded connection string | PostgreSQL 16+ via Npgsql on EF Core 10, per-entity configurations, EF Core migrations in `src/LamuFlix.Infrastructure/Persistence/Migrations`, no data migration from MySQL | [ADR-0003](../adr/ADR-0003.md) |
| Reflection-based filtering and sorting (`DynamicQuery<T>`, `DynamicSort<T>`); unknown sort names threw, nullable titles sorted nulls first | Typed `MovieQuery` record with closed `MovieSort` / `SortDirection` SmartEnums, validated page ranges, `NULLS LAST` in both directions | [ADR-0009](../adr/ADR-0009.md) |
| `UseMvc` with an explicit `Microsoft.AspNetCore.App` metapackage and `IHostingEnvironment` | Minimal API on .NET 10 (`UseRouting`, `UseAuthorization`, endpoint routing, `AddControllersWithViews`) plus a React 19 / TypeScript / Vite SPA with a generated OpenAPI → TypeScript contract | [ADR-0007](../adr/ADR-0007.md) |
| Classic `task_queue` / `task_queue_dlq` with a connection per publish, no confirms, no retry delay | One `lamuflix.enrichment` exchange with three durable quorum queues (`enrichment.requested`, `enrichment.retry` with TTL, `enrichment.dead-letter`), publisher confirms with mandatory routing, and a sweeper for stranded work | [ADR-0004](../adr/ADR-0004.md), [ADR-0005](../adr/ADR-0005.md) |

Cross-cutting rules that hold across the whole modernization: explicit handlers with hand-wired decorators instead of MediatR ([ADR-0002](../adr/ADR-0002.md)), ports and adapters with a feature-organised core ([ADR-0001](../adr/ADR-0001.md)), caller-safe failure categories with raw errors kept in logs ([ADR-0006](../adr/ADR-0006.md)), `TimeProvider` for time with `DateTime.Now` failing the build, xUnit v3 only, and Testcontainers instead of mocked infrastructure ([ADR-0010](../adr/ADR-0010.md)).

## Architecture

C4 container view. The runtime is the Web SPA, the API with its enrichment consumer and sweeper, PostgreSQL, RabbitMQ, and the OMDb and TMDb providers.

```mermaid
C4Container
title LamuFlix - Container diagram (2026)
Person(user, "User", "Browses the library in a browser")
Container(spa, "Web SPA", "React 19, TypeScript, Vite", "Library browsing, import, details, watchlist")
Container(api, "API", "ASP.NET Core Minimal API, .NET 10", "Library, import, enrichment consumer and sweeper, watchlist, playback, facets")
ContainerDb(postgres, "PostgreSQL", "PostgreSQL 17, EF Core 10 + Npgsql", "Movies, people, genres, enrichment state")
Container(queue, "RabbitMQ", "RabbitMQ 4, quorum queues", "enrichment.requested, enrichment.retry, enrichment.dead-letter")
System_Ext(omdb, "OMDb", "External metadata provider")
System_Ext(tmdb, "TMDb", "External metadata and recommendation provider")
Rel(user, spa, "Uses")
Rel(spa, api, "HTTPS/JSON, /api")
Rel(api, postgres, "Reads and writes, EF Core")
Rel(api, queue, "Publishes EnrichmentRequested; consumes and acks; republishes retry and dead-letter")
Rel(api, omdb, "Metadata lookup on the import path")
Rel(api, tmdb, "Metadata and recommendation lookup")
```

How enrichment flows: the API persists a movie as `Pending` and publishes `EnrichmentRequested`. Its hosted consumer opens a scope per message, claims the movie (`TryClaimForEnrichmentAsync`), calls the metadata provider, and applies the result — or classifies the failure and follows the single Core retry policy (`Retry`, `RetryDelayed` through the TTL queue, `DeadLetter`). Both the claim lease and the retry delay keep a redelivered message from being refused and lost; a periodic sweeper hosted in the API re-enqueues stranded `Pending` movies ([ADR-0005](../adr/ADR-0005.md)). Trace context (`traceparent`, plus `tracestate` when present) propagates in message headers from publisher to consumer span.
