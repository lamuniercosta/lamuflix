# LamuFlix

[![CI](https://github.com/lamuniercosta/lamuflix/actions/workflows/ci.yml/badge.svg)](https://github.com/lamuniercosta/lamuflix/actions/workflows/ci.yml)

LamuFlix is a personal streaming and media library platform. It scans a local movie library, enriches each title with metadata from OMDb and TMDb, and serves browsing, watchlist, and playback through a React single-page application backed by a .NET API.

Release history: [CHANGELOG.md](CHANGELOG.md).

![LamuFlix dark-glass library with thumbnail grid and filters](docs/images/library.png)

Library view with synthetic sample data.

## Features

- Library browsing, watchlist, and optional local playback.
- Library recommendations on For You and Related.
- A separate read-only **Not in your library yet** section on For You that surfaces movies outside the library ranked from locally stored recommendation links. It appears only when eligible candidates exist; the library For You grid and Related remain library-only.

## Architecture

- [Modernization story and inline C4](docs/architecture/modernization.md)
- [C4 container view](docs/architecture/c4-container.md)
- [C4 component view](docs/architecture/c4-component.md)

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
- [Subtitles](docs/operations/subtitles.md)
- [Ollama embedding model](docs/operations/ollama-embeddings.md)
- [Shared service fakes and operator test modes](docs/operations/shared-service-fakes.md)
- [Operating a library-relative upgrade](docs/operations/library-relative-upgrade.md)
- [Verification & Building](docs/operations/verification.md)
- [Observability](docs/operations/observability.md)
- [Local .NET tools](docs/operations/local-dotnet-tools.md)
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
