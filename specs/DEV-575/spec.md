# Feature Specification: Progressive HLS audio conversion for AC3/E-AC3/DTS

**Feature Branch**: `feature/575-spec`

**Created**: 2026-11-28

**Status**: Planning baseline frozen. Gate 1 pending.

**Input**: Ticket DEV-575 (size L, bug; no `ui:`); grill-closed `brief.md` (Q1–Q11); `CONCLUSIONS.md`; `ASSUMPTIONS.md`; Maestri notes `DEV-575`, `recon-DEV-575` (Phase 2 R1–R7); `specs/PRODUCT.md`. Quill invents no decisions beyond the brief.

## Owner question — Gate 1

None from ticket contradiction or constitution departure (`brief.md` Frozen scope; Q1–Q11; `PRODUCT.md` §5). Ordinary owner Gate 1 remains **pending** until the user merges the Spec Kit PR. Sequence: clean plan challenge → Keel freeze receipt (PLAN FROZEN) → Patron provisional / Spec PR → owner merge completes Gate 1. Proof task (T002), Build, integrated acceptance, and Size L review remain later stages.

## Clarifications

### Session 2026-11-28

- Q: Interactive `/speckit-clarify` after grill closure — any remaining critical ambiguity for drafting? → A: Delivery (HLS fMP4), keyframe index (Cues reader + scan fallback), ffmpeg run model, retention, subtitle path, codec routing and routes, player/hls.js, config/observability, concurrency, fixtures/CI, and proof-first ordering are settled in `brief.md` Q1–Q11 and `CONCLUSIONS.md`. Preparing copy and two-round review cap are taste-level, tagged `[assumed]` in `ASSUMPTIONS.md`. Conductor asked Quill to run specify/clarify/plan/tasks/checklist in one ask without inventing decisions. No `[NEEDS CLARIFICATION]` markers inside this spec for inventable behaviour. Phase 2 recon R1–R7 answers are applied as facts; R2 is closed (informational). R6 home-cluster e2e targeting and R7 library movie IDs stay marked `pending recon` for pickup/AC12 targeting and no longer block plan freeze — Quill does not invent them. Any gap Quill cannot close from brief/CONCLUSIONS goes to `DRAFTING_RECEIPT.md` as `needs decision:` or `needs recon:`.

### Recon application (R1–R7 → draft)

| Item | Fact from `recon-DEV-575` | Draft consequence |
|---|---|---|
| R1 | Subtitles load via `GET /api/movies/{id}/subtitles`, custom `CaptionOverlay` keyed on `media.currentTime`; delay is per movie+track outside the stream | Q5 stays closed; no EXT-X-MEDIA; no new subtitle route/field |
| R2 | No player audio-track selector; cold/warm ffprobe timings for movie 959 **not found** | **Closed (informational).** Keep today's server audio selection rule (Q6); proof measures cold time-to-first-segment. Does not block plan freeze (Analyze D5). |
| R3 | Stream URL is same-origin on the video element; ambient browser credentials; no bearer/header on the inspected path | Playlist discovery, every hls.js playlist reload, and every init/fragment request stay same-origin and send ambient same-origin credentials; no credential header; no cross-origin credentials (brief C1) |
| R4 | No checked-in AC3 fixture meeting Q10 reuse bar; DEV-572 path generates a 2 s temporary MKV | Generate the Q10 synthetic AC3 MKV fixture (30 s, Cues, ≥4 keyframes / ≥20 s) |
| R5 | CI `build-test-format` installs ffmpeg via apt before `dotnet test`; missing binary today → `Assert.Skip` | No new CI ffmpeg install step; integration test must **fail clearly** if ffmpeg missing (Q10), never skip |
| R6 | Harness at `web/e2e/` via `npm run e2e` / `E2E_CONTEXT_FILE`; Compose targeting known; home-cluster targeting mechanism **not found**; no `webkitAudioDecodedByteCount` check yet | Compose e2e path known; R6 no longer blocks plan freeze; Phase B pickup must resolve home-cluster targeting before the AC12 Playwright spec targets the cluster (STOP `needs recon` otherwise) (Analyze D5, D7) |
| R7 | AC3/DTS/AAC library IDs **not found** in authorized roots | R7 no longer blocks plan freeze; Acceptance movie IDs (except ticket-named 959) stay `pending recon` until pickup resolves them before the AC12 Playwright spec targets those movies (Analyze D5, D7) |

## What the User Will See *(mandatory)*

- **Where**: Browser movie player (existing media-chrome player under `web/src/features/playback/`).
- **What the user sees or does**: Movies whose selected audio is AC3, E-AC3, or DTS start with picture and sound within 10 s, show full duration immediately, and seek (including into not-yet-converted ranges and ±10 s keys) with picture and sound within 5 s. While a keyframe index is still being prepared, the player shows a Preparing message: "Preparing this movie. This can take a minute." (`ASSUMPTIONS.md`). Supported-audio movies (AAC, MP3, Opus, Vorbis) play as today. Subtitles, subtitle delay, volume, speed, and fullscreen keep working, including after seeks. A conversion failure shows the existing Error state, never an endless Loading state.
- **What it needs to show up**: Compose (or home-cluster) API with ffmpeg/ffprobe, writable API-owned scratch, library movies including movie 959 and (`pending recon` R7) one AC3 MKV, one DTS MKV with usable Cues, and one AAC baseline. Web app with `hls.js` available after a successful playlist response.

### Smoke Test *(mandatory when something is visible)*

- **SMOKE-001**: **Given** movie 959, or a Compose conversion sample with verified usable Cues, on Compose with an empty conversion cache, **When** the viewer presses play, **Then** picture and audible sound start within 10 s and the full duration is shown from the start.
- **SMOKE-002**: **Given** that HLS movie is playing, **When** the viewer seeks by click or ±10 s keys to a position not yet converted, **Then** playback resumes with picture and sound within 5 s and subtitles/controls still work.
- **SMOKE-003**: **Given** a movie whose selected audio is AAC, MP3, Opus, or Vorbis, **When** the viewer plays and seeks it, **Then** playback matches today’s direct path (no Preparing; hls.js not loaded).
- **SMOKE-004**: **Given** a conversion or generation failure for an HLS movie, **When** the player exhausts retries, **Then** the Error state is shown (never endless Loading/Preparing).

## Scope

**In scope** (`brief.md` Frozen scope; ticket Scope & Technical Design 1–7; AC1–AC13; Q1–Q11):

1. **Proof task (T002)** on movie 959 (home cluster, real ffmpeg in API pod, real Chrome with hls.js via test portal) before production code; P1–P5; artefacts in private artifact dir only (Q11; brief/CONCLUSIONS "T001 proof" = tasks.md T002).
2. **Keyframe source**: minimal EBML/Matroska Cues reader in `LamuFlix.Infrastructure/Streaming` (no NuGet); unusable-index / non-MKV → one-time ffprobe key-packet scan via `IProcessRunner`, sidecar in scratch keyed by source version; Cues results memory-cached (Q1–Q2).
3. **Playlist builder and codec routing**: complete VOD playlist from keyframe index; segment i = [kf_i, kf_i+1); segment 0 starts at 0; TARGETDURATION = ceil(max); ENDLIST; relative URIs; AC3/E-AC3/DTS → HLS; AAC/MP3/Opus/Vorbis → direct; existing stream route returns 409 "HLS required" for conversion codecs (Q3, Q6).
4. **Segment store and run scheduler**: continuous ffmpeg run from viewer keyframe; fMP4 HLS muxer; video copy; AAC stereo; pre-roll discard; stop/start and Q9 gate rules a–e; layout under scratch `/hls/...`; idle 60 min; 20 GiB eviction; startup wipe of media tree (sidecars kept); only final-named files served (Q3, Q4, Q9).
5. **Routes and contracts**: `GET .../stream/hls/index.m3u8`, `.../init.mp4`, `.../hls/{segment}.m4s` with folder authorization validated independently on each GET; serve only final app-generated bytes for the authorized movie/source version/audio ordinal; every non-2xx from the `hls/` routes and the stream-route 409 is `ProblemDetails` with `traceId` using the exact six-entry type/status/title catalog in FR-007 (brief C10); both 503 types carry `Retry-After: 5`; folder-hidden and out-of-range share the same 404; any new exception type is mapped only in the single `IExceptionHandler`; contracts through C# → openapi.json → types.ts (Q6; Analyze D1; brief C1, C10).
6. **Web player**: media-chrome kept; hls.js always for HLS (exact pin ≥14 days old); play-time discovery from playlist response; Preparing state; teardown destroy; buffers and retry rules per Q7; same-origin ambient credentials on discovery, every hls.js reload, and every init/fragment request (R3; brief C1).
7. **Removal**: whole-file conversion path and its settings keys removed in the same PR after HLS is green; no flag; no intermediate merge (Scope 6; Q8; Q11).
8. **Verification**: unit, integration (never-skipped AC3 fixture), web Vitest, CI ffmpeg already present (R5), AC12 browser evidence on Compose and home cluster, AC5 manual listening, Size L three-axis review (brief Closing bar).

**Out of scope** (ticket + rulings):

- Video transcoding, surround audio, external players, a stopgap for long movies before this ships.
- MP4 stss/stts or other container index readers (Q2); native HLS (Q7); EXT-X-MEDIA subtitle renditions (Q5); operator-tunable timing knobs (Q8); queue/fairness for a third concurrent movie (Q9).
- nginx / home-cluster manifests / Compose / `Dockerfile.api` changes unless a later item-6 ruling cites a failing AC (Q8).
- `Features:LocalPlay`, secrets, DB schema, anything outside the authorized file envelope in `brief.md` Plan decisions.
- Anything else is a follow-up issue, not a finding in this round. File a follow-up only for Critical, High, or broken behaviour; otherwise `noted, no ticket`.

**Precedence**: Ticket *Scope & Technical Design* 1–7 and AC1–AC13 are approved authority (`PRODUCT.md` §3). Brief Q1–Q11 and `CONCLUSIONS.md` govern plan boundaries. Scope 6 replaces DEV-572 Q1/Q2. Quill invents no decisions. Spec Kit PR remains `specs/**` only. No structural owner checkbox.

**Dependencies**: Existing stream/auth envelope (`StreamEndpoints.cs`); audio probe/`ProbeSelection.NeedsConversion`; `IProcessRunner`; options section and scratch root; concurrency gate; media-chrome player; Playwright harness at `web/e2e/` (R6). New npm dep: `hls.js` (Scope 4). No new NuGet. No new project/layer.

## Domain vocabulary *(mandatory — spec-local clarification of existing ticket/brief meanings only)*

**HLS converted playback**
Server-generated VOD HLS with fMP4 segments for a movie whose selected audio is AC3, E-AC3, or DTS: video stream-copied, audio AAC stereo, playlist complete from first response, conversion starting at the viewer’s position.
_Avoid_: whole-file MP4 conversion; treating this as LocalPlay; writing into the library

**Direct playback**
Existing range stream of the primary library file for AAC/MP3/Opus/Vorbis (and today’s behaviour for other non-conversion cases), discovered when the HLS playlist responds 409 "direct play".
_Avoid_: loading hls.js on this path; probing on browse via a details DTO field

**Source version**
Identity of a primary media file for caches, sidecars, and HLS directories: full SHA-256 of an unambiguously encoded stable tuple of server-resolved path, byte size, and UTC mtime; audio ordinal is a separate media-key component (brief C4).
_Avoid_: persisting codec on the movie row; schema change; weak or truncated digests

**Canonical init**
The stable init segment that belongs to one source version and selected audio ordinal; a run publishes media only after its init matches that canonical init (brief C5).
_Avoid_: treating each run’s init as independently publishable without validation

**Usable Cues index**
Matroska/WebM Cues that pass Q1 bounds (DocType, SeekHead hop, TimecodeScale/Duration, video CueTrack, size/EOF bounds, first cue ≤1 s, gaps ≤20 s). Unusable → scan fallback.
_Avoid_: claiming AC1’s no-whole-file-read promise for index-less files before preparation completes

**Preparing**
Player state while the playlist answers 503 (index scan in flight or not yet ready); copy: "Preparing this movie. This can take a minute."
_Avoid_: using Preparing for segment waits (those reuse Loading); endless Loading on hard failure

Consumed vocabulary (already in use; not redefined): media-chrome, folder authorization, scratch, concurrency gate, LocalPlay, ProblemDetails / problem types, contract chain.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Hear sound quickly for unsupported browser audio (Priority: P1) 🎯 MVP

A viewer plays a movie whose selected audio is AC3, E-AC3, or DTS and gets picture and audible sound within 10 s, with full duration shown immediately and video not re-encoded.

**Why this priority**: Ticket intent and AC1, AC3, AC6.

**Independent Test**: After proof task (T002) and Build, play movie 959 (and R7 AC3/DTS samples when IDs land) on Compose and home cluster; confirm timings, duration, decoded audio bytes > 0, and ffprobe evidence of stream-copied video.

**Acceptance Scenarios**:

1. **Given** movie 959 with an empty conversion cache, **When** the viewer presses play, **Then** picture and sound start within 10 s and full duration is shown (AC1, AC3).
2. **Given** an AC3 movie and a DTS movie with usable Cues (`pending recon` R7 IDs), **When** each is played the same way, **Then** they also meet AC1–AC3 (AC4).
3. **Given** produced segments, **When** inspected with ffprobe, **Then** video is stream-copied (not re-encoded) (AC6).

---

### User Story 2 - Seek without waiting for earlier parts (Priority: P1)

A viewer seeks anywhere, including into not-yet-converted ranges, and with ±10 s keys, and resumes with picture and sound within 5 s; seeking back reuses kept segments.

**Why this priority**: AC2; Scope 3; Q3/Q4.

**Independent Test**: Browser seeks on movie 959; integration seek-past-frontier on the AC3 fixture; unit scheduler rules for restart/pre-roll.

**Acceptance Scenarios**:

1. **Given** an HLS movie playing, **When** the viewer seeks to an unconverted position or uses ±10 s, **Then** picture and sound resume within 5 s (AC2).
2. **Given** segments already on disk, **When** the viewer seeks back, **Then** those segments are reused without regenerating from scratch (Q4).
3. **Given** a listed segment that is missing, **When** it is requested, **Then** it is regenerated (never 404 for a listed segment) (Q4).

---

### User Story 3 - Keep supported audio on the direct path (Priority: P1)

A viewer plays AAC/MP3/Opus/Vorbis movies with today’s startup and seeking; the player never loads hls.js on that path.

**Why this priority**: AC7.

**Independent Test**: Playlist returns 409 direct play; Vitest asserts no dynamic hls.js import; browser baseline on an AAC movie (`pending recon` R7).

**Acceptance Scenarios**:

1. **Given** selected audio is AAC, MP3, Opus, or Vorbis, **When** the player requests the HLS playlist, **Then** it receives 409 direct play and uses the existing range stream (Q6, AC7).
2. **Given** that direct path, **When** the player loads, **Then** hls.js is not imported (Q7, AC7).

---

### User Story 4 - Subtitles and controls stay correct (Priority: P1)

Subtitles, subtitle delay, volume, and other existing controls work as today on the HLS path, including after seeks; timeline equals source time so the player applies no HLS offset.

**Why this priority**: AC8; Q5; R1.

**Independent Test**: Vitest subtitle-delay survives seek on hls.js path; proof task (T002) P4; AC12 browser checks.

**Acceptance Scenarios**:

1. **Given** an HLS movie with subtitles, **When** the viewer plays from the start and after a seek, **Then** cues align within one frame of the raw path and delay still applies (AC8, Q5).
2. **Given** existing controls (volume, speed, fullscreen, subtitle picker), **When** used during HLS playback, **Then** they behave as today (Scope 4, AC8).

---

### User Story 5 - Preparing, errors, silence, and limits (Priority: P1)

Index-less preparation shows Preparing then proceeds; conversion failure shows Error; leaving stops ffmpeg within 30 s with no partials; scratch and concurrency limits hold; pause/leave/return and >60 min resume still play without proxy timeouts.

**Why this priority**: AC9–AC11, AC10; Q2, Q4, Q9.

**Independent Test**: Unit scheduler/idle/eviction; integration cleanup with `FakeTimeProvider`; browser Preparing/Error paths; process check 30 s after leave.

**Acceptance Scenarios**:

1. **Given** a file without a usable Cues index, **When** the playlist is requested, **Then** after at most 10 s wait the API may answer 503 + Retry-After 5 and the player shows Preparing, re-fetching every 5 s up to 15 min (Q2, Q7).
2. **Given** a failed run or fatal 4xx/500, **When** retries are exhausted, **Then** the player shows Error, never endless Loading/Preparing (AC11).
3. **Given** the viewer leaves an HLS movie, **When** 30 s have passed, **Then** no ffmpeg remains for that movie; failed runs leave no partials; scratch stays within 20 GiB / 60 min idle / 2-concurrent rules (AC10, Scope 7).
4. **Given** pause, leave/return, or resume after more than 60 min, **When** playback continues, **Then** it still plays and no request fails with a proxy timeout (AC9).

---

### User Story 6 - Proof-first then remove whole-file conversion (Priority: P1)

Proof task (T002) P1–P5 pass on movie 959 before production code; after the HLS path is green, whole-file conversion is removed in the same PR.

**Why this priority**: Q11; Scope 6.

**Independent Test**: Written proof task (T002) report; Build PR contains HLS path and removes whole-file Prepare/OpenRead and obsolete settings keys.

**Acceptance Scenarios**:

1. **Given** no production HLS code yet, **When** proof task (T002) runs, **Then** P1–P5 pass and the report pins the ffmpeg flag set (Q11; brief/CONCLUSIONS "T001 proof" = tasks.md T002).
2. **Given** HLS path green, **When** the Build PR is prepared, **Then** whole-file conversion and its settings keys are gone with no feature flag and no intermediate merge (Scope 6, Q8, Q11).

### Edge Cases

- Unusable Cues / non-MKV → scan + Preparing; AC1 timing does not apply until prepared (Q2).
- Gate full for a third movie → playlist may still return; segments 503; Loading then Error when retry budget ends — recorded risk, not a defect (Q9).
- Mismatched init across runs → run fails; problem response (Q3).
- Listed but missing segment → regenerate, never 404 (Q4).
- Unauthorized / invisible movie → shared `/problems/stream-not-found` 404 indistinguishable from out-of-range; no process started; temporary/pre-roll/sidecar and cross-movie paths never leak bytes (Scope 5; brief C1, C10).
- Authorization failure on media → player Error without a retry stall (brief C1).
- Old deployed settings still carrying removed whole-file keys → binding tolerates them (Q8).

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: System MUST deliver AC3/E-AC3/DTS movies via HLS fMP4 with video stream-copied and audio AAC stereo (Scope 1; AC1, AC6).
- **FR-002**: System MUST return a complete VOD playlist on first successful playlist response, with segment boundaries from the keyframe index and full duration visible to the player (Scope 2; AC3).
- **FR-003**: System MUST start conversion at the viewer’s keyframe and MUST NOT make seeks wait for earlier unconverted parts (Scope 3; AC2).
- **FR-004**: System MUST read usable Matroska Cues via an in-repo EBML reader (no new NuGet) with Q1 element set and bounds; unusable index or non-MKV MUST use the one-time ffprobe scan + scratch sidecar path (Q1–Q2).
- **FR-005**: System MUST run one continuous ffmpeg conversion per active position (pre-roll discard; Q3 stop/start rules) through `IProcessRunner` only; owned tree stop MUST escalate forcefully if needed and await observed exit before releasing the slot or deleting staging, within the AC10 30 s leave bar; startup MUST verify writer isolation/shutdown and wipe the media tree before traffic (sidecars excluded by path) (Q3, Q11; brief C3).
- **FR-006**: System MUST retain and reuse final-named segments under the Q4 layout/idle/eviction/startup-wipe rules with full SHA-256 source-version identity, version revalidation on publish/reuse, and global scratch accounting (brief C4); serve only app-generated final files for the authorized movie/source/audio; regenerate listed missing segments (Q4; Scope 5, 7).
- **FR-007**: System MUST expose `GET /api/movies/{id}/stream/hls/index.m3u8`, `.../init.mp4`, and `.../hls/{segment:int}.m4s` with today’s folder authorization validated independently on each GET and the Q6 status/content-type contracts; every non-2xx from the `hls/` routes and the stream-route 409 MUST be RFC 7807 `ProblemDetails` with `traceId` using exactly this catalog (CONCLUSIONS.md Ledger M1; brief C10): `/problems/stream-direct-play` (`409`, `Direct play`), `/problems/stream-hls-required` (`409`, `HLS required`), `/problems/stream-preparing` (`503`, `Preparing`), `/problems/stream-busy` (`503`, `Stream busy`), `/problems/stream-generation-failed` (`500`, `Stream generation failed`), `/problems/stream-not-found` (`404`, `Stream not found`); both 503 types MUST carry `Retry-After: 5`; folder-hidden and out-of-range MUST share the same 404 type without leaking visibility; any new exception type MUST be mapped only in the single `IExceptionHandler`; existing `GET .../stream` for conversion codecs MUST return 409 HLS required; titles/detail are display-only (Q6; Scope 5; Analyze D1; brief C1, C10).
- **FR-008**: Player MUST discover path at play time (playlist first): 200 playlist is text → hls.js; named direct-play 409 → direct; named preparing 503 → Preparing with Q7 retry/cap; fatal/auth → Error. Non-2xx JSON MUST use generated `ProblemDetails` and branch on `type` + `status` + request context (never title/detail). Discovery, every hls.js reload, and every init/fragment request MUST stay same-origin with ambient same-origin credentials (no credential header; no cross-origin credentials). hls.js MUST be exact-pinned (≥14 days old) and dynamically imported only after 200 (Q7; R3; brief C1, C10).
- **FR-015**: System MUST treat one canonical init per source version/audio ordinal; validate a run’s init before publishing that run’s media; keep a complete first playlist (which may reference the canonical init before it exists); clear failed-run partials and return generation-failed 500 to failed dependents while keeping previously validated output eligible; advance each run’s frontier from the keyframe end of its highest contiguous finalized segment, seeded at run start, with stale progress unable to advance it; keep Q9 a–e with no seek debounce (brief C5).
- **FR-009**: Subtitles MUST remain on today’s non-HLS path (R1); HLS timeline MUST equal source time (`-copyts`; segment 0 at 0) with no player offset (Q5; AC8).
- **FR-010**: System MUST keep AAC/MP3/Opus/Vorbis on the direct path with no regression to startup/seeking (AC7).
- **FR-011**: System MUST enforce 2 concurrent runs+scans, 60 min idle, 20 GiB scratch; stop ffmpeg within 30 s of leave; leave no partials on failure (Scope 7; AC10; Q9).
- **FR-012**: System MUST remove whole-file conversion in the same delivery PR after HLS is green (Scope 6; Q11).
- **FR-013**: Proof task (T002) MUST pass P1–P5 on movie 959 before production HLS code (Q11; brief/CONCLUSIONS "T001 proof" = tasks.md T002).
- **FR-014**: Verification MUST include AC13 unit/integration coverage, AC12 browser evidence on Compose and home cluster with decoded audio bytes > 0, and AC5 manual listening at four positions (brief Closing bar; Q10).

### Key Entities

- **Keyframe index**: Ordered keyframe times (from Cues or scan sidecar) used to build the VOD playlist.
- **HLS run**: One continuous ffmpeg process for a movie/audio ordinal starting at a keyframe, producing init + segments into the segment store; frontier is the keyframe end of its highest contiguous finalized segment, seeded at run start (brief C5).
- **Segment store directory**: Scratch tree keyed by SHA-256 source version and audio ordinal holding `init.mp4` and `seg-<n>.m4s`; global reservations account for temp/final bytes and at most one in-flight segment beyond the 20 GiB cap (brief C4).
- **Scan sidecar**: Persistent scratch artifact of a key-packet scan, keyed by source version; survives restart and idle cleanup of media segments; never served as media bytes (brief C1).

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: On home cluster with empty cache, movie 959 shows picture and plays sound within 10 s of play (AC1).
- **SC-002**: Seeks (including unconverted targets and ±10 s) resume with picture and sound within 5 s (AC2).
- **SC-003**: Full duration is visible from the start of playback (AC3).
- **SC-004**: One AC3 and one DTS sample with usable Cues also meet SC-001–SC-003 once R7 IDs are known (AC4).
- **SC-005**: No audible gap/repeat/drop at joins; A/V stays in sync at start, middle, last 10 min, and after a seek (AC5 manual record).
- **SC-006**: Video is not re-encoded (AC6).
- **SC-007**: Supported-audio movies match today’s direct startup/seeking; hls.js not loaded (AC7).
- **SC-008**: Subtitles, delay, and controls work as today including after seeks (AC8).
- **SC-009**: Pause/leave/return and >60 min resume continue to play; no proxy timeout failures (AC9).
- **SC-010**: Within 30 s of leaving, no ffmpeg remains for that movie; no partials on failure; scratch limits hold (AC10).
- **SC-011**: Conversion failure surfaces Error, never endless Loading/Preparing (AC11).
- **SC-012**: Browser evidence on home cluster and Compose shows decoded audio bytes > 0 (AC12).
- **SC-013**: Unit tests cover codec routing and playlist building; integration test with AC3 fixture covers first play, seek, and cleanup and is never skipped (AC13).
- **SC-014**: Proof task (T002) report records P1–P5 pass before production code (Q11; brief/CONCLUSIONS "T001 proof" = tasks.md T002).
- **SC-015**: Closing bar: applicable harness gates green (honest SKIPPED/N/A never reported as PASS); Size L axis reports present with dispositions; unresolved Critical/High or frozen-AC/gate/trust-boundary failures block (brief Closing bar).

## Assumptions

- Preparing copy and two-round review cap as logged in `ASSUMPTIONS.md` (`[assumed]`).
- R7 library IDs and R6 home-cluster e2e targeting mechanism remain `pending recon` until pickup resolves them for AC12 targeting; they do not invent sample IDs or a new harness and no longer block plan freeze (Analyze D5).
- R2 is closed (informational); routing still uses today’s selection rule.
- Exact `hls.js` version is chosen at implement time under Q7’s “exact pin, ≥14 days old” rule (not invented here).
- Existing authentication/session model on same-origin media requests continues to authorize HLS discovery, reload, init, and fragment URLs with ambient credentials (R3; brief C1).
- Brief C1–C10 plan-challenge amendments are authoritative for how Build meets Scope/AC; R6/R7 remain `pending recon` before their T021 targets (Analyze D5; C6).
