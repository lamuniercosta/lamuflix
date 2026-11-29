---
description: "Task list for DEV-575 progressive HLS audio conversion"
---

# Tasks: Progressive HLS audio conversion for AC3/E-AC3/DTS

**Input**: Design documents from `specs/DEV-575/` — `spec.md`, `plan.md`, grill-closed `brief.md` (Q1–Q11; Analyze amendments D1–D7), `CONCLUSIONS.md`, `ASSUMPTIONS.md`; Maestri notes `DEV-575`, `recon-DEV-575` (R1–R7); `specs/PRODUCT.md`.

**Status**: Planning baseline frozen. Gate 1 / T000 remains **pending**. Proof and Build begin only after the verified Gate 1 merge receipt. Production HLS code begins only after proof task (T002) P1–P5 pass (Q11).

**Alias**: brief/CONCLUSIONS "T001 proof" = tasks.md T002.

**Tests**: Required (`brief.md` Test strategy; FR-014; AC12–AC13; Q10; brief C9). Follow implement test-first where unit/integration apply. Use existing unit, integration, Vitest, and `web/e2e` projects. Stack: xUnit v3, NSubstitute (not Moq), Shouldly, AutoFixture/Faker.Net, `Theory`+`MemberData`, `Method_Condition_Expected` naming, AAA headers, no `.Result`/`.Wait()`. Segment-store and sidecar tests use a real temp directory or `MockFileSystem`, following the existing `tests/LamuFlix.UnitTests/Streaming/` convention. Generate Q10 AC3 fixture via an executable helper (R4; C9). Mutation-safe EBML/scheduler initialization; invariant numeric formatting with a non-invariant-culture test. No new test framework/dependency beyond approved `hls.js` (FakeTimeProvider support confirmed at T001 or routed to Patron).

**Format**: `- [ ] [ID] [P?] [Story?] Description with file path`. `[P]` = parallelisable once own prerequisites are complete (different files, no incomplete deps). Same-file edits are never `[P]`. Shared gate/evidence/review work is never `[P]` and is **not** Anvil-dispatched.

**Conventions**: Edit only the authorized envelope in `plan.md` / brief Plan decisions; STOP for cited Patron ruling before any other tracked file or §2.3 protected surface; STOP `needs recon` / `needs decision` if a required fact/decision is missing; no new NuGet; LocalPlay untouched; never lower harness thresholds. R2 is closed (informational). R6 and R7 no longer block plan freeze. **`pending recon`**: R6 home-cluster e2e targeting mechanism; R7 AC3/DTS/AAC library IDs — T001 pickup must resolve them before the AC12 Playwright spec (T021) targets the cluster or the R7 movies (STOP `needs recon` otherwise). Otherwise-unassigned **local Build** implementation tasks are owned by the generic Build lane (Anvil). Named seats own Spec PR, pickup, proof coordination, ADR (Keel), Cog refactor, Gauge gates, review, and ship per `task-pipeline`.

**Pipeline note**: Numbered `## Phase N:` headings below are **LOCAL `tasks.md` phase IDs** for `/implement` Build dispatch only. They are **not** canonical `task-pipeline` phases. Under task-pipeline Phase 3 step 2, Anvil receives **one local phase per ask, in order**. Do **not** bundle Gauge or review into an Anvil phase.

**Spec-PR provenance**: After Keel freeze receipt (PLAN FROZEN) and Patron `gate1: provisional`, Bernstein coordinates and Rigger opens the Spec Kit PR (`specs/**` only). Only the user merges (completes Gate 1). Keel records Gate 1 merge receipt. No Build/proof production tasks (T001+) before Gate 1.

---

## Local phase dependency / execution order

```text
Phase 0   Spec-PR prep → T000   (Bernstein/Rigger open; user merges; Keel Gate 1) — blocks T001+
Phase 1   T001, T019    (Wisp pickup + Keel ADR before T002; Keel reanalysis) — blocks production edits / proof
Phase 2   T002          (US6 proof task P1–P5 on movie 959; brief "T001 proof" = T002) — blocks production HLS code
Phase 3   T003 → T008   (US1/US2 foundation: keyframe source ∥ playlist; store; scheduler)
Phase 4   T009 → T011   (US1/US3/US5 routes + contracts + OpenAPI + types.ts)
Phase 5   T020, T012 → T014   (CONTEXT.md terms; US3/US4/US5 web player + Vitest)
Phase 6   T015 → T016   (US6 remove whole-file path + settings keys)
Phase 7   T017 → T021 → T018   (AC13 integration; AC12 Playwright; deployment check)
—— local Build ends ——
Downstream (not Anvil): Cog /refactor → Gauge → Size L axes → Keel findings → Phase 5 rebase
  → post-build acceptance Compose + cluster (AC1–AC12; SMOKE-001–004; acceptance runs T021 AC12 spec;
     R6/R7 cleared by pickup before cluster/R7 targeting)
```

Ordering per brief Task ordering and Q11. No dependency cycle. Do not start Phase 3 production HLS until Phase 2 proof **passes**. Do not start Phase 5 web until `types.ts` regenerated (T011). Do not remove whole-file path until Phases 3–5 green (T015). Do not assert hosted merge readiness from Build.

---

## Phase 0: Spec PR and Gate 1 merge record (blocks Phase 1+)

**Purpose**: Produce/open the Spec Kit PR, then confirm ordinary owner Gate 1 merge before pickup/proof/Build.
**Checkpoint**: Spec PR opened by Rigger under Bernstein coordination; verified user-merge receipt in `CONCLUSIONS.md`, or stop.

- [ ] T000 After Keel freeze receipt (PLAN FROZEN) and Patron `gate1: provisional`: **Bernstein** coordinates and **Rigger** prepares/opens the DEV-575 Spec Kit PR (`specs/**` only) for ordinary owner Gate 1; surface `pending recon` R6/R7 as Spec PR notes (not structural checkboxes; they no longer block plan freeze); do not include production code. Only the user merges (completes Gate 1). After merge, **Keel** records the verified Gate 1 Spec Kit PR merge receipt for DEV-575 in `specs/DEV-575/CONCLUSIONS.md`. Receipt only. T001+ MUST NOT proceed without verified merge (`brief.md`; no structural owner checkbox).

---

## Phase 1: Pickup recon + ADR (blocks production edits / proof)

**Purpose**: Confirm authorized seams against pickup HEAD; clear remaining `pending recon` where needed for AC12 targeting; confirm proposed ADR 0056 before proof.
**Checkpoint**: Written pickup receipt cites file/test seams; T019 confirms existing ADR 0056 + number-conflict check; Keel read-only reanalysis clear. T001 itself does not edit production files.

- [ ] T001 After T000: **Wisp** obtains Phase B pickup recon in the Build worktree confirming the authorized envelope (`StreamEndpoints.cs`, Core port locations, `Infrastructure/Streaming/`, `IProcessRunner` reuse, unit + `StreamEndpointTests.cs`, web playback files from R1/R3, `web/e2e/`, settings files for key drops, `CONTEXT.md`, `docs/adr/0056-progressive-hls-audio-conversion.md`, retained `docs/adr/0050-browser-stream-audio-conversion-port.md`) and recording drift as a **separate follow-up** before production edits. Receipt MUST also record: (1) CI ffmpeg install still present in the workflow that runs IntegrationTests (R5 — expect present; if missing, cite item-6 need); (2) fixture generation plan per Q10 (R4 — generate, do not reuse 2 s temp); (3) **`pending recon` R7** library IDs for AC3/DTS/AAC samples if still unknown, with **actual codec/Cues verification** before those samples are used — STOP `needs recon` before T021 AC12 targets the R7 movies (brief C6); (4) **`pending recon` R6** home-cluster Playwright targeting via test portal / context file — STOP `needs recon` before T021 AC12 targets the cluster; (5) LocalPlay surfaces remain untouched; (6) segment-store/sidecar test convention: real temp directory or `MockFileSystem` under `tests/LamuFlix.UnitTests/Streaming/`; (7) confirm existing `FakeTimeProvider` support for the cleanup/scheduling tests, or route a new dependency decision to Patron (brief C9). R2 is closed (informational). **Keel** reanalyzes brief/spec/plan/tasks against pickup HEAD **read-only**. **Strictly read-only** aside from collecting the receipt artifacts named by the Build lane.

- [ ] T019 **Keel** (not Anvil). After T000, before T002: Confirm the existing proposed ADR at `docs/adr/0056-progressive-hls-audio-conversion.md` (do not invent a new number) and recheck ADR number conflicts at pickup (Analyze D4; brief C8). ADR 0050 remains retained verbatim; ADR 0056 records which parts carry forward and which completed-MP4 delivery is superseded. The ADR is carried outside the specs-only Spec Kit PR and is marked `accepted` in the Build PR; repeat the collision check at the Build pre-PR rebase. **Do not proceed to T002 without T019 confirmation.**

**Checkpoint**: T002+ unlocks only when the Wisp receipt is recorded, Keel ADR confirmation (T019) is done, and Keel pickup analysis is clear.

---

## Phase 2: Proof task (T002) gate (Priority: P1) — blocks production HLS code [US6]

**Goal**: Pass P1–P5 on movie 959; pin ffmpeg flag set; artefacts only in private artifact dir (FR-013; Q11). brief/CONCLUSIONS "T001 proof" = tasks.md T002.
**Independent Test**: Written proof report with P1–P5 evidence.
**Order**: After T001 and T019. No production `src/` HLS implementation in this phase.

- [ ] T002 **Build/proof lane**. After T001 and T019: Before running, record the extraction/comparison method with input identities and final flags (brief C6). Run throwaway proof task (T002) on movie 959 (home cluster, real ffmpeg in API pod, real Chrome with hls.js via test portal) per `plan.md` Proof task measurements / Q11 / C6. Record reproducible P1/P2/P5 evidence against those bars, keep P3/P4, record movie 959’s observed video codec/profile, final ffmpeg flag set, and cold time-to-first-segment. Exercise authenticated init and fragment delivery through the home-cluster test portal (brief C1). On in-spec remedy need, amend brief via Patron ruling path; on structural failure (HEVC Main 10 not MSE-decodable; AC5/AC1/AC2 unattainable; write outside scratch; schema change), **STOP** `blocked: structural`. **Do not proceed to Phase 3 production HLS without T002 pass.**

**Checkpoint**: Proof pass recorded. Authorized envelope edits remain allowed; deployment files remain forbidden without new item-6 ruling (Q8).

---

## Phase 3: Keyframe source, playlist, store, scheduler (Priority: P1) [US1] [US2] [US5]

**Goal**: Tested Cues/scan/sidecar, playlist+routing, segment store, and run scheduler inside `Infrastructure/Streaming` (FR-001–FR-006, FR-011).
**Independent Test**: Unit suites pass without HTTP wiring yet.
**Order**: After Phase 2 pass. T003∥T004 then T005–T008.

### Tests

- [ ] T003 [P] [US1] **Build lane**. After T002: Using implement test-first with xUnit v3, NSubstitute (not Moq), Shouldly, AutoFixture/Faker.Net, `Theory`+`MemberData`, `Method_Condition_Expected` naming, AAA headers, and no `.Result`/`.Wait()`, author failing unit tests for EBML/Cues reader cases from brief Test strategy (Cues at start/end with chained SeekHead, missing Cues, no video cue, oversize gap, truncated element, 1–8 byte VINTs, unknown size, non-default TimecodeScale, multi-CueTrackPositions, out-of-order/duplicated cues) under `tests/LamuFlix.UnitTests/Streaming/`; use mutation-safe EBML table initialization (const or on-demand; no mutable static init) (Q1; AC13; brief C9).
- [ ] T004 [P] [US1] [US3] **Build lane**. After T002: Using implement test-first with xUnit v3, NSubstitute (not Moq), Shouldly, AutoFixture/Faker.Net, `Theory`+`MemberData`, `Method_Condition_Expected` naming, AAA headers, and no `.Result`/`.Wait()`, author failing unit tests for playlist builder (segment 0 at 0, segment n at kf_n, tail to Duration, TARGETDURATION, VOD+ENDLIST, relative URIs; invariant numeric formatting plus a non-invariant-culture case) and codec routing (ac3/eac3/dts → HLS; aac/mp3/opus/vorbis → direct; other codecs keep today’s behaviour) under `tests/LamuFlix.UnitTests/Streaming/` (Q3, Q6; AC13; brief C9). Do not add a playlist byte cap that could reject a valid complete VOD playlist.
- [ ] T005 [P] [US2] [US5] **Build lane**. After T002: Using implement test-first with xUnit v3, NSubstitute (not Moq), Shouldly, AutoFixture/Faker.Net, `Theory`+`MemberData`, `Method_Condition_Expected` naming, AAA headers, and no `.Result`/`.Wait()`, author failing unit tests under `tests/LamuFlix.UnitTests/Streaming/` (real temp directory or `MockFileSystem` for segment-store/sidecar) covering: scan fallback parsing with stubbed `IProcessRunner`; sidecar round trip/invalidation; exactly one in-flight scan/slot per source version with shared independently cancellable waiters (cancelling one waiter does not cancel shared work or leak the slot); async cancellable playlist wait ≤10 s then 503 + Retry-After 5 and segment wait ≤20 s then 503, with no extra waiter slot; duplicate concurrency and disconnect cases (brief C2); owned tree stop with forceful escalation and observed exit before slot release/staging deletion within the AC10 30 s leave bar; startup writer isolation/shutdown and media wipe before traffic with sidecars excluded by path (brief C3); full stable SHA-256 source-version tuple (server-resolved path, size, UTC mtime) with separate audio ordinal, version revalidation on publish/reuse, invalidation on change, global reservations including temp/final bytes and the single allowed in-flight segment, concurrent writer and reservation-release, eviction/trim priority and idle-tracking cleanup (brief C4); canonical init per source/audio, validate run init before publishing media, complete first playlist, failed-dependents 500 + failed partials cleanup with later retry, keep previously validated output, frontier from last contiguous finalized segment seeded at run start, stale progress cannot advance frontier, rapid alternating seek churn under AC2/two slots with Q9 a–e and no debounce (brief C5); a listed but missing segment is regenerated, never 404; only final-named files are served (never `*.tmp` or pre-roll); with only active runs left, stop the run furthest ahead and trim beyond its requested range; the sidecar goes last in eviction and survives the startup wipe; Q3 stop/start; Q4 eviction order and startup wipe; driven by `FakeTimeProvider` with fake gate/runner (Q2–Q4, Q9; C2–C5).

### Implementation

- [ ] T006 [US1] **Build lane**. After T003: Implement Cues/EBML reader and scan+sidecar keyframe source in `src/LamuFlix.Infrastructure/Streaming/` (internal sealed collaborators allowed; no new interface per part — C7); reuse `IProcessRunner`; Cues memory cache; sidecar keyed by full SHA-256 source version (path/size/UTC mtime) with version revalidation/invalidation (C4); exactly one in-flight scan/slot per source version with shared independently cancellable waiters (C2); mutation-safe EBML initialization (C9). Make T003 and the applicable T005 scan/sidecar/hash/waiter rules pass. No NuGet; no LocalPlay; no library writes (Q1–Q2).
- [ ] T007 [US1] [US3] **Build lane**. After T004: Implement playlist builder and codec routing (including stream-route 409 HLS-required decision surface) on existing Core port `IStreamConversionService` — keep the port name; **add** HLS members alongside whole-file Prepare/OpenRead members so old callers/tests still compile during migration (brief C7); ArchitectureTests whitelist and DI boundary do not change; internal sealed Streaming collaborators allowed without an interface per part. Keep probe/selection tests green. Make T004 pass (Q6; Q11 kept probe pieces; Analyze D2; C7). Old members are removed later in T015.
- [ ] T008 [US2] [US5] **Build lane**. After T005–T007: Implement segment store layout/completeness/idle/eviction/startup wipe and run scheduler (continuous ffmpeg, pre-roll discard, Q3/Q9 rules, gate slots counting runs+scans) in `src/LamuFlix.Infrastructure/Streaming/` with internal sealed collaborators as needed (C7); register via existing `StreamingServiceCollectionExtensions.cs` DI boundary. Make T005 pass, including: async cancellable 10 s/20 s waits with no waiter slot; shared scan waiters; owned tree stop → escalate → observed exit before slot/staging release within AC10 30 s; startup writer isolation/shutdown + media wipe before traffic (sidecars excluded by path); SHA-256 identity + global reservations + concurrent writer/reservation-release + idle cleanup; canonical init validation, frontier seeding/stale-progress rules, rapid seek churn under AC2/two slots with Q9 a–e and no debounce; playlist/segment 503 behaviours; failed run 500 + no partials; listed missing segment regenerated; only final-named files served; furthest-ahead stop/trim; sidecar last in eviction / survives wipe (C2–C5). Emit source-generated structured logs with stable EventIds for Infrastructure-owned index/scan/run/storage events and process failures (movie id, hashed source version, audio ordinal); bound and redact stderr; structured ArgumentList and server-resolved paths as operands; never log library paths or secrets; logs only — no new metrics/spans (C9). Reuse options defaults; new timings as internal constants + `TimeProvider`; invariant FFmpeg/playlist numeric formatting (Q3, Q4, Q8, Q9; C9).

**Checkpoint**: Unit suites for keyframe/playlist/scheduler pass before route wiring.

---

## Phase 4: Routes, contracts, OpenAPI, types (Priority: P1) [US1] [US3] [US5]

**Goal**: Three `hls/` routes + stream 409 + problem contracts; regenerate OpenAPI/types (FR-007).
**Independent Test**: Integration/contract compilation; generated types exist for web.
**Order**: After Phase 3 checkpoint. Web MUST NOT start before T011.

- [ ] T009 [US1] [US5] **Build lane**. After T008: Map `GET .../stream/hls/index.m3u8`, `.../init.mp4`, `.../hls/{segment:int}.m4s` under existing group in `src/LamuFlix.Api/Endpoints/StreamEndpoints.cs` with folder authorization validated independently on each GET; serve only final app-generated bytes for the authorized movie/source version/audio ordinal (C1). Migrate API callers onto the additive HLS port members from T007 (C7). Every non-2xx from the `hls/` routes and the stream-route 409 is `ProblemDetails` with `traceId` using the exact six-entry catalog in `plan.md` Contract / spec FR-007 (C10); both 503 types carry `Retry-After: 5`; folder-hidden and out-of-range share `/problems/stream-not-found`; any new exception type is mapped only in the single `IExceptionHandler`; wire 200/404/409/503/500 behaviour per Q6/C2–C5 (async cancellable waits, canonical init/frontier, SHA-256 revalidation); existing `GET .../stream` returns 409 HLS required for conversion codecs. Emit API-owned source-generated structured logs with stable EventIds for request outcomes (wait/busy) and authorization failures (movie id, hashed source version, audio ordinal where available); never log library paths or secrets (Analyze D1; Q6; Q8; C9; C10).
- [ ] T010 [US1] **Build lane**. After T009: Ensure the exact problem-type catalog and operations flow through OpenAPI generation into `web/src/api/openapi.json` (regenerated only; never hand-edit) (Q6; contract chain; C10).
- [ ] T011 [US3] **Build lane**. After T010: Regenerate `web/src/api/types.ts` from OpenAPI (never hand-edit) so the player consumes generated `ProblemDetails` (C10). **Checkpoint**: web player work (Phase 5) blocked until this completes.

---

## Phase 5: CONTEXT.md + web player (Priority: P1) [US3] [US4] [US5]

**Goal**: Add new domain terms to `CONTEXT.md` (additions only); play-time discovery, hls.js attach/teardown, Preparing/Error, subtitle delay survival (FR-008–FR-010).
**Independent Test**: Vitest/RTL coverage listed in brief Test strategy; vocabulary terms present.
**Order**: After T011. T020 before T015; may run before or with T012–T014.

- [ ] T020 **Build lane**. After T011, before T015: Add new domain terms (for example Preparing, source version, and the direct-play / HLS-required problem titles if they become terms) to `CONTEXT.md`, additions only (Analyze D3).
- [ ] T012 [US3] [US5] **Build lane**. After T011: Add exact-pinned `hls.js` (≥14 days old) to `web/package.json` + lockfile; implement playlist-first discovery and hls.js `attachMedia`/`loadSource` on media-chrome’s video element; discovery, every hls.js playlist reload, and every init/fragment request stay same-origin and send ambient same-origin credentials (no credential header; no cross-origin credentials) (R3; C1); dynamic import only after 200 playlist text; read non-2xx JSON as generated `ProblemDetails` and branch on `type` + `status` + request context (titles/detail display-only); named direct-play 409 → direct `streamSource` path only; named preparing 503 → Preparing copy from `ASSUMPTIONS.md` with ruled 5 s re-fetch / 15 min cap → Error (C2 cadence retained); fragment/init retry per Q7; buffers and `startPosition` per Q7; destroy/clear src on unmount and movie change in `web/src/features/playback/` (Q7; C10).
- [ ] T013 [US4] **Build lane**. After T012: Confirm subtitle path unchanged (R1: `useSubtitlePlayback` / `CaptionOverlay` / delay); ensure no player HLS timeline offset; add Vitest that subtitle delay survives seek on hls.js path (Q5; AC8).
- [ ] T014 [US3] [US5] **Build lane**. After T012: Vitest/RTL for 200 attach (playlist as text), named 409 direct (asserts hls.js never imported), named preparing 503 Preparing then proceed, fatal/unexpected Error, unmount/movie-change destroy (brief Test strategy; C10); plus a case where fragment/init 503 retries are exhausted and the result is Error, with Loading (not Preparing) shown while they retry; plus a case where a 4xx/500 fragment is fatal and shows Error; plus an authorization-failure case that reaches Error without a retry stall (C1); assert distinct handling of catalog statuses/types. **Checkpoint**: DEV-564 vocabulary check covers UI copy and OpenAPI (Analyze D3; C9).

**Checkpoint**: Web unit/component tests pass; direct path never loads hls.js; DEV-564 vocabulary check green for this surface.

---

## Phase 6: Remove whole-file conversion (Priority: P1) [US6]

**Goal**: Delete whole-file conversion path and obsolete settings keys after HLS green (FR-012; Scope 6).
**Independent Test**: Whole-file Prepare/OpenRead gone; removed-key binding still tolerates old config; replaced tests cover live behaviour.
**Order**: After Phases 3–5 green.

- [ ] T015 [US6] **Build lane**. After T014 and T020 and Phases 3–5 green: Remove the old whole-file port members (`PrepareAsync`/`OpenReadAsync`), result/lease types, and convert/publish/reattach/grace/wall-clock implementation from `IStreamConversionService` / `StreamConversionService` (+ partials); replace obsolete unit tests (`StreamConversionServiceTests` conversion/cancel/grace cases) with HLS equivalents where behaviour lives on; keep probe/selection tests. Mark ADR 0056 `accepted` in this Build PR trajectory (do not edit ADR 0050) (Q11; Scope 6; brief C7, C8).
- [ ] T016 [US6] **Build lane**. After T015: Drop whole-file-only keys from tracked `appsettings*.json` and `docker/api.settings.example.json`; ensure options binding tolerates an old key still present in a deployed config; add a unit test proving that options binding tolerates a removed whole-file key still present in config (Q8; C9).

**Checkpoint**: No dual delivery path; Scope 6 satisfied in the same PR trajectory.

---

## Phase 7: Integration, AC12 Playwright, CI posture, deployment check (Priority: P1) [US1] [US2] [US5]

**Goal**: AC13 integration never-skipped; AC12 Playwright authored; confirm CI ffmpeg; confirm no deploy file change (FR-011, FR-014; Q8, Q10; Analyze D7).
**Independent Test**: Integration suite green in CI with real ffmpeg; clear fail if binary missing; AC12 Playwright present under `web/e2e/`.
**Order**: After Phase 6.

- [ ] T017 [US1] [US2] [US5] **Build lane**. After T016: Add/replace AC13 coverage in `tests/LamuFlix.IntegrationTests/StreamEndpointTests.cs` using a Q10 AC3 MKV fixture generated by an executable helper beside the fixture (30 s, Cues, ≥4 keyframes / ≥20 s; generation command kept with the helper) (C9). Cover first play, seek past frontier, cleanup with `FakeTimeProvider` + completion await (no sleeps); assert no child after silence, no `*.tmp`/pre-roll, directory gone after 61 min, failed run leaves no partials, unauthorized starts no process. Assert hidden/guessed cross-movie requests and temporary/pre-roll/sidecar paths never leak bytes (C1). Forced-hang evidence uses a real child with identity checks independent of the handle, awaited completion with no sleeps, fake scheduling time, a real-time exit guard, and a restart/old-writer isolation case proving old writer output cannot reach the new media tree; sidecars excluded by path (C3). Cover SHA-256 identity/revalidation/reservation behaviours exercised through the HTTP surface where applicable (C4). Assert playlist 200 with content type `application/vnd.apple.mpegurl`; init `video/mp4`; segment `video/iso.segment`; a segment index outside the playlist answers 404; the stream route answers 409 HLS required for the AC3 fixture; the playlist answers 409 direct play for an AAC input (generate a second synthetic fixture the same way, or note the existing direct fixture if pickup finds one). Assert actual RFC 7807 HTTP responses against the six-entry catalog (`type`, HTTP and body status, `title`, `traceId`, `Retry-After: 5` on both 503s, and shared 404 behavior). Generated contract and web consumption are covered by T010/T011/T014 (C10; Analyze D1). **If ffmpeg/ffprobe missing: fail with clear message — never `Assert.Skip`** (R5; Q10). Do not edit CI workflow unless pickup proved install missing (R5 currently present).
- [ ] T021 [US1] [US2] [US4] **Build lane**. After T017: Author the AC12 Playwright spec in `web/e2e/` that reads `webkitAudioDecodedByteCount` and video frames (both above 0), checks seeks and ±10 s within 5 s, duration at start, subtitles visible, and currentTime advancing across 3 joins, and exercises authenticated delivery (ambient same-origin credentials) in both environments under AC12 (C1). It runs against Compose through `E2E_CONTEXT_FILE`. Targeting the home cluster and the R7 movies waits for pickup (Analyze D5); STOP `needs recon` if R6/R7 remain unresolved when those targets are required (Analyze D7; C6).
- [ ] T018 **Build lane**. After T021: Deployment check — confirm nginx / home-cluster manifests / Compose / `Dockerfile.api` need no change for AC1–AC11 under Q8; if a change appears necessary, **STOP** for new item-6 ruling citing the failing AC. Record check result in Build receipt. Recheck ADR 0056 number conflicts at the Build pre-PR rebase (C8).

**Checkpoint**: Local Build ends. Automated verification green. Hosted acceptance and Size L review are Conductor-sequenced downstream.

---

## Downstream (not Anvil) — acceptance and review

- Integrated acceptance on Compose and home cluster: AC1–AC12, SMOKE-001–004, decoded audio bytes > 0. Acceptance **runs** the Build-authored AC12 Playwright spec (T021) on both environments. AC5 is a scripted listening record: play through a join near the start, near the middle, in the final 10 min, and after a seek; record at least 10 s of observation per position, movie ID, position, environment, and pass/fail for gap/repeat/drop and A/V sync (brief C6). **`pending recon` R6/R7** must be cleared by pickup (or Patron-supplied IDs/targeting), with actual R7 codec/Cues verification before those samples are used, before claiming cluster/sample-complete acceptance; they do not block plan freeze.
- Size L: Sentry Risk, Ledger Standards, Compass Spec with dispositions; two rounds max; residual blockers to Bernstein (`ASSUMPTIONS.md`).
- Closing bar per `brief.md` including DEV-564 vocabulary check. Never report skipped gates as PASS.
