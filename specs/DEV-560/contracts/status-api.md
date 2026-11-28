# Contract: Status API and related reason codes (DEV-560)

**Date**: 2026-11-28  
**Authority**: `brief.md` Q1–Q2, Q7–Q8, §5.6 D4/D7, §5.7 D4-amended + D9–D19 + addendum; `CONCLUSIONS.md`; ticket Wanted 1/6.  
**Chain**: C# DTOs → `web/src/api/openapi.json` → generated `web/src/api/types.ts` (web consumes generated types only).  
**Enumerations**: `state` / `kind` are SmartEnum `StatusState` / `StatusKind` in `src/LamuFlix.Api/Status/`, serialized by `Name` via Name-writing converters and shown as OpenAPI string enums (Q2; brief §5.7 D4-amended + addendum). LocalPlay/library-root reason codes are SmartEnum `ProblemReason` in `src/LamuFlix.Core/Pipeline/ProblemReason.cs`, written by `Name` via existing `WithReason`; `SubtitleProblemReasons` unchanged.

## GET `/api/status`

- **Purpose**: Cheap checks only (settings, files, in-process health via `HealthCheckService` by registration name, last known results).
- **Success**: **200** with `StatusResponse`, regardless of individual check states.
- **Side effects**: MUST NOT make outside HTTP calls. Each cheap check runs under a 2 s timeout on the injected `TimeProvider`; a timed-out check reports `failing` and names the timeout (brief D11). The only cheap filesystem write is the library folder write probe (when subtitle saving is on): only after configured, absolute, exists-as-directory and readable all pass; file name `.lamuflix-status-probe-<guid>.tmp`; deleted in `finally` (brief D14).
- **Secrets**: MUST NOT include secret values; keys as set/not set only. Covered by the sentinel secret-leak test (brief D7). Summary/fix construction follows brief D13 (never exception message, URL, response body, or health-check `Description`/`Exception`).

## POST `/api/status/live`

- **Purpose**: Owner-triggered live checks.
- **Success**: **200** with `StatusResponse`, regardless of individual check states.
- **Side effects**: May call outside services under Q5/Q6; MUST NOT perform OMDb title lookup or OpenSubtitles download; subtitle live is last-result only (no account/info endpoint — `recon-DEV-560`); ffmpeg may start only via existing public `IProcessRunner` with fixed `-version` after path-is-file check. Live runs are single-flight: a POST that arrives while a run is in flight awaits that run and returns its result; no TTL cache (brief D12).
- **Timeouts**: 5 s per live check, parallel; timed-out check → `failing` with timeout in summary.
- **Secrets**: MUST NOT include secret values; covered by the same sentinel secret-leak test with stubs (brief D7). Per live check: a stub that throws with a sentinel key/URL in the exception message must not appear in the response (brief D13).

## Response shape

```text
StatusResponse
  checkedAt: date-time
  checks: StatusCheck[]

StatusCheck
  name: string
  kind: "cheap" | "live"          # SmartEnum StatusKind → OpenAPI string enum (by Name)
  state: "ok" | "warning" | "failing" | "off"  # SmartEnum StatusState → OpenAPI string enum (by Name)
  summary: string
  fix: string
  lastResultAt?: date-time
```

DEV-547 / DEV-548 fields: omit unless Phase B pickup merges them; no placeholders.

## Unchanged health contracts

| Route | Behaviour |
|---|---|
| `GET /health/live` | Unchanged; `Predicate = _ => false`. |
| `GET /health/ready` | Unchanged Ready-tagged set; pin test: consumers on → `postgres`, `rabbitmq`, `outbox-relay`, `enrichment-consumer`, `features-consumer` (5); consumers off → `postgres`, `rabbitmq`, `outbox-relay` (3). |

## Related ProblemDetails reason codes (not status routes)

| HTTP | `reason` extension (`ProblemReason.Name`) | When | Endpoint metadata |
|---|---|---|---|
| 403 | `local_play_disabled` | LocalPlay off (`DisabledMediaPlayerLauncher`). | `PlaybackEndpoints.cs` `POST /movies/{id}/play` (declared problem responses at `:24-28`; confirm `.ProducesProblem(403)` in T002 / add in T010 if absent). |
| 403 | `local_play_not_local` | Origin/boundary refused (`PlayRequestBoundary`). | Same. |
| 409 | `library_root_missing` | Configured library root missing (`LibraryRootMissingException` in Core/Pipeline). Detail = fix key `Library:RootPath` plus at most the configured path; never stack or exception message (brief D17). | `BulkImportEndpoints.cs` `POST /movies/import/library` — add `.ProducesProblem(409)` as needed (`recon-DEV-560`). |

Reason extension name and pattern follow ADR 0041 (same as existing subtitle reasons; `SubtitleProblemReasons` unchanged). Step-1 OpenAPI regeneration (reason metadata + Verify snapshot) precedes web reason texts.

## Web consumption

- Status page: `GET /api/status` on load; `POST /api/status/live` on "Run live checks".
- `movieDetailsLaunch`: map 403 reasons to UI copy; reasonless 403 → disabled copy.
- `BulkImportDialog`: surface missing-root copy naming `Library:RootPath` (`ASSUMPTIONS.md`).
