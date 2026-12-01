---
description: "Task list for DEV-560 Status page — every dependency with its cause and its fix"
---

# Tasks: Status page — every dependency with its cause and its fix

**Input**: Design documents from `specs/DEV-560/` — `spec.md`, `plan.md`, `research.md`, `data-model.md`, `contracts/status-api.md`, `quickstart.md`, grill-closed `brief.md` (Q1–Q12, §5.6 D1–D8, §5.7 D4-amended + D9–D19 + addendum), `CONCLUSIONS.md`, `ASSUMPTIONS.md`; Maestri notes `DEV-560`, `recon-DEV-560`; `specs/PRODUCT.md`.

**Status**: Draft (Spec Kit Phase 2 step 6 plan-challenge fixes). Gate 1 / Build remain pending. Quill does not claim freeze. ADR number **0055** (claimed).

**Tests**: Required per closing bar (`brief.md` §1 / §5.3 / §5.7). Include test tasks before implementation within each story where TDD applies. No new test framework. Mutation ≥ 80% on changed backend. Never lower harness thresholds.

**Format**: `- [ ] [ID] [P?] [Story?] Description with file path`. `[P]` = parallelisable once own prerequisites are complete (different files, no incomplete deps). Same-file edits are never `[P]`.

**Conventions**: Edit only the authorized envelope in `plan.md` / brief Files touched; STOP for cited Patron ruling before any other tracked file or §2.3 protected surface; STOP `needs recon` / `needs decision` if a required fact/decision is missing; no new NuGet/npm dependency; no schema/migration; no `/health/live` or `/health/ready` registration/tag changes; LocalPlay execution stays gated; ffmpeg only under Q6 via existing public `IProcessRunner` (no edit to `SystemProcessRunner.cs`); no secrets in responses; contract chain only. Otherwise-unassigned implementation tasks are owned by the generic Build lane. Named seats own Spec PR, pickup, gates, review, ADR, and ship per `task-pipeline`.

**Pipeline note**: Numbered `## Phase N:` headings below are **LOCAL `tasks.md` phase IDs** for `/implement` dispatch. They are **not** canonical `task-pipeline` phases.

**Spec-PR provenance**: Bernstein coordinates; Rigger prepares/opens the Spec Kit PR; only the user merges; Keel records Gate 1 merge receipt. No Build tasks (T002+) before Gate 1. Keel drafts ADR **0055** in the Spec Kit PR (before Gate 1). Quill does not write ADRs.

---

## Local phase dependency / execution order

```text
Phase 0   Spec-PR prep → T000 ADR 0055 (Keel) then T001 Gate 1 (Bernstein/Rigger; user merges; Keel receipt) — blocks T002+
Phase 1   T002–T003    (Wisp pickup recon facts; Keel /speckit-analyze drift) — blocks production edits
Phase 2   T004–T011    (US1 reason codes + OpenAPI reason metadata + web texts)
Phase 3   T012–T019    (US2 contracts, converters, recorder, aggregate test, cheap checks, health pin)
Phase 4   T020–T025    (US3 live checks, endpoints, OpenAPI status regen, WAF endpoint tests)
Phase 5   T026–T032    (US2/US3 web Status page, nav, e2e, CONTEXT.md, vocabulary)
Phase 6   T033–T035    (gates, mutation, PR screenshot)
```

Ordering per `brief.md` §5.5 (ADR in Spec PR per §5.5.6) and §5.7 plan-challenge rulings. No dependency cycle.

---

## Phase 0: ADR + Spec PR and Gate 1 merge record (blocks Phase 1+)

**Purpose**: Draft ADR 0055 into the Spec Kit PR, open that PR, then confirm ordinary owner Gate 1 merge before Build work.
**Checkpoint**: ADR 0055 present in the Spec Kit PR; Spec PR opened by Rigger under Bernstein coordination; verified user-merge receipt in `CONCLUSIONS.md`, or stop. No Build tasks before that receipt.

- [X] T000 [US4] **Keel**. Before T001 / Spec Kit PR open: Draft ADR **0055** under `docs/adr/` covering status checks and LocalPlay / library-root reason codes, extending ADR 0041 (Q12; FR-020; `brief.md` §5.5.6 — must be in the Spec Kit PR). Quill does not write ADRs.
- [X] T001 **Bernstein** coordinates and **Rigger** prepares/opens the DEV-560 Spec Kit PR (including ADR 0055 from T000) for ordinary owner Gate 1; only the user merges. After merge, **Keel** records the verified Gate 1 Spec Kit PR merge receipt for DEV-560 in `specs/DEV-560/CONCLUSIONS.md`. Receipt only. T002–T035 MUST NOT proceed without verified merge (`brief.md` Task ordering; no structural owner checkbox).

---

## Phase 1: Pickup recon (blocks production edits)

**Purpose**: Align artifacts to pickup `main`; record DEV-547/DEV-548 merge state for DTO fields; confirm recon facts still hold.
**Checkpoint**: Written pickup receipt; Keel drift analyze clear (or authorized amendments applied). Any authorized drift amendment is a separate follow-up before production edits.

- [X] T002 After T001: **Wisp** obtains Phase B pickup recon facts in the Build worktree: record whether DEV-547 and DEV-548 are merged (Q2 / Frozen scope — add version/commit or key-set fields only if merged; otherwise keep DTO without placeholders); confirm `recon-DEV-560` facts still hold (no persisted subtitle quota, public `IProcessRunner` / `SystemProcessRunner` present with `UseShellExecute=false` and redirected output, no OpenSubtitles account/info endpoint, `MapApiEndpoints` in `ApiEndpoints.cs`, subtitle recorder hook sites in `SubtitleEndpoints.cs`, bulk-import endpoint in `BulkImportEndpoints.cs`); confirm `PlaybackEndpoints.cs:24-28` declares `.ProducesProblem(403)` (if it does not, adding it is an edit to an already-listed file, done in T010). **Confirm-only** (do not edit): `src/LamuFlix.Infrastructure/Thumbnails/SystemProcessRunner.cs:134-149,238-245` still kills the process tree on timeout/cancellation; `SystemProcessRunner.cs` is **not** edited (`CONCLUSIONS.md` L6; brief §5.7 addendum). Visibility already confirmed public (`recon-DEV-560` visibility check) — no Patron visibility ruling needed. **Strictly read-only**.
- [X] T003 After T002: **Keel** runs `/speckit-analyze` against pickup `main` (drift check) and amends `tasks.md` if it drifted. Reanalyzes brief/spec/plan/tasks against pickup HEAD **read-only** except for authorized drift amendments to `tasks.md`. STOP `needs recon:` on missing facts; STOP for cited Patron ruling rather than expanding file/protected surface (`brief.md` §5.5).

**Pickup receipt**: Analyzed the tracked DEV-560 artifacts at `aa3bb4e7b2f89b56efcceda4fb3ef203f974f7ab` (pickup `origin/main`). Wisp T002 confirmed DEV-547 (`60f0944871594ec38a6e6d5c8e0aacbd148317f3`) and DEV-548 (`e755175d367fe7befb1377e18816c9d4e0b9080e`) are merged, so Q2 includes version/commit and the key-set name. T002 also confirmed existing play 403 metadata and process-tree kill at the path above. After the task amendments below, T004+ may proceed.

---

## Phase 2: User Story 1 - LocalPlay and library-root reason codes (Priority: P1) 🎯 MVP

**Goal**: 403/409 reason codes reach clients; OpenAPI metadata + web texts match.
**Independent Test**: Integration tests for both LocalPlay reasons and `library_root_missing`; Vitest/RTL for UI texts and fallback.

### Tests for User Story 1

- [ ] T004 [P] [US1] **Build lane**. After T003: Add failing integration tests for play 403 `local_play_disabled` and `local_play_not_local` under `tests/` (WebApplicationFactory harness) covering FR-014 / bar 5.
- [ ] T005 [P] [US1] **Build lane**. After T003: Add failing integration test for bulk import 409 `library_root_missing` (not 500) covering FR-015 / bar 6; assert detail holds fix key `Library:RootPath` and at most the configured path — never stack or exception message (brief D17).
- [ ] T006 [P] [US1] **Build lane**. After T003: Add failing Vitest/RTL tests in `web/src/features/movie-details/` (and bulk-import test location) for disabled copy, not-local copy (`Local playback is only available from this computer.`), reasonless fallback, and missing-root copy (`The library folder is missing. Set \`Library:RootPath\` to a folder that exists.`) (FR-017; `ASSUMPTIONS.md`).

### Implementation for User Story 1

- [ ] T007 [US1] **Build lane**. After T004: Add SmartEnum `ProblemReason` in `src/LamuFlix.Core/Pipeline/ProblemReason.cs` (Names `local_play_disabled`, `local_play_not_local`, `library_root_missing`); extend `src/LamuFlix.Core/Pipeline/FeatureDisabledException.cs` to carry it; set `local_play_disabled` in `src/LamuFlix.Infrastructure/Playback/DisabledMediaPlayerLauncher.cs` and `local_play_not_local` in `src/LamuFlix.Api/Endpoints/PlayRequestBoundary.cs` (Q7; brief §5.7 D4-amended). `SubtitleProblemReasons` unchanged. Written by `Name` via existing `WithReason` (T009).
- [ ] T008 [US1] **Build lane**. After T005: Add `LibraryRootMissingException` in `src/LamuFlix.Core/Pipeline/LibraryRootMissingException.cs` (brief D9 — not an Api type) and throw it from `src/LamuFlix.Infrastructure/FileSystem/FileSystemLibraryFolderDiscovery.cs` `RequireRootDirectory` when the root is missing (Q8). Reason is `ProblemReason.library_root_missing`.
- [ ] T009 [US1] **Build lane**. After T007–T008: Add the `reason` extension to the existing 403 for `local_play_disabled` and `local_play_not_local` by writing `ProblemReason.Name` through existing `WithReason`, and map `LibraryRootMissingException` to 409 with `reason: library_root_missing`, in `src/LamuFlix.Api/ExceptionHandling/GlobalExceptionHandler.cs` (`MapAccessProblem` / `CreateForbiddenProblem`, brief 5.1); 409 detail = fix key `Library:RootPath` plus at most the configured path — never stack or exception message (brief D17); make T004–T005 pass.
- [ ] T010 [US1] **Build lane**. After T009: Play route mapping is `src/LamuFlix.Api/Endpoints/PlaybackEndpoints.cs` (`POST /movies/{id}/play` at `:20`; declared problem responses at `:24-28` — `recon-DEV-560`). T002 confirmed `.ProducesProblem(403)` there, so skip the play-metadata edit. For bulk import, add `.ProducesProblem(409)` on `src/LamuFlix.Api/Endpoints/BulkImportEndpoints.cs` (`POST /movies/import/library`, which already declares 400/422) for `library_root_missing`. Regenerate `web/src/api/openapi.json` and `web/src/api/types.ts`, and update the Verify OpenAPI snapshot. Reason: web texts depend on step-1 OpenAPI (`brief.md` §5.5.4–5).
- [ ] T011 [US1] **Build lane**. After T006+T010: Update `web/src/features/movie-details/movieDetailsLaunch.ts` and `web/src/library/BulkImportDialog.tsx` for the reason-specific texts (FR-017); make T006 pass. Consume regenerated OpenAPI/types from T010 — do not hand-roll duplicate DTOs.

**Checkpoint**: Reason codes and UI texts green independently of Status page.

---

## Phase 3: User Story 2 - Cheap status contracts and checks (Priority: P1)

**Goal**: Cheap status contracts, SmartEnum OpenAPI wiring, recorder, metadata aggregate, and checks; `/health/ready` pin locked; no `*HealthCheck.cs` edits.
**Independent Test**: Per-check unit states; health pin (green on arrival); runner exception→failing; hung cheap timeout; health Description sentinel not echoed; LocalPlay zero-launch; Testcontainers aggregate.

### Tests for User Story 2

- [ ] T012 [P] [US2] **Build lane**. After T009: Add a **passing** `/health/ready` check-name pin test under `tests/` (bar 7 / FR-009) **before** any health-reuse work. Cover both consumer configurations: consumers on → 5 names (`postgres`, `rabbitmq`, `outbox-relay`, `enrichment-consumer`, `features-consumer`); consumers off → 3 names (`postgres`, `rabbitmq`, `outbox-relay`). Pin of unchanged behaviour is green on arrival. Do **not** edit `*HealthCheck.cs`.
- [ ] T013 [P] [US2] **Build lane**. After T009: Add failing unit-test skeletons under `tests/` for each cheap check’s reachable states (summary + fix) (bar 1); library folder via `IFileSystem` / `MockFileSystem` (brief D1); runner test where one check throws → response still 200, that check `failing`, others return; hung cheap check (exceeds 2 s) → response returns, that check `failing` naming the timeout (brief D11); Degraded and Unhealthy registrations whose `Description` holds a sentinel map to `warning` / `failing` without the sentinel in the response (brief D13 / §5.7 addendum health reuse); LocalPlay check unit test asserts **zero launch** (FR-014). Secret-leak and no-outbound endpoint claims are **not** unit skeletons here — they are WebApplicationFactory tests in T025.

### Implementation for User Story 2

- [ ] T014 [US2] **Build lane**. After T012–T013: Add Name-writing JSON converter(s) and string-enum schema transformer(s) for SmartEnum `StatusState` / `StatusKind` in `src/LamuFlix.Api/Status/`; register them by editing `src/LamuFlix.Api/HttpJsonConfiguration.cs` and `src/LamuFlix.Api/Program.cs`; follow `EnrichmentStatusJsonConverter` / `EnrichmentStatusSchemaTransformer` — do **not** touch those files; no new package (brief §5.7 addendum D4 serialization). T024 verifies the string enums in `openapi.json`.
- [ ] T015 [US2] **Build lane**. After T014: Add status DTOs and the status runner under `src/LamuFlix.Api/Status/` (feature folder; no new project) (Q2–Q3; §5.1; brief D3–D6, D10). Create the library folder check file in that folder, holding the non-port `IStatusCheck` interface and the library folder check class shell (empty/stub body); T018 fills in the check logic. No standalone `IStatusCheck.cs`; no `Core/Ports` file. Same rule for any recorder interface. `state` / `kind` are SmartEnum `StatusState` / `StatusKind` in `src/LamuFlix.Api/Status/` (brief D4-amended / D10). Checks read **typed options only** — no `IConfiguration` magic strings (brief D5). Runner: cheap set under 2 s timeout each via injected `TimeProvider` (timed-out → `failing` naming the timeout, D11); per-check exception → `failing`; summary/fix construction rule (D13); no secrets; `checkedAt` / timeouts use injected `TimeProvider` (brief D8). Host diagnostics (not a domain use case): no Core handler and no `AddHandler` (brief D6). Include the DEV-547 version and commit and the DEV-548 key-set name (`test` / `prod`) in the C# status response per Q2 and T002. Use the existing version and key-set sources from `recon-DEV-560`; do not expose provider key values or make outbound HTTP calls to populate these fields.
- [ ] T016 [US2] **Build lane**. After T015: Add Api in-memory subtitle last-result recorder as a **DI singleton** with no static state, thread-safe by atomic swap of an immutable record, timestamps from `TimeProvider` (brief D16); recorder interface in the same file as its primary implementation (brief D3). Hook it from `src/LamuFlix.Api/Endpoints/SubtitleEndpoints.cs` where search (`GET /movies/{id}/subtitles/search`) and download (`POST /movies/{id}/subtitles/download`) are observed (`recon-DEV-560`). Note the endpoint-hook limit: HTTP-initiated search/download only (brief D16). Add a concurrency test covering parallel search/download observations. Reason: the recorder lives in Api; Core handlers must not reference Api (Q4; `research.md` R1).
- [ ] T017 [US2] **Build lane**. After T016: Add Core record `EnrichmentResultSummary` and `GetEnrichmentResultSummaryAsync` on existing `src/LamuFlix.Core/Ports/IMovieRepository.cs`; implement as one aggregate query in `src/LamuFlix.Infrastructure/Persistence/EfMovieRepository.cs` (edit only; brief §5.7 D18 + addendum). Add Testcontainers tests for empty table, enriched-only, mixed failures, and category tie **before** T018’s metadata check work.
- [ ] T018 [US2] **Build lane**. After T017: Fill in the library folder check logic in the file T015 created (do not add a separate `IStatusCheck` file), then implement the remaining cheap checks in Wanted-2 order that apply under `src/LamuFlix.Api/Status/`: library folder via `IFileSystem` (Q9; brief D1) with write-probe guards (configured + absolute + exists-as-directory + readable first; `.lamuflix-status-probe-<guid>.tmp`; deleted in `finally` — the only cheap FS write, brief D14) and writability gated on `SubtitlesOptions.SaveEnabled` (brief D5); Postgres, RabbitMQ, outbox relay, enrichment/features consumers via `HealthCheckService.CheckHealthAsync(r => r.Name == "<name>", ct)` — Healthy/Degraded/Unhealthy → ok/warning/failing with own fixed copy; never echo `Description` / `Exception`; consumer off → `off` + flag key (brief §5.7 addendum); **no** `*HealthCheck.cs` edits; OMDb/TMDb last-result from `GetEnrichmentResultSummaryAsync` (Q4; D18); Ollama config presence as cheap; subtitles config + in-memory recorder empty/"no result recorded yet"; ffmpeg on/off + path only; LocalPlay config-only with **no launch** (Q7; FR-014). Typed options only.
- [ ] T019 [US2] **Build lane**. After T018: Make T013 pass for cheap unit coverage (including runner exception→failing, hung cheap timeout, Degraded/Unhealthy sentinel Description mapping, and LocalPlay zero-launch); keep check classes small (early returns) for refactor gate 6. (T012 health pin is already green — do not re-open it here.)

**Checkpoint**: Cheap checks and health pin proven; live not required yet.

---

## Phase 4: User Story 3 - Live checks, endpoints, OpenAPI (Priority: P1)

**Goal**: `POST /api/status/live` under Q5/Q6 with single-flight; wire endpoints; regenerate status contract; prove endpoint bars via WebApplicationFactory.
**Independent Test**: Live quota WireMock; single-flight; timeout; sentinel-in-exception; ffmpeg path-is-file + fake runner; WAF no-outbound / secret-leak / 200 mixed; OpenAPI drift green.

### Tests for User Story 3

- [ ] T020 [P] [US3] **Build lane**. After T019: Add failing live-quota WireMock test (no OMDb title, no OpenSubtitles download; TMDb/Ollama stubs as needed) and timeout test under `tests/` (bar 4 / FR-006–FR-007). Add single-flight test: two concurrent POSTs → one run (stub call count 1), both 200 with the same result (brief D12). Add per-live-check sentinel-in-exception tests: stub throws with sentinel key/URL in the exception message; response must not contain it (brief D13).
- [ ] T021 [P] [US3] **Build lane**. After T019: Add failing ffmpeg live tests with fake `IProcessRunner` / path-is-file missing through `IFileSystem` → `failing` with zero starts / `Thumbnails:Enabled=false` zero starts under `tests/` (Q6; brief D15). Tree-kill covered through the fake runner only (no ffmpeg on CI).

### Implementation for User Story 3

- [ ] T022 [US3] **Build lane**. After T020–T021: Implement live parts under `src/LamuFlix.Api/Status/` — TMDb non-title configuration call; Ollama reachability + one embed; Postgres/RabbitMQ via `HealthCheckService` by registration name; subtitle live = last-result only (no new OpenSubtitles HTTP — `research.md` R3); ffmpeg via existing public `IProcessRunner` with Q6 constraints (`research.md` R2) and path-is-file check through `IFileSystem` before launch (missing → `failing`, zero starts, D15); parallel 5 s timeouts with linked disposed `CancellationTokenSource` (brief D8); single-flight live runs (brief D12); summary construction rule (D13). Make T020–T021 pass. Do not edit `SystemProcessRunner.cs`.
- [ ] T023 [US3] **Build lane**. After T022: Add `src/LamuFlix.Api/Endpoints/StatusEndpoints.cs`; map `GET /api/status` and `POST /api/status/live` inside `src/LamuFlix.Api/Endpoints/ApiEndpoints.cs`; register DI in `src/LamuFlix.Api/Program.cs` (edit only) (`research.md` R4; FR-001–FR-002; brief D10). Checks/runner/recorder/DTOs stay in `src/LamuFlix.Api/Status/`.
- [ ] T024 [US3] **Build lane**. After T023: Regenerate `web/src/api/openapi.json` and generate `web/src/api/types.ts`; verify OpenAPI shows `state` and `kind` as string enums (Q2; brief D4-amended / T014 wiring); update the Verify OpenAPI snapshot; ensure web will consume generated types only (FR-018). Verify that the Q2 version, commit, and key-set name from T015 appear in the generated contract.
- [ ] T025 [US3] **Build lane**. After T023–T024: Add and make pass WebApplicationFactory integration tests for (1) cheap no-outbound on `GET /api/status` (bar 3), (2) secret-leak sentinel on **both** `GET /api/status` and `POST /api/status/live` with stubs (bar 2; brief D7), (3) both endpoints return **200** for mixed check states, and (4) both responses carry the Q2 version/commit and the expected DEV-548 key-set name. Complete any remaining per-check state unit tests for live-capable checks (bar 1), including D13 sentinel-in-exception coverage. Library unreadable case uses a real temp dir only in an integration test (brief D1).

**Checkpoint**: Status API complete and contracted; endpoint bars proven; web types ready.

---

## Phase 5: User Stories 2–3 web - Status page, nav, e2e (Priority: P1)

**Goal**: `/status` UI with sort, live button, CONTEXT.md terms, and Playwright coverage.
**Independent Test**: Vitest/RTL sort/states/button; Playwright lists checks; vocabulary check.

### Tests

- [ ] T026 [P] [US2] **Build lane**. After T024: Add failing Vitest/RTL tests for Status page sort (failing → warning → off → ok, Wanted-2 within state), state rendering, "Run live checks" calling POST, and display of the Q2 version/commit and key-set name from the generated contract (`web/src/`).
- [ ] T027 [P] [US2] **Build lane**. After T024: Add failing Playwright e2e under `web/e2e/` that opens `/status` and asserts checks are listed (bar 8 / SMOKE-001).

### Implementation

- [ ] T028 [US2] **Build lane**. After T026: Add Status page under `web/src/` using generated types, displaying the Q2 version/commit and key-set name; wire route `/status` and nav label "Status" in `web/src/App.tsx` (and navigation helpers if required by existing routing patterns) (Q11; FR-016).
- [ ] T029 [US3] **Build lane**. After T028: Implement "Run live checks" button → `POST /api/status/live` and render live updates (FR-002 / FR-016); make T026 pass.
- [ ] T030 [US2] **Build lane**. After T027–T029: Make Playwright e2e pass (T027).
- [ ] T031 [US2] **Build lane**. After T028 and **before** T032: Edit `CONTEXT.md` (edit only; add if absent) to add domain terms *Status check*, *Cheap check*, and *Live check* (Principle VIII; brief D2). Do not rewrite the file.
- [ ] T032 [P] [US2] **Build lane**. After T031: Run `npm run check:vocabulary` in `web/` against new UI copy, OpenAPI text, **and ADR 0055**; fix only authorized copy if the check fails (`brief.md` §5.4).

**Checkpoint**: Status page visible, vocabulary green, and e2e green.

---

## Phase 6: Gates and PR evidence (Priority: P2)

**Goal**: Gates, mutation, home-cluster screenshot. (ADR 0055 already in Spec Kit PR via T000.)
**Independent Test**: Gate scripts green; mutation ≥ 80%; screenshot on delivery PR.

- [ ] T033 **Build lane** / **Gauge**. After T032: Run Roslyn, cyclomatic (15 then `-Threshold 6`), InspectCode on all new/edited `.cs`; `dotnet format --verify-no-changes`; `dotnet test`; OpenAPI drift; Verify OpenAPI snapshot; web lint/typecheck/test (`brief.md` §5.4).
- [ ] T034 **Build lane** / **Gauge**. After T033: Run mutation (`scripts/run-mutation.ps1`) and ensure ≥ 80% on changed backend; fix tests, never the threshold (bar 10).
- [ ] T035 [US4] **PR-time** (Conductor / owner): Attach home-cluster Status screenshot with real settings to the delivery PR (bar 9; Q12). Owner may mask paths before attaching; secret values never render by design (brief D17). Not a CI gate.

**Checkpoint**: Closing bar evidence complete for merge review.

---

## Dependencies & Execution Order

### Phase Dependencies

- **Phase 0**: ADR 0055 then Gate 1 — blocks all Build.
- **Phase 1**: Blocks production edits (Wisp facts; Keel drift analyze).
- **Phase 2 (US1)**: Independent of Status API; first Build slice; OpenAPI reason metadata before web texts.
- **Phase 3 (US2 cheap)**: After reason-code backend (T009); converters (T014) before DTOs/runner (T015); health pin before health-reuse work; recorder (T016) and aggregate Testcontainers (T017) before cheap checks (T018); no `*HealthCheck.cs` edits.
- **Phase 4 (US3 live + OpenAPI + WAF)**: After cheap contracts/runner; endpoint integration bars after T023.
- **Phase 5 (web/e2e/CONTEXT)**: After OpenAPI/`types.ts` regeneration; CONTEXT.md before vocabulary.
- **Phase 6**: After implementation; screenshot is PR-time.

### User Story Dependencies

- **US1**: After Phase 1 only.
- **US2**: After Phase 1; OpenAPI consumers after T024; CONTEXT before vocab.
- **US3**: After cheap runner (T015+); web live button after T024; WAF endpoint tests after T023.
- **US4**: ADR 0055 in Spec Kit PR (T000) before Gate 1; screenshot at delivery PR.

### Parallel Opportunities

- T004–T006 after T003.
- T012–T013 after T009 (not after T011).
- T020–T021 after T019.
- T026–T027 after T024.
- T000 (Keel ADR 0055) before Spec Kit PR open — not parallel with Build.

---

## Implementation Strategy

### MVP First (User Story 1)

1. ADR 0055 + Gate 1 + pickup  
2. Reason codes + OpenAPI metadata + UI texts  
3. **STOP and VALIDATE** US1 independently  

### Incremental Delivery

1. US1 reason codes → demo clearer LocalPlay / import errors  
2. US2 cheap Status API + page → owner sees dependencies  
3. US3 live checks → deeper diagnosis without metered quota  
4. Gates + screenshot → merge evidence (ADR already in Spec PR)  

### Notes

- `[P]` only across different files with no incomplete deps.  
- Never rewrite/delete files outside the authorized envelope.  
- Phase B Q2 is resolved by the pickup receipt above. The DTO, OpenAPI, and Status page tasks include the approved fields.
- Quill drafting round cap: at most 3 Keel fix-list rounds after analyze; 4th → Bernstein `blocked` (`brief.md` §3). Plan-challenge fix round is separate (this file).
