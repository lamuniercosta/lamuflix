# Data Model: DEV-560 Status page

**Date**: 2026-11-28  
**Note**: No database schema or migration. Entities below are API/response and in-process carriers only (`brief.md` Q4; Frozen scope). Closed sets use SmartEnums, not C# `enum`s, and serialize by `Name` (brief §5.7 D4-amended + addendum).

## StatusResponse

| Field | Type | Rules |
|---|---|---|
| `checks` | `StatusCheck[]` | One entry per implemented check (Wanted-2 set). |
| `checkedAt` | timestamp | When this response was assembled (`TimeProvider`; brief D8). |

## StatusCheck

| Field | Type | Rules |
|---|---|---|
| `name` | string | Stable check name shown to the owner. |
| `kind` | SmartEnum `StatusKind` (`src/LamuFlix.Api/Status/`) | `cheap` or `live`; OpenAPI string enum; serialize by `Name` (brief D4-amended). |
| `state` | SmartEnum `StatusState` (`src/LamuFlix.Api/Status/`) | `ok`, `warning`, `failing`, or `off`; OpenAPI string enum; serialize by `Name` (brief D4-amended). |
| `summary` | string | One-line owner-facing cause; construction rule brief D13. |
| `fix` | string | Owner-facing fix naming setting key, command, or README section; construction rule brief D13. |
| `lastResultAt` | timestamp? | Optional; present when a last result time is known (`TimeProvider`). |

### Check inventory (Wanted-2 order)

1. library folder  
2. Postgres  
3. RabbitMQ  
4. outbox relay  
5. enrichment consumer  
6. features consumer  
7. OMDb  
8. TMDb  
9. Ollama  
10. subtitles  
11. ffmpeg  
12. LocalPlay  

### State transitions (logical)

- Configuration absent / feature off → `off` (fix names the flag or setting key).
- Configuration present, dependency healthy / last result good → `ok`.
- Degraded but usable → `warning`.
- Broken, timeout, or thrown check → `failing`.
- Cheap path never transitions via outside HTTP; live path may refresh live-capable checks under Q5/Q6.
- Health-check reuse mapping: Healthy → `ok`, Degraded → `warning`, Unhealthy → `failing` (own fixed copy; never echo Description/Exception).

## SubtitleLastResult (process-local)

| Field | Type | Rules |
|---|---|---|
| Outcome summary inputs | implementation-defined safe fields | Updated when Api search/download completes in `SubtitleEndpoints.cs`; never persists to DB in this ticket. DI singleton; no statics; atomic immutable swap; timestamps from `TimeProvider` (brief D16). Endpoint hook sees HTTP-initiated search/download only. |
| Timestamp | timestamp | Becomes `lastResultAt` when present. |

When empty: summary **"no result recorded yet"**; state follows configuration (`ok` if configured, `off` if not) — Q4 / `recon-DEV-560`.

Any recorder interface is a non-port interface defined in the same file as its primary implementation (brief D3).

## Metadata last result (existing Movie fields + aggregate)

| Source | Use |
|---|---|
| `Movie.EnrichedAt` | Contributes to `EnrichmentResultSummary.LatestEnrichedAt`. |
| `Movie.LastFailureCategory` | Contributes to `FailedCount` and `MostFrequentCategory`. |

Reported as the **metadata pipeline** result via new read-only method on the existing port:

`IMovieRepository.GetEnrichmentResultSummaryAsync(CancellationToken)` → Core record `EnrichmentResultSummary(DateTimeOffset? LatestEnrichedAt, int FailedCount, EnrichmentFailureCategory? MostFrequentCategory)`, implemented as one aggregate query in `EfMovieRepository` (brief §5.7 D18 + addendum). No new columns; no new port.

Rules for OMDb check and TMDb cheap part: `lastResultAt` = `LatestEnrichedAt`; `off` when the key is not set; no enriched movie and no failure → configuration state with "no result recorded yet"; `FailedCount` > 0 → `warning`, naming the count and the most frequent category with its existing fix wording; otherwise `ok`. Tested with Testcontainers (empty, enriched-only, mixed failures, category tie).

## ProblemReason (SmartEnum)

| Name | Throw / map site |
|---|---|
| `local_play_disabled` | `DisabledMediaPlayerLauncher` → 403 |
| `local_play_not_local` | `PlayRequestBoundary` → 403 |
| `library_root_missing` | `LibraryRootMissingException` → 409 |

File: `src/LamuFlix.Core/Pipeline/ProblemReason.cs`. Written by `Name` via existing `WithReason`. `SubtitleProblemReasons` unchanged (brief D4-amended). No schema.

## FeatureDisabledException reason

Carries `ProblemReason`. Emitted on 403 ProblemDetails via ADR 0041 `reason` extension (Q7; brief D4-amended). No schema.

## LibraryRootMissingException

Lives in `src/LamuFlix.Core/Pipeline/` (brief D9). Thrown by `FileSystemLibraryFolderDiscovery.RequireRootDirectory` when the configured root is missing. Maps to **409** with `ProblemReason.library_root_missing`. Detail = fix key `Library:RootPath` plus at most the configured path; never stack or exception message (brief D17). No schema.

## Out of model (unless Phase B pickup)

- DEV-547 version / commit fields  
- DEV-548 key-set name (`test` / `prod`)  

No placeholders when out of scope (`brief.md` §2).
