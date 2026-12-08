# Implementation Plan: Status page — every dependency with its cause and its fix

**Branch**: `feature/560-spec` (worktree `[historical-development-root]/LamuFlix.worktrees/feature-560-spec`) | **Date**: 2026-11-28 | **Spec**: `specs/DEV-560/spec.md`

**Input**: Grill-closed `brief.md` (Q1–Q12, §5.6 D1–D8, §5.7 D4-amended + D9–D19 + addendum); `CONCLUSIONS.md`; `ASSUMPTIONS.md`; Maestri notes `DEV-560`, `recon-DEV-560`; `specs/PRODUCT.md`; `.specify/memory/constitution.md` (cite only).

**Status**: Draft (Spec Kit Phase 2 step 6 plan-challenge fixes). Gate 1 and Build remain pending. Quill does not claim freeze. ADR number **0055** (claimed).

**Artifacts**: `spec.md`, `plan.md`, `tasks.md`, `research.md`, `data-model.md`, `contracts/status-api.md`, `quickstart.md`, `checklists/requirements.md`, `checklists/status.md`, `DRAFTING_RECEIPT.md`.

## Summary

Add a read-only Status surface (`GET /api/status`, `POST /api/status/live`, web `/status`) that reports every dependency with state, summary, and fix; keep `/health/*` unchanged; attach LocalPlay and missing-library-root reason codes to ProblemDetails; regenerate the OpenAPI → TypeScript contract chain. No new dependency, project, layer, or schema. ADR **0055** ships in the Spec Kit PR.

## Technical Context

**Language/Version**: .NET 10 (C#); React 19 / TypeScript / Vite (`web/`).

**Primary Dependencies**: Existing ASP.NET Core minimal APIs, registered `IHealthCheck` instances via `HealthCheckService` (by registration name), public `IProcessRunner` / `SystemProcessRunner` (`recon-DEV-560` visibility check), `System.IO.Abstractions` (`IFileSystem` / `MockFileSystem`), OpenSubtitles adapter (search/download only), Playwright e2e suite, WireMock / WebApplicationFactory harness. **No new NuGet or npm dependency** (`brief.md` Frozen scope; `PRODUCT.md` §5 item 1).

**Storage**: No schema change or migration. Metadata last results from existing `Movie.EnrichedAt` / `Movie.LastFailureCategory` via new read-only `IMovieRepository.GetEnrichmentResultSummaryAsync` returning Core record `EnrichmentResultSummary` (brief §5.7 D18 + addendum). Subtitle last results: process-local in-memory DI-singleton recorder in Api (`recon-DEV-560`: no persisted quota/outcome), hooked from `SubtitleEndpoints.cs`.

**Testing**: xUnit unit tests per check (`IFileSystem` / `MockFileSystem` for library folder); WireMock for live quota; WebApplicationFactory integration for LocalPlay reasons, library-root 409, `/health/ready` pin (both consumer configs), cheap no-outbound, secret-leak on GET+POST live, 200 for mixed states, and unreadable-root temp-dir case; Testcontainers for metadata aggregate; Vitest + RTL for web texts/sort/button; Playwright e2e for `/status`; Stryker ≥ 80% on changed backend.

**Target Platform**: Personal home-cluster / Compose loopback owner app.

**Project Type**: Vertical-slice .NET API + React SPA feature addition inside the existing solution.

**Performance Goals**: Live checks parallel with 5 s timeout each, single-flight (brief D12); cheap path makes no outside HTTP; each cheap check under a 2 s timeout (brief D11).

**Constraints**: Charter §2.3 items ruled in CONCLUSIONS (no owner checkbox). `Features:LocalPlay` gate unchanged; ffmpeg Process.Start only under Q6 via existing public `IProcessRunner` (no edit to `SystemProcessRunner.cs`; `CONCLUSIONS.md` L6); no secrets in responses; `/health/live` and `/health/ready` untouched; round caps per `brief.md` §3.

**Scale/Scope**: Size L; twelve status checks; two reason-code paths; one Status page; OpenAPI regeneration; ADR **0055**; PR-time screenshot.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

Gates checked against `.specify/memory/constitution.md` (worktree current). No structural owner checkbox (`CONCLUSIONS.md`). Aligns with `brief.md` §5.6 D1–D8 and §5.7 D4-amended + D9–D19 + addendum.

| Principle | Gate | Plan response |
|---|---|---|
| I (Ports and Adapters) | Named ports; ArchitectureTests | **PASS** — reuses registered health checks through `HealthCheckService` by registration name and the Infrastructure `IProcessRunner`; one read-only method added to the existing `IMovieRepository` port; `IStatusCheck` is non-port (D3); no new port, project or layer. |
| II (Explicit Handlers) | Handlers + AddHandler | **PASS** — status service is host diagnostics like the health checks (brief D6 / Q3), not a domain use case: no Core handler and no `AddHandler`; reason-code edits at existing throw sites; no new mediator/repository layer. |
| III–V | MovieQuery / mutators / ProblemDetails | **PASS** — no MovieQuery change; ProblemDetails `reason` extension follows ADR 0041 pattern for LocalPlay and library-root; `ProblemReason` SmartEnum written by `Name` via existing `WithReason`. |
| VI (Observability) | Safe diagnostics | **PASS** — no Prometheus/OTel changes (out of scope); status summaries are owner-facing, secret-free (brief D13). |
| VII (Configuration / LocalPlay / Process.Start) | Options; LocalPlay gated | **PASS** — checks read typed options only (brief D5); writability gated on `SubtitlesOptions.SaveEnabled`; LocalPlay execution stays behind the flag; Status LocalPlay reads config only; ffmpeg live check confined to Q6 fixed command line via existing public `IProcessRunner` (no `SystemProcessRunner.cs` edit; brief §5.7 addendum / `CONCLUSIONS.md` L6). |
| VIII (Ubiquitous Language) | CONTEXT.md | **PASS** — delivery PR edits `CONTEXT.md` to add *Status check*, *Cheap check*, *Live check* if absent (brief D2); vocabulary check on new UI copy, OpenAPI text, and ADR 0055 (`brief.md` §5.4). |
| IX (Test Pyramid) | Meaningful layers | **PASS** — unit + integration + web + e2e per closing bar; library folder unit-tested with `MockFileSystem` (brief D1); Testcontainers for metadata aggregate (brief D18); mutation ≥ 80% on changed backend. |

### Stack / workflow checks

| Check | Plan response |
|---|---|
| Static-analysis gates | Every new/edited `.cs` passes Roslyn, complexity ≤15 and refactor gate 6, InspectCode; no suppressions; `dotnet format --verify-no-changes`. |
| Web gates | Lint, typecheck, tests; OpenAPI→TS drift check; vocabulary check (UI + OpenAPI + ADR). |
| Mutation | Stryker ≥ 80% on changed backend; never lower threshold. |
| OpenAPI / contract chain | C# DTOs → regenerate `web/src/api/openapi.json` → generate `web/src/api/types.ts`; SmartEnum `StatusState` / `StatusKind` serialize by `Name` via Name-writing converters + string-enum schema transformers (brief §5.7 addendum D4 serialization); OpenAPI string enums for `state`/`kind` (Q2); Verify OpenAPI snapshot updated; web uses generated types only. |
| Health endpoints | `/health/live` and `/health/ready` registrations/tags unchanged; pin test required (both consumer configs); status checks reuse registrations via `HealthCheckService` only — no `*HealthCheck.cs` edits. |
| File system | Library folder check uses `IFileSystem`; unit tests use `MockFileSystem`; real temp dir only in integration for unreadable case (brief D1); write probe is the only cheap FS write (brief D14). |

### Complexity Tracking

No constitution violations requiring justification. Keep one class per check with early-return state selection so the refactor gate at 6 holds (`brief.md` §5.4).

## Approach

- **Backend — reason codes first** (`brief.md` §5.5.1; brief §5.7 D4-amended, D9, D17): add SmartEnum `ProblemReason` in `src/LamuFlix.Core/Pipeline/ProblemReason.cs` (Names `local_play_disabled`, `local_play_not_local`, `library_root_missing`); extend `FeatureDisabledException` to carry it; set at `DisabledMediaPlayerLauncher` and `PlayRequestBoundary`; write `reason.Name` through existing `WithReason` for LocalPlay 403s and map `LibraryRootMissingException` (in `src/LamuFlix.Core/Pipeline/`) → 409 `library_root_missing` in `GlobalExceptionHandler` (`MapAccessProblem` / `CreateForbiddenProblem`); 409 detail = fix key `Library:RootPath` plus at most the configured path — never stack or exception message (D17). `SubtitleProblemReasons` unchanged. Integration tests. Then declare `.ProducesProblem(...)` on `BulkImportEndpoints.cs` as needed (play route declared problem responses at `PlaybackEndpoints.cs:24-28` — `recon-DEV-560`; confirm `.ProducesProblem(403)` in T002 / add in T010 if absent), regenerate OpenAPI/`types.ts`, and update the Verify OpenAPI snapshot **before** web reason texts.
- **Backend — contracts and runner** (§5.5.2; brief D3–D6, D8, D10–D12; §5.7 addendum): Name-writing JSON converter(s) and string-enum schema transformer(s) for SmartEnum `StatusState` / `StatusKind` in `src/LamuFlix.Api/Status/`, registered by editing `HttpJsonConfiguration.cs` and `Program.cs` (follow `EnrichmentStatusJsonConverter` / `EnrichmentStatusSchemaTransformer`; do not touch those files; no new package). DTOs, runner, recorder, checks, and enums live in `src/LamuFlix.Api/Status/`; routes in `src/LamuFlix.Api/Endpoints/StatusEndpoints.cs`. Non-port `IStatusCheck` in the same file as the library folder check. Status service: cheap set under 2 s timeout each via injected `TimeProvider` (timed-out → `failing` naming the timeout, D11); live set in parallel with 5 s timeout and single-flight (D12); per-check exception → `failing`; summary/fix construction rule (D13); typed options only; `TimeProvider`. `/health/ready` pin test (green on arrival; both consumer configs) before any health-reuse work.
- **Backend — checks** (§5.5.3; brief D1/D5/D14–D16/D18; §5.7 addendum): subtitle in-memory last-result recorder (DI singleton, no statics, atomic immutable swap, `TimeProvider` timestamps; endpoint-hook limit — HTTP-initiated search/download only) + hook from `SubtitleEndpoints.cs` **before** cheap checks that read it; cheap then live. Library folder via `IFileSystem`; write probe only after configured + absolute + exists-as-directory + readable, file name `.lamuflix-status-probe-<guid>.tmp`, deleted in `finally` — the only cheap FS write (D14); writability gated on `SubtitlesOptions.SaveEnabled`. Postgres, RabbitMQ, outbox relay, enrichment/features consumers call `HealthCheckService.CheckHealthAsync(r => r.Name == "<name>", ct)`; Healthy/Degraded/Unhealthy → ok/warning/failing with own fixed copy; never echo `Description` / `Exception`; consumer off → `off` + flag key. No edit to `*HealthCheck.cs` (reuse by registration only). Metadata last result via `IMovieRepository.GetEnrichmentResultSummaryAsync` → `EnrichmentResultSummary` (D18). ffmpeg via existing public `IProcessRunner` under Q6; before launch confirm through `IFileSystem` that `Thumbnails:FfmpegPath` is an existing file — missing → `failing`, zero starts (D15). Confirm-only at pickup: `SystemProcessRunner.cs:135-140,229-236` still kills the tree; the file is not edited (`CONCLUSIONS.md` L6). OpenSubtitles live = last-result only (`recon-DEV-560`).
- **Backend — endpoints / DI** (§5.5.4): `src/LamuFlix.Api/Endpoints/StatusEndpoints.cs`; wire inside `MapApiEndpoints` in `ApiEndpoints.cs` (`recon-DEV-560`); DI in `Program.cs` (edit only); then status OpenAPI + `types.ts` regeneration (verify `state`/`kind` string enums) **before** Status-page web consumers. WebApplicationFactory proves no-outbound GET, secret-leak GET+POST live, and 200 for mixed states after endpoints exist.
- **Web** (§5.5.5): LocalPlay + bulk-import texts (depend on step-1 OpenAPI); Status page + nav; Playwright e2e; `CONTEXT.md` term add before vocabulary check.
- **ADR** (§5.5.6): Keel drafts ADR **0055** in the **Spec Kit PR** (before Gate 1 / T001).
- **Screenshot** (§5.5.7): PR-time on home cluster with real settings; owner may mask paths before attaching (D17).

### Files touched (authorized envelope)

Named by ticket / brief:

- `src/LamuFlix.Api/Endpoints/StatusEndpoints.cs` — new status routes; `ApiEndpoints.cs` map chain; `PlayRequestBoundary.cs`
- `src/LamuFlix.Api/ExceptionHandling/GlobalExceptionHandler.cs`
- `src/LamuFlix.Infrastructure/Playback/DisabledMediaPlayerLauncher.cs`
- `src/LamuFlix.Infrastructure/FileSystem/FileSystemLibraryFolderDiscovery.cs`
- `src/LamuFlix.Infrastructure/Adapters/*HealthCheck.cs` — **no edit needed** (reuse by registration name through `HealthCheckService` only; ticket line retained as reuse, not as an edit)
- `web/src/App.tsx`, new Status page under `web/src`, `web/src/features/movie-details/movieDetailsLaunch.ts`, `web/src/library/BulkImportDialog.tsx`
- `web/src/api/openapi.json`, `web/src/api/types.ts` (regenerated)
- `docs/adr/0055-*.md` — Keel ADR 0055 (Spec Kit PR)

Outside ticket list but required edits (care item 6 — edit, never rewrite/delete):

- `src/LamuFlix.Api/Program.cs` — DI wiring for status checks/runner/recorder; register `StatusState` / `StatusKind` schema transformers beside existing ones
- `src/LamuFlix.Api/HttpJsonConfiguration.cs` — register Name-writing JSON converter(s) for `StatusState` / `StatusKind` beside existing ones (edit only; do not touch `EnrichmentStatusJsonConverter`)
- `src/LamuFlix.Core/Pipeline/FeatureDisabledException.cs` — reason carrier (`ProblemReason`)
- `src/LamuFlix.Core/Pipeline/ProblemReason.cs` — **new** SmartEnum (Names `local_play_disabled`, `local_play_not_local`, `library_root_missing`)
- `src/LamuFlix.Core/Pipeline/LibraryRootMissingException.cs` — **new** (D9; not an Api type)
- `src/LamuFlix.Core/Pipeline/EnrichmentResultSummary.cs` — **new** Core record for metadata aggregate (D18)
- `src/LamuFlix.Core/Ports/IMovieRepository.cs` — **edit only**: add `GetEnrichmentResultSummaryAsync` (existing port; not a new port)
- `src/LamuFlix.Infrastructure/Persistence/EfMovieRepository.cs` — **edit only**: one aggregate query implementing that method
- `src/LamuFlix.Api/Endpoints/SubtitleEndpoints.cs` — observe search/download results for the Api in-memory last-result recorder (recorder lives in Api; Core must not reference Api — `recon-DEV-560`)
- `src/LamuFlix.Api/Endpoints/PlaybackEndpoints.cs` — maps `POST /movies/{id}/play` (`PlaybackEndpoints.cs:20`); declared problem responses at `:24-28` (`recon-DEV-560`). Confirm `.ProducesProblem(403)` at those lines in T002; if absent, adding it is an edit to this already-listed file in T010. `PlayRequestBoundary.cs` is the boundary class invoked from the play handler (`:54`), not the route mapper.
- `src/LamuFlix.Api/Endpoints/BulkImportEndpoints.cs` — add `.ProducesProblem(409)` (or equivalent) for `library_root_missing` when OpenAPI metadata must declare the new reason (`recon-DEV-560`; already declares 400/422 on `POST /movies/import/library`)
- `CONTEXT.md` — add *Status check*, *Cheap check*, *Live check* if absent (edit only; brief D2 / Principle VIII)
- New Api types under `src/LamuFlix.Api/Status/`: status check interfaces (non-port, co-located with library folder check), runner, DTOs, SmartEnum `StatusState` / `StatusKind`, Name-writing converters + string-enum schema transformers, subtitle last-result recorder (DI singleton)
- `src/LamuFlix.Api/Endpoints/StatusEndpoints.cs` — routes only
- Tests under `tests/` and `web/` / `web/e2e/` matching §5.3
- Verify OpenAPI snapshot updates with reason-code and status contract regenerations

Not edited: `src/LamuFlix.Infrastructure/Thumbnails/SystemProcessRunner.cs` (reuse only; tree-kill already present at `:135-140,229-236`; `CONCLUSIONS.md` L6). `IProcessRunner` / `SystemProcessRunner` are **public** (`recon-DEV-560` visibility check).

## Verification Approach

Matches `brief.md` Closing bar / Test strategy / Gate expectations / §5.6 / §5.7:

1. Unit: each check × reachable states with summary/fix; library folder via `MockFileSystem`; runner exception→`failing`; hung cheap check → response returns, that check `failing` (D11); Degraded/Unhealthy health registration with sentinel in Description → warning/failing without sentinel (D13 / health reuse); LocalPlay zero-launch; ffmpeg fake runner / path-is-file missing / Enabled=false; timeout stub; per live check sentinel-in-exception (D13); concurrent live POSTs → one run (D12); recorder concurrency (D16).
2. WebApplicationFactory: cheap no-outbound GET; secret-leak sentinel on GET and POST live (stubs); both endpoints 200 for mixed states; LocalPlay reasons; library_root_missing 409 (detail = key + at most path); `/health/ready` pin (both consumer configs); unreadable library root via real temp dir only.
3. Testcontainers: `GetEnrichmentResultSummaryAsync` for empty, enriched-only, mixed failures, category tie (D18).
4. Live quota: WireMock asserts no OMDb title and no OpenSubtitles download.
5. Web: LocalPlay texts + fallback; bulk-import missing-root copy; Status sort/states/button→POST.
6. E2E: open `/status`, see checks.
7. Gates: Roslyn, complexity 15 then 6, InspectCode, format, `dotnet test`, OpenAPI drift, Verify OpenAPI snapshot, vocabulary (UI + OpenAPI + ADR 0055), web lint/typecheck/test, mutation ≥ 80%.
8. PR: home-cluster screenshot (owner may mask paths); ADR 0055 already in Spec Kit PR.

## Project Structure

### Documentation (this feature)

```text
specs/DEV-560/
├── brief.md
├── CONCLUSIONS.md
├── ASSUMPTIONS.md
├── grill-questions.md
├── spec.md
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/
│   └── status-api.md
├── tasks.md
├── DRAFTING_RECEIPT.md
└── checklists/
    ├── requirements.md
    └── status.md
```

Private Spec Kit mirrors (when present): `C:\Users\lamun\AppData\Local\LamuFlix\artifacts\LamuFlix\DEV-560\plan.md` and `tasks.md` — canonical copies under `specs/DEV-560/` are authoritative; keep byte-identical.

### Source Code (authorized envelope)

```text
src/LamuFlix.Api/
├── Endpoints/          # StatusEndpoints.cs (routes only), PlayRequestBoundary,
│                       # PlaybackEndpoints (play route; :24-28 problem responses; confirm 403 in T002 / add in T010 if absent),
│                       # SubtitleEndpoints (recorder hook), BulkImportEndpoints (.ProducesProblem),
│                       # ApiEndpoints.cs (MapApiEndpoints wire)
├── ExceptionHandling/  # GlobalExceptionHandler reason mappings (WithReason + ProblemReason.Name)
├── Status/             # checks, runner, recorder, DTOs, StatusState/StatusKind SmartEnums,
│                       # Name-writing converters + string-enum schema transformers;
│                       # non-port IStatusCheck co-located with library folder check (no standalone
│                       # IStatusCheck.cs; no Core/Ports); recorder interface same-file rule;
│                       # no Core handler / no AddHandler
├── HttpJsonConfiguration.cs  # edit: register StatusState/StatusKind converters
└── Program.cs          # DI edit + schema transformer registration
src/LamuFlix.Core/
├── Pipeline/
│   ├── FeatureDisabledException.cs       # ProblemReason carrier
│   ├── ProblemReason.cs                  # new SmartEnum
│   ├── LibraryRootMissingException.cs    # new (D9)
│   └── EnrichmentResultSummary.cs        # new record (D18)
└── Ports/IMovieRepository.cs             # edit: GetEnrichmentResultSummaryAsync
src/LamuFlix.Infrastructure/
├── Playback/DisabledMediaPlayerLauncher.cs
├── FileSystem/FileSystemLibraryFolderDiscovery.cs
├── Persistence/EfMovieRepository.cs      # edit: one aggregate query
├── Adapters/*HealthCheck.cs              # no edit (reuse via HealthCheckService by name)
└── Thumbnails/IProcessRunner             # public; reuse for ffmpeg live (no SystemProcessRunner.cs edit)
web/src/
├── App.tsx
├── <Status page>
├── features/movie-details/movieDetailsLaunch.ts
├── library/BulkImportDialog.tsx
└── api/openapi.json + types.ts           # regenerated
web/e2e/                                  # Status e2e in existing suite
CONTEXT.md                                # edit: Status/Cheap/Live check terms
docs/adr/0055-*.md                        # Keel ADR 0055 (Spec Kit PR)
tests/                                    # unit + WebApplicationFactory + Testcontainers coverage
```

**Structure Decision**: Stay inside existing Api / Core / Infrastructure / web trees. No new solution project or top-level folder (`PRODUCT.md` §5 item 2). `Status/` under Api is a feature folder, not a new layer (brief D10). Status is host diagnostics (brief D6), not a domain use case.

## Phase 0 / Phase 1 Spec Kit outputs

- **research.md**: resolves brief §6.1 via `recon-DEV-560`; ADR 0055 claimed; endpoint recon for SubtitleEndpoints / BulkImportEndpoints.
- **data-model.md**: status envelope/check entities as SmartEnums (`StatusState`/`StatusKind`); `ProblemReason`; `EnrichmentResultSummary`; reason-code carriers (no DB schema).
- **contracts/status-api.md**: public status routes + ProblemDetails reason codes; cheap 2 s timeout; live single-flight; D13/D14/D17 rules.
- **quickstart.md**: verification / Done-when evidence path.
