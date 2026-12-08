# Implementation Plan: Progressive HLS audio conversion for AC3/E-AC3/DTS

**Branch**: `feature/575-spec` (worktree `[historical-development-root]/LamuFlix.worktrees/feature-575-spec`) | **Date**: 2026-11-28 | **Spec**: `specs/DEV-575/spec.md`

**Input**: Grill-closed `brief.md` (Q1–Q11); Analyze amendments D1–D7; `CONCLUSIONS.md`; `ASSUMPTIONS.md`; Maestri notes `DEV-575`, `recon-DEV-575` (R1–R7); `specs/PRODUCT.md`; `.specify/memory/constitution.md` (cite only).

**Status**: PLAN FROZEN. Gate 1 pending. See the Phase 2 step 6 freeze receipt in `CONCLUSIONS.md`. R2 is closed (informational). R6 and R7 no longer block plan freeze; Phase B pickup must resolve them before the AC12 Playwright spec targets the home cluster or the R7 movies (STOP `needs recon` otherwise). Spec Kit PR remains `specs/**` only (proposed ADR 0056 is carried outside that PR). Zero structural owner checkboxes. Ordinary Gate 1, proof task (T002), Build, integrated acceptance, and Size L review are pending.

**Artifacts**: `spec.md`, `plan.md`, `tasks.md`, `checklists/requirements.md`, `checklists/hls-progressive-audio.md`, `DRAFTING_RECEIPT.md`. No `research.md` / `data-model.md` / `quickstart.md` / `contracts/` — grill Q1–Q11 freezes inventable unknowns; routes and problem types are documented in Scope/FR and this plan.

**Alias**: brief/CONCLUSIONS "T001 proof" = tasks.md T002.

## Summary

Replace whole-file AC3/E-AC3/DTS conversion with progressive HLS fMP4: complete VOD playlist from the keyframe index, continuous ffmpeg from the viewer’s position (video copy, AAC stereo), three authorized `hls/` routes, and a media-chrome player that lazy-loads `hls.js`. Direct codecs stay on the existing range stream. Proof task (T002) on movie 959 gates production code; whole-file path is removed in the same PR once HLS is green.

## Technical Context

**Language/Version**: .NET 10 (C#) API + Vite/React/TypeScript web (`specs/PRODUCT.md` §1).

**Primary Dependencies**: Existing stream envelope (`StreamEndpoints.cs`); `ProbeSelection.NeedsConversion` / probe cache; `IProcessRunner`; Streaming options + scratch + concurrency gate; media-chrome player. New npm: `hls.js` exact pin ≥14 days old (Scope 4; Q7). No new NuGet (Q1).

**Storage**: API-owned scratch only (`<scratch>/hls/<SHA-256(source version)>/<audio ordinal>/` plus scan sidecars). Source version = full SHA-256 of an unambiguously encoded stable tuple of server-resolved path, byte size, and UTC mtime; audio ordinal is a separate key component; revalidate before publish/reuse (brief C4). No DB schema (Scope 7). Cues cache in memory; scan sidecar on disk (Q2, Q4).

**Testing**: Unit (EBML/Cues, playlist builder, codec routing, scan/sidecar, scheduler Q3/Q4/Q9 on `FakeTimeProvider`); integration AC13 with generated AC3 MKV fixture + real ffmpeg (never skip); Vitest/RTL player paths; Playwright AC12 on Compose (known) and home cluster (pickup must resolve R6 targeting before the AC12 spec targets the cluster); AC5 manual listening. No new test framework.

**Target Platform**: Compose API + home-cluster API; Chromium via test portal / Playwright.

**Project Type**: Existing minimal API stream slice + Infrastructure/Core streaming service inside current layers; web playback feature folder.

**Performance Goals**: AC1 ≤10 s to picture+sound (usable-Cues MKV, empty cache); AC2 ≤5 s seek resume; AC10 silence ≤30 s after leave; playlist scan wait ≤10 s then 503; segment wait ≤20 s then 503 (Q2, Q3).

**Constraints**: Charter §2.3 / PRODUCT §5 items ruled in Q1–Q11. Limits 2 concurrent / 60 min idle / 20 GiB. No library writes. No LocalPlay touch. No secrets. Process children only via `IProcessRunner` with structured args. Contract chain C# → openapi.json → types.ts. Size L: Sentry/Ledger/Compass. Two review rounds; residual blockers to Bernstein (`ASSUMPTIONS.md`). Honest gate labels; never lower thresholds.

**Scale/Scope**: Size L bug; file envelope in brief Plan decisions / Structure below.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

Gates checked against `.specify/memory/constitution.md` (worktree current). No structural owner checkbox (`PRODUCT.md` §5; brief).

| Principle | Gate | Plan response |
|---|---|---|
| I (Ports and Adapters) | Named ports; Core isolation | **PASS (design)** — `IStreamConversionService` keeps its name; T007 adds HLS members alongside whole-file members; T009 migrates API callers; T015 removes old members/result/lease types after Phases 3–5 green; no second port; ArchitectureTests whitelist unchanged (brief Analyze D2; C7; Q11). Infrastructure adapters under existing `Streaming/` may use internal sealed collaborators for the four parts without a new interface per part; existing DI boundary; no new project/layer (brief Plan decisions; C7; Q11). |
| II (Explicit Handlers) | Handlers | **N/A** — stream path remains endpoint orchestration + focused streaming service (not a new LocalPlay command). |
| III (Typed query model) | MovieQuery | **N/A** — no browse/filter change. |
| IV (Domain transitions) | Movie mutators | **N/A** — library read-only. |
| V (Validated inputs / errors) | ProblemDetails | **PASS** — Every non-2xx answer from the `hls/` routes and the stream-route 409 is RFC 7807 `ProblemDetails` with `traceId` using the exact catalog in Contract section / spec FR-007 (C10); both 503 types carry `Retry-After: 5`; folder-hidden and out-of-range share `/problems/stream-not-found`; any new exception type is mapped only in the single `IExceptionHandler` (Analyze D1; constitution V; brief C10; Q2, Q3, Q6, Q9). |
| VI (Observability) | Safe diagnostics | **PASS** — source-generated structured logs with stable EventIds at appropriate levels; no new metric/span requirement (C9). Infrastructure owns index/scan/run/storage events and process failures; API owns request outcomes for wait/busy and authorization failures. Log movie id, hashed source version, audio ordinal; bound and redact stderr tails; structured ArgumentList and server-resolved paths as operands; never log library paths or secrets (Q8; C9). |
| VII (Configuration / LocalPlay / Process.Start) | Options; LocalPlay; ArgumentList | **PASS** — reuse conversion options section/keys/defaults; concurrency counts runs+scans; new timings are internal constants + `TimeProvider`; remove whole-file-only keys (tolerate old keys); ffmpeg/ffprobe only via `IProcessRunner` with owned tree stop, forceful escalation, and observed exit before slot release/staging deletion; startup verifies writer isolation/shutdown and wipes the media tree before traffic (sidecars excluded by path) (C3); **do not read or change** `Features:LocalPlay` (Q2, Q3, Q8). |
| VIII (Ubiquitous Language) | CONTEXT.md | **PASS** — new domain terms (for example Preparing, source version, and the direct-play / HLS-required problem titles if they become terms) are added to `CONTEXT.md` in the Build PR, additions only (Analyze D3). |
| IX (Test Pyramid) | Meaningful layers | **PASS** — unit + integration + web + browser proof/acceptance (Q10–Q11; AC12–AC13). |

### Stack / workflow checks

| Check | Plan response |
|---|---|
| Tech stack / OpenAPI chain | **PASS** — three new routes + problem types regenerated into `web/src/api/openapi.json` and `types.ts` (never hand-edited) (Q6). |
| ADR (new ports / delivery design) | **PASS** — Proposed ADR already at `docs/adr/0056-progressive-hls-audio-conversion.md` (Analyze D4; brief C8). T019 confirms the existing draft and rechecks number conflicts at pickup; Build pre-PR rebase rechecks collisions. ADR is carried outside the specs-only Spec Kit PR and marked `accepted` in the Build PR. ADR 0050 is retained verbatim; ADR 0056 records which parts carry forward and which completed-MP4 delivery is superseded (Patron Ledger M3). |
| CONTEXT.md / DEV-564 vocabulary | **PASS** — Build adds new terms to `CONTEXT.md` (additions only); DEV-564 vocabulary check is a required gate covering UI copy and OpenAPI; do not add a playlist byte cap that could reject a valid complete VOD playlist (Analyze D3; Closing bar; C9). |
| Static-analysis gates (C#) | Applicable gates on changed `.cs`: Roslyn, complexity ≤15 implement / ≤6 refactor, InspectCode. Empty scope → honest `SKIPPED (scope-empty)`, never PASS. |
| Web gates | lint, typecheck, Vitest, build; contract drift; dependency scan covers `hls.js`; DEV-564 vocabulary check. |
| Mutation | ≥80% on new streaming pure logic where applicable; honest N/A/SKIPPED. |
| Other | format, `dotnet test`, vulnerable packages, property tests as harness requires. |

### Complexity Tracking

No constitution violations requiring justification. EBML reader and scheduler rules stay as small private helpers/guard clauses — no suppressions (brief Gate expectations).

## Approach

- **Phase A (this ask)**: Quill drafts Spec Kit artifacts from brief/CONCLUSIONS/recon. Keel plan-challenge / analyze follow in later asks. Patron provisional Gate 1 after freeze. Bernstein coordinates Spec Kit PR (`specs/**` only). Owner merge completes Gate 1.
- **Proof task (T002)** (before any production HLS code; Q11; brief/CONCLUSIONS "T001 proof" = tasks.md T002): Throwaway tooling on movie 959, home cluster, real ffmpeg in API pod, real Chrome + hls.js via test portal; outputs only in private artifact dir. Pass P1–P5; pin ffmpeg flag set. In-spec remedies vs `blocked: structural` per brief Task ordering.
- **Build order** (brief Task ordering 2–10; C7 staging):
  1. Keyframe source (Cues + scan/sidecar) ∥ playlist builder + codec routing; T007 adds HLS members on the existing Core port alongside whole-file members (C7).
  2. Segment store + run scheduler (Q3/Q4/Q9; C2–C5 waits, ownership, hash, init/frontier).
  3. Routes, exact problem catalog (C10), stream-route 409, OpenAPI; T009 migrates API callers to HLS members (C7).
  4. Regenerate `types.ts` (web must not start before this); add `CONTEXT.md` terms (additions only).
  5. Web player: hls.js, ambient credentials on discovery/reload/init/fragment (C1), generated ProblemDetails branching (C10), states, Vitest (R1/R3 seams).
  6. T015 removes the whole-file path and old port members/result/lease types after Phases 3–5 green, then T016 removes obsolete settings keys (Scope 6; C7).
  7. Integration AC13 + fail-if-missing-ffmpeg (R5: CI already installs ffmpeg — no workflow edit unless drift found at pickup); AC12 Playwright spec in `web/e2e/`.
  8. Deployment check (expect no change; Q8).
  9. Integrated acceptance Compose + home cluster (AC1–AC12; runs the AC12 Playwright spec; scripted AC5 listening record per C6); Size L review.
- **Do not**: add NuGet; new layer/folder at top level; schema; touch LocalPlay; write library; change nginx/manifests/Compose/`Dockerfile.api` without new item-6 ruling; invent R7 IDs or R6 home-cluster targeting; keep whole-file path behind a flag; edit ADR 0050; lower gate thresholds; add playlist byte-cap rejection.

## Recon-resolved plan facts

| Topic | Resolution |
|---|---|
| Subtitles (R1) | Unchanged path; Q5 closed |
| Audio track UI (R2) | Closed (informational). None; server selection rule unchanged; proof measures cold time-to-first-segment. Does not block plan freeze (Analyze D5). |
| Stream auth (R3) | Same-origin ambient credentials for playlist discovery, every hls.js reload, and every init/fragment request; no credential header; no cross-origin credentials (C1) |
| Fixture (R4) | Generate Q10 synthetic AC3 MKV (existing DEV-572 temp 2 s file does not meet reuse bar) |
| CI ffmpeg (R5) | Already installed in `.github/workflows/ci.yml`; change Skip→fail-clearly for AC13 |
| E2E harness (R6) | `web/e2e/` + `E2E_CONTEXT_FILE`; Compose known; home-cluster targeting no longer blocks plan freeze; Phase B pickup must resolve it before the AC12 Playwright spec targets the cluster (STOP `needs recon` otherwise) (Analyze D5). |
| Sample IDs (R7) | 959 known; AC3/DTS/AAC IDs no longer block plan freeze; Phase B pickup must resolve them before the AC12 Playwright spec targets the R7 movies (STOP `needs recon` otherwise) (Analyze D5). |

## Project Structure

### Documentation (this feature)

```text
specs/DEV-575/
├── brief.md, CONCLUSIONS.md, ASSUMPTIONS.md
├── spec.md, plan.md, tasks.md, DRAFTING_RECEIPT.md
└── checklists/
    ├── requirements.md
    └── hls-progressive-audio.md
```

### Source Code (authorized envelope)

```text
src/LamuFlix.Api/Endpoints/StreamEndpoints.cs
src/LamuFlix.Core/Ports/IStreamConversionService.cs          # keeps name; HLS members replace whole-file ops
src/LamuFlix.Infrastructure/Streaming/
  StreamConversionService.cs (+ .Probe.cs), StreamConversionInternals.cs
  StreamingServiceCollectionExtensions.cs
  (new) Cues/EBML reader, scan+sidecar, playlist builder, segment store, run scheduler
        # internal sealed collaborators allowed; no new interface per part (C7)
tests/LamuFlix.UnitTests/Streaming/                          # Method_Condition_Expected + AAA; keep probe/selection
tests/LamuFlix.IntegrationTests/StreamEndpointTests.cs       # AC13 + fixture generation helper
web/src/api/openapi.json, web/src/api/types.ts               # regenerated only
web/src/features/playback/                                   # BrowserPlayer, streamSource, subtitle hooks (R1)
web/package.json + lockfile                                  # hls.js pin
web/e2e/                                                     # AC12 Playwright (authored in Build; acceptance runs it)
CONTEXT.md                                                   # additions only for new domain terms (Analyze D3)
docs/adr/0056-progressive-hls-audio-conversion.md            # proposed; confirm at T019; accept in Build PR (C8)
# ADR 0050 retained verbatim — do not edit (Patron Ledger M3)
appsettings*.json, docker/api.settings.example.json          # drop removed whole-file keys (Q8)
# CI workflow: only if pickup finds ffmpeg install missing (R5 currently present)
```

**Not touched**: nginx, home-cluster manifests, Compose, `Dockerfile.api` (Q8); `PlaybackEndpoints.cs`, `PlayMovieCommandHandler.cs`, `PlayRequestBoundary.cs`, `Features:LocalPlay`; DB schema; `docs/adr/0050-browser-stream-audio-conversion-port.md` (retained verbatim).

## Charter §2.3 summary

| Item | Ruling |
|---|---|
| 1 Dependency | `hls.js` approved (Scope 4); no NuGet (Q1) |
| 2 Architecture | None; existing Core/Infrastructure |
| 3 Schema | None (Scope 7) |
| 4 API shape | Three `hls/` routes + stream-route 409; exact six-entry RFC 7807 catalog (C10); every non-2xx is `ProblemDetails` with `traceId`; both 503 types carry `Retry-After: 5`; shared 404; new exception types mapped only in the single `IExceptionHandler` (Analyze D1; Q2–Q4, Q6, Q9) |
| 5 Process / LocalPlay | ffmpeg/ffprobe via `IProcessRunner` only; owned tree stop + exit before release (C3); LocalPlay untouched |
| 6 File scope | Settings key drops (Q8); CI workflow only if R5 drifts; `CONTEXT.md` additions; `docs/adr/0056-progressive-hls-audio-conversion.md` outside Spec PR (D3, D4, C8); ADR 0050 retained verbatim |

## Contract — RFC 7807 problem catalog (brief C10; CONCLUSIONS Ledger M1)

Exact root-relative `type` / status / title:

| type | status | title |
|---|---|---|
| `/problems/stream-direct-play` | 409 | Direct play |
| `/problems/stream-hls-required` | 409 | HLS required |
| `/problems/stream-preparing` | 503 | Preparing |
| `/problems/stream-busy` | 503 | Stream busy |
| `/problems/stream-generation-failed` | 500 | Stream generation failed |
| `/problems/stream-not-found` | 404 | Stream not found |

Both 503 responses carry `Retry-After: 5`. Folder-hidden and out-of-range share `/problems/stream-not-found` without leaking visibility. Playlist 200 is text. Client reads non-2xx JSON as generated `ProblemDetails` and branches on `type` + `status` + request context; titles/detail are display-only. Direct fallback uses only the named direct-play 409; Preparing uses only the named preparing discovery 503.

## Challenge amendments carried into Build (brief C1–C10)

- **C1 Auth**: Ambient same-origin credentials on discovery/reload/init/fragment; folder auth on each GET; only final generated bytes for authorized movie/source/audio; no cross-movie/temp/pre-roll/sidecar leaks.
- **C2 Waits**: Async cancellable 10 s/20 s waits; waiter owns no slot; one in-flight scan/slot per source version with shared independently cancellable waiters; keep ruled 5 s cadence/caps.
- **C3 Process**: Owned tree stop → forceful escalate → observed exit before slot/staging release within AC10 30 s; startup writer isolation/shutdown + media wipe before traffic; sidecars excluded by path.
- **C4 Scratch**: Full SHA-256 tuple; audio ordinal separate; revalidate on publish/reuse; invalidate on change; global reservations including temp/final and the single allowed in-flight segment; concurrent writer/reservation-release; idle cleanup with wipe.
- **C5 Init/frontier**: Canonical init per source/audio; validate before publish; complete first playlist; failed dependents 500 + partials cleanup + later retry; frontier from last contiguous finalized segment seeded at run start; Q9 a–e; no debounce; rapid seek churn under AC2/two slots.
- **C6 Proof/AC5**: Reproducible P1/P2/P5 methods below; record movie 959 codec/profile; scripted AC5 listening record; R7 codec/Cues verification at T001; R6/R7 pending before their T021 targets.
- **C7 Architecture**: Internal sealed Streaming collaborators; staged T007 add → T009 migrate → T015 remove.
- **C8 ADR**: Confirm `docs/adr/0056-progressive-hls-audio-conversion.md`; accept in Build; retain ADR 0050 verbatim.
- **C9 Logging/tests**: Source-generated EventIds; Infra vs API ownership; Method_Condition_Expected + AAA; invariant numbers + non-invariant-culture test; mutation-safe EBML/scheduler init; executable fixture helper; FakeTimeProvider confirmation at T001.
- **C10 Problems**: Catalog above; D1 headers; generated ProblemDetails end-to-end.

## Verification Approach

- **Unit**: per brief Test strategy (EBML cases, playlist, routing, scan/sidecar, scheduler a–e / stops / eviction / wipe) plus C2–C5 coverage in T005/T008: async cancellable waits, shared scan waiters, tree-stop/exit, SHA-256 identity/reservations, canonical init/frontier/stale progress, rapid seek churn; Method_Condition_Expected + AAA; invariant FFmpeg/playlist numerics with a non-invariant-culture test; mutation-safe EBML/scheduler initialization (C9).
- **Integration**: AC13 fixture; first play; seek past frontier; cleanup via `FakeTimeProvider` + completion signal (no sleeps); unauthorized → no process; hidden/guessed cross-movie and temp/pre-roll/sidecar never leak bytes (C1); forced-hang termination with real child identity independent of the handle, awaited completion, fake scheduling time, real-time exit guard, restart/old-writer isolation (C3); actual response bodies against generated ProblemDetails catalog (C10); missing ffmpeg → clear fail (not Skip); playlist/init/segment content types; out-of-playlist segment 404; stream-route 409 HLS required; playlist 409 direct play for AAC.
- **Web**: 200 attach (playlist as text); named 409 direct; named preparing 503 Preparing; fatal/auth Error without retry stall (C1/C10); destroy on unmount/movie change; no hls.js on direct; subtitle delay survives seek; fragment/init 503 retry exhaust → Error (Loading while retrying); 4xx/500 fragment → Error; ambient credentials on discovery/reload/init/fragment.
- **Browser**: AC12 Playwright in `web/e2e/` (Build-authored): authenticated delivery in both environments (C1); `webkitAudioDecodedByteCount` and video frames both > 0; seeks and ±10 s within 5 s; duration at start; subtitles visible; currentTime advancing across 3 joins; runs against Compose through `E2E_CONTEXT_FILE`; home cluster and R7 movies wait for pickup (D5). Acceptance runs this spec and records the scripted AC5 listening check (C6).
- **Gates**: brief Closing bar + Gate expectations + DEV-564 vocabulary check.

## Proof task (T002) measurements (required before Build production code)

**Alias**: brief/CONCLUSIONS "T001 proof" = tasks.md T002.

Linked evidence may supplement; it does not replace the proof report. Before running T002, record the extraction/comparison method with input identities and final flags (C6). T002 also exercises authenticated init and fragment delivery through the home-cluster test portal (C1) and records movie 959’s observed video codec/profile.

| Check | Pass bar |
|---|---|
| P1 | First presented video sample PTS in each independently decoded init+fragment, in seconds from its time base, equals the expected source keyframe within 1 ms; record segment-0 origin separately |
| P2 | Compare track codec, profile, codec configuration, time base, video dimensions/pixel format and audio sample rate/channel layout from the 0 s and 1200 s inits; prove each run’s fragment decodes against the canonical init |
| P3 | Chrome at 0 / 5400 / 9000 s: decoded bytes & frames > 0; AC1/AC2-shaped timings; cold time-to-first-segment |
| P4 | Subtitle cue within one frame from 0 and after seek |
| P5 | Within 21.3 ms at three in-run joins + the run join: record adjacent decoded PCM timestamps and sample counts; compare 1 s windows on both sides against a continuous reference decode using lag/correlation; compare audio-to-video PTS offset to source at each join; no audible artifact |

In-spec remedies vs `blocked: structural` — see `brief.md` Task ordering / `CONCLUSIONS.md` Q11.

## Complexity and risk notes

- Third concurrent movie with full gate may Error after retries — risk recorded, not a defect (Q9).
- HEVC Main 10 via MSE/hls.js unproven until proof task (T002) — structural escalate if not decodable (Q11).
- Home-cluster e2e targeting and R7 IDs remain `pending recon` for AC12 targeting details; they do not block plan freeze (Analyze D5).
