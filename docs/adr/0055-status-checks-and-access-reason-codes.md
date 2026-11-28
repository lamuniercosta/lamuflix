---
status: proposed
---

# Owner status checks beside the health endpoints, with LocalPlay and library-root reason codes

**Ticket** DEV-560 · **Proposed** in the Spec Kit PR · **Extends** [ADR 0041](0041-explicit-subtitle-acquisition.md) (ProblemDetails `reason` extension)

## Context

When a dependency is unset or down, the owner sees a failed action with no cause and no fix: `/health/ready` reports only the Ready-tagged infrastructure set for the orchestrator, LocalPlay refusals return a bare 403, and bulk import with a missing library root fails as a 500. DEV-560 asks for one read-only Status page that lists every dependency with its state, a plain summary and the fix (a setting key, a command or a README section), without leaking secrets, spending metered provider quota, or changing the probes the cluster depends on.

Constraints that shape the decision: `/health/live` and `/health/ready` must not change (registrations, tags, `Predicate = _ => false` on live); no new dependency, project, layer or schema (`specs/PRODUCT.md` §5); `Features:LocalPlay` gating and `Process.Start` stay under the constitution's Principle VII; the OpenSubtitles adapter exposes only search and download paths, and no subtitle quota or outcome data is persisted (`recon-DEV-560` lines 4 and 6); an `IProcessRunner` / `SystemProcessRunner` with `UseShellExecute=false` and redirected output already exists for ffmpeg (`recon-DEV-560` line 5).

## Decision

### 1. A separate status-check list, not a widened health-check set

Add a status surface in `LamuFlix.Api` built on a separate `IStatusCheck` list. Each check returns name, kind, state, summary, fix and an optional `lastResultAt`, and reuses the registered health checks where one fits (Postgres, RabbitMQ, outbox relay, enrichment and features consumers) through the framework `HealthCheckService`, filtered by registration name, because the health-check classes are internal to Infrastructure. Healthy, Degraded and Unhealthy map to `ok`, `warning` and `failing` with the status check's own summary and fix; the health check's description and exception are not echoed. The health-check registrations, tags and the Ready set are untouched, and a test pins `/health/ready` to `postgres`, `rabbitmq`, `outbox-relay`, plus `enrichment-consumer` and `features-consumer` when those consumers are on.

`IStatusCheck` is not a port: it has no Core contract and no adapter, so it is defined in the same file as its first implementation (the library folder check), not in `Core/Ports/`, and Principle I's closed port list does not change. The status service is host diagnostics in the same family as the health checks, not a domain use case, so it gets no Core command, handler or `AddHandler` (Principle II). Checks, runner, recorder, DTOs and `StatusState` / `StatusKind` live in `src/LamuFlix.Api/Status/`, a feature folder inside the existing project, not a layer; the routes live in `src/LamuFlix.Api/Endpoints/StatusEndpoints.cs`.

Twelve checks, in this order: library folder, Postgres, RabbitMQ, outbox relay, enrichment consumer, features consumer, OMDb, TMDb, Ollama, subtitles, ffmpeg, LocalPlay.

### 2. Two routes split by cost

- `GET /api/status` runs **cheap checks** only: typed options, file-system probes, in-process health results and last recorded results. It makes no outside HTTP call. Each cheap check runs under a 2 s timeout on the injected `TimeProvider`, and a timed-out check reports `failing`. Its only filesystem write is the library folder write probe (when subtitle saving is on): it runs only after the root is configured, absolute, an existing directory and readable, uses a `.lamuflix-status-probe-<guid>.tmp` name and is deleted in `finally`.
- `POST /api/status/live` runs **live checks**, started by the owner, in parallel, each with a 5 s timeout through a linked, disposed `CancellationTokenSource` on the injected `TimeProvider`. A timeout reports `failing` and names the timeout. Live runs are single-flight: a POST that arrives during a run awaits that run and returns its result, so a burst of requests spends one run.

Both return 200 with `StatusResponse { checks, checkedAt }` whatever the check states are. A check that throws reports `failing` and does not fail the response. `state` (`ok`, `warning`, `failing`, `off`) and `kind` (`cheap`, `live`) are Enumerations serialized by name and shown as string enums in OpenAPI, following the existing `EnrichmentStatus` pattern: a JSON converter that writes `Name` and an OpenAPI schema transformer, registered beside the existing ones. No new package is added. The DTOs flow C# → `web/src/api/openapi.json` → generated `web/src/api/types.ts`.

### 3. No secrets and no metered quota

- Checks read typed options records only. A key is reported as set or not set, never its value. Summary and fix text are built only from fixed copy, set/not-set flags, config key names, configured paths, mapped failure categories and the timeout length, never from an exception message, URL, response body or command output (except the first line of `ffmpeg -version`). A sentinel test covers both routes, because a provider error can echo a request URL that carries a key.
- OMDb: no live call. Its result is the metadata pipeline result from the persisted `Movie.EnrichedAt` / `Movie.LastFailureCategory`, with no schema change, read through one new read-only aggregate method on the existing `IMovieRepository` port (no new port): `lastResultAt` is the latest `EnrichedAt`, and movies with a failure category make the check `warning`, naming the count and the most frequent category's fix.
- TMDb: one configuration call that is not a title lookup.
- OpenSubtitles: never a download, and no live call, because the adapter has no account or info endpoint. Its result comes from a process-local, in-memory last-result recorder in the Api, fed by the search and download endpoints in `SubtitleEndpoints.cs`. The recorder is a DI singleton with no static state, updated by atomic swap and timed by `TimeProvider`. It resets on restart, and the summary then says no result is recorded yet. It sees only search and download started through those endpoints.
- Ollama: reachability plus one embed call on the configured model.

### 4. ffmpeg runs only under fixed rules (`Process.Start`)

The ffmpeg check is live only and reuses the existing `IProcessRunner`. The executable comes only from `Thumbnails:FfmpegPath`, which must be an existing file (otherwise `failing`, no start), with the single fixed argument `-version`, `UseShellExecute=false`, no shell and no request input. Output is redirected, and the summary uses at most its first line. A 5 s timeout kills the process tree, which `SystemProcessRunner` already does on timeout or cancellation; the runner is reused unchanged. With `Thumbnails:Enabled=false` the check is `off` and no process starts. The cheap part reports only on/off and the configured path.

### 5. LocalPlay is read, never exercised

The Status LocalPlay check reads configuration only and never calls the launcher. The LocalPlay gate and its 403 stay unchanged. `FeatureDisabledException` gains a reason, set at its two throw sites: `local_play_disabled` from `DisabledMediaPlayerLauncher` and `local_play_not_local` from `PlayRequestBoundary`.

### 6. Reason codes on ProblemDetails, following ADR 0041

`GlobalExceptionHandler` remains the single mapping point and writes each reason as the ADR 0041 ProblemDetails `reason` extension:

| HTTP | `reason` | Source |
|---|---|---|
| 403 | `local_play_disabled` | `DisabledMediaPlayerLauncher` |
| 403 | `local_play_not_local` | `PlayRequestBoundary` |
| 409 | `library_root_missing` | `LibraryRootMissingException` from `FileSystemLibraryFolderDiscovery.RequireRootDirectory` |

`library_root_missing` maps to 409 Conflict, following ADR 0041's `provider_not_configured` precedent for a server-side configuration fault the owner must fix. The detail names the fix key `Library:RootPath`. Reason codes are one SmartEnum, `ProblemReason`, in `LamuFlix.Core/Pipeline` (Core, because `FeatureDisabledException` carries it and Infrastructure and Api set or map it); `GlobalExceptionHandler` writes its `Name` through the existing string `reason` writer, and the ADR 0041 subtitle reason constants stay unchanged. `LibraryRootMissingException` also lives in `LamuFlix.Core/Pipeline`. The 409 detail holds the fix key and at most the configured path, never a stack trace or exception message. The play and bulk-import routes declare the matching problem responses, so the codes reach OpenAPI and the generated types. The web maps each reason to its own text, and a 403 without a reason falls back to the disabled text.

## Consequences

- The owner gets cause and fix in one place, and the play and bulk-import failures name their cause instead of a bare 403 or a 500.
- Orchestrator probes are unaffected, and the pin test makes any drift visible.
- Each check is a small class with early-return state selection, so the refactor complexity gate at 6 holds. Each check is unit-tested per state through `IFileSystem` / `MockFileSystem`, fake process runners and WireMock stubs, with no dependency on ffmpeg on the CI agent.
- The subtitle last result is per process and is lost on restart, and subtitle activity not started through `SubtitleEndpoints.cs` is not observed. This is accepted instead of a schema change.
- Responses name configured paths and tell the two LocalPlay refusals apart. The basis is the loopback-only owner app (sign-in is out of scope); values of secrets never appear.
- Live checks spend one TMDb configuration call and one Ollama embed call per owner request. They do not spend OMDb or OpenSubtitles download quota.
- *Status check*, *Cheap check* and *Live check* are added to `CONTEXT.md` in the delivery PR (Principle VIII).

## Rejected options

- **Reuse or retag the health checks for the page.** Rejected because it would change `/health/ready` or its tags, and the health contract has no fix line or `off` state.
- **One route with a `live` query flag.** Rejected because the cheap path must be provably free of outside calls, and separate verbs keep a cached or crawled GET from starting live calls.
- **Persisting provider results.** Rejected because it needs a schema change beyond the ticket. Existing `Movie` columns cover metadata, and an in-memory recorder covers subtitles.
- **A subtitle live call.** Rejected because no non-download endpoint exists in the adapter, and a download spends paid quota.
- **A Core port or handler for status.** Rejected because status is host diagnostics, and a port would widen Principle I's closed list without a boundary to abstract. The one persisted read the page needs is a method on the existing `IMovieRepository` port.
- **Making the health-check classes public or adding `InternalsVisibleTo`.** Rejected because `HealthCheckService` already runs the registered instances by name.
- **500 for a missing library root, or 422.** Rejected: 500 hides an owner-fixable configuration fault, and 422 describes request content, which is not the cause here.

Basis: DEV-560 grill Q1–Q12 and plan decisions D1–D8 in [brief.md](../../specs/DEV-560/brief.md) and [CONCLUSIONS.md](../../specs/DEV-560/CONCLUSIONS.md), [spec.md](../../specs/DEV-560/spec.md), [plan.md](../../specs/DEV-560/plan.md), [contracts/status-api.md](../../specs/DEV-560/contracts/status-api.md), note `recon-DEV-560`, and the [constitution](../../.specify/memory/constitution.md). This ADR records the architecture only. Gate 1, implementation and the home-cluster screenshot remain separate.
