# DEV-575 grill brief

Patron closed the Phase 2 step 1 grill after 11 of 12 questions, on 2026-11-28. DEV-575 is Size L (bug type). It has no `ui:` tag, so no Palette design step. The player gains one Preparing state whose copy is logged `[assumed]`. Evidence is pinned to `feature/575-spec`, branched from `e1649d533018ee7311144c8c3953895c8cfcb0e2`. Authority, in order: the DEV-575 ticket text (*Scope & Technical Design* items 1–7, AC1–AC13), `specs/PRODUCT.md`, the constitution, and the Patron rulings in `CONCLUSIONS.md` Q1–Q11. Facts come from `recon-DEV-575`. No owner checkbox: Patron raised no `blocked: structural` and made no YouTrack change. The ticket's Scope 6 replaces the DEV-572 rulings Q1 (no HLS, no start offset, no `hls.js`) and Q2 (completed MP4).

**Plan freeze is blocked on recon items R1–R7 (below).** Quill may draft spec and plan structure, but the files and tests that depend on R1–R7 stay marked `pending recon` until Wisp answers them.

## Frozen scope

Deliver HLS with fMP4 segments for movies whose selected audio is AC3, E-AC3 or DTS. Video is stream-copied, and audio becomes AAC stereo. The VOD playlist is complete from the first response and built from the file's keyframe index. Conversion starts at the viewer's position, and seeks never wait for earlier parts. The player keeps media-chrome and its controls and uses `hls.js` for HLS movies. Whole-file conversion is removed in the same PR. Limits stay: 2 concurrent, 60 min idle, 20 GiB scratch, nothing written to the library, no schema change. Direct-play codecs (AAC, MP3, Opus, Vorbis) are unchanged.

In scope: the T001 browser proof, the Matroska Cues reader, the scan fallback with sidecar, the playlist builder and codec routing, the segment store and run scheduler, three new routes plus the 409 on the stream route, the contract chain, the web player, removal of the whole-file path, unit, integration and web tests, a CI ffmpeg step if R5 needs it, and integrated acceptance on the home cluster and Compose.

Out of scope (ticket): video transcoding, surround audio, external players, a stopgap for long movies before this ships. Also out of scope (rulings): MP4 stss/stts or other container index readers (Q2), native HLS (Q7), EXT-X-MEDIA subtitle renditions (Q5), operator-tunable timing knobs (Q8), a queue or fairness for a third concurrent movie (Q9). Anything else is a follow-up issue, not a finding in this round. File a follow-up only for Critical, High or broken behaviour, otherwise record `noted, no ticket`.

## Closing bar and round cap

- **Round cap:** two review-and-remediation rounds. At the cap, send residual blockers to Bernstein. A standing `chain` ruling governs if one exists. `[assumed]` (Keel closure default, DEV-572 precedent; logged in ASSUMPTIONS.md).
- **Closing bar:** all applicable harness gates are green: build, tests, Roslyn, complexity at 15 and refactor at 6, InspectCode, format, mutation where applicable, web gates and contract drift. No gate is skipped (a skipped gate is not a pass, CLAUDE.md). The T001 proof report shows P1–P5 passed. AC1–AC13 evidence is present, including AC12 browser evidence on both the home cluster and Compose with decoded audio bytes above zero, and the AC5 manual listening record at four positions. All three Size L axis reports (Sentry Risk, Ledger Standards, Compass Spec) are present, with an explicit disposition for each finding. Any unresolved Critical or High finding blocks. So does any unresolved finding that fails a frozen AC, a required gate, or the Scope 5 trust boundary (folder authorization; only app-generated files served), whatever its severity.
- Phase 2 step 1 closure records the grill only. Gate 1, T001 proof, implementation, integrated acceptance and code review remain separate stages.

## Grill record (all answers; full rulings and bases in CONCLUSIONS.md)

| Q | Topic | Ruling (short) | 2.3 items |
|---|---|---|---|
| Q1 | Keyframe index reader | Our own minimal EBML/Matroska Cues reader in `LamuFlix.Infrastructure/Streaming`, no NuGet. It reads by seeking: EBML DocType, Segment base, SeekHead (one chained hop), Info (TimecodeScale default 1000000, Duration), Tracks (primary video), Cues (CueTime per video CueTrack). Bounds: Cues at most 32 MiB, no element past EOF. Unusable index: no Cues entry or wrong ID, no video cue, first cue after 1 s, a gap or tail gap over 20 s, no Duration. | 1 |
| Q2 | No usable index or non-MKV | Single fallback: a one-time ffprobe key-packet scan via `IProcessRunner`. It is deduplicated per source version and takes a slot in the same 2-slot gate. The result is a sidecar in scratch, keyed by source version (path, size, mtime). It survives restart and idle cleanup, and goes on a version change or last in eviction. Cues results are cached in memory only. The playlist waits 10 s, then answers 503 + `Retry-After: 5` (Preparing). AC1/AC4 movies are MKVs with usable Cues. Index-less files must meet AC2, AC3 and AC5–AC11 once prepared. | 4, 5 |
| Q3 | ffmpeg run model | One continuous run from the viewer's keyframe; no per-segment runs. Segment i = [kf_i, kf_i+1), TARGETDURATION = ceil(max). hls muxer fMP4, `-c:v copy`, `-start_number i`, input `-ss kf_i`, `-copyts`, temp_file; ffmpeg's own playlist is only a completion signal. Seek join: pre-roll one keyframe early and discard that segment. One init per movie, and a mismatched init fails the run. No DISCONTINUITY; VOD + ENDLIST. Stop rules: 15 s with no request, or 300 s of film ahead of the highest request. A request within 120 s of the frontier, with no active run, restarts at the frontier. A request more than 30 s ahead of the frontier, or before the run start, starts a new run. A segment waits at most 20 s, then 503 + Retry-After. A failed run returns a problem response. | 4, 5 |
| Q4 | Retention and reuse | Layout `<scratch>/hls/<hashed source version>/<audio ordinal>/init.mp4, seg-<n>.m4s`. Only final-named files are served, never `*.tmp` or pre-roll. A directory goes 60 min after its last request when no run is active. Eviction at 20 GiB takes least-recently-requested directories first and never one with an active run. If only active runs remain, stop the one furthest ahead and trim beyond its requested range. The media tree is wiped on API start (sidecars are kept). A listed segment that is missing is regenerated, never 404. 404 means outside the playlist or not visible to the caller. | 4 |
| Q5 | Subtitle timing | Subtitles stay outside HLS on today's path, unchanged, with no new route or field. Segment 0 starts at 0 (EXTINF = kf_1) and segment n at kf_n. `-copyts` keeps currentTime equal to source time, so the player applies no offset. The proof measures a cue within one frame. Reopen Q5 if R1 shows subtitles ride in the stream response. | — |
| Q6 | Codec routing and discovery | Decided at play time: the player fetches the playlist first and gets 200, 409 problem "direct play" (then the range stream as today), or 503. Routes: `GET /api/movies/{id}/stream/hls/index.m3u8` (`application/vnd.apple.mpegurl`), `.../hls/init.mp4` (`video/mp4`) and `.../hls/{segment:int}.m4s` (`video/iso.segment`). They use today's folder authorization, relative URIs, and 500 problem on a generation failure. Existing `GET .../stream` for AC3/E-AC3/DTS answers 409 problem "HLS required". No details/playback DTO field. Problem types flow C# → openapi.json → types.ts. Audio track: today's selection rule. | 4 |
| Q7 | Player integration | hls.js always; native is not used (noted, no ticket). It attaches to media-chrome's video element via `attachMedia`/`loadSource`; teardown calls `destroy()` and clears src on unmount and on movie change. The player's own playlist fetch handles 409 (direct), 503 (Preparing, re-fetch every 5 s, 15 min cap then Error) and 200 (hand off to hls.js). Fragment/init retry on 503 and timeouts: 5 s delay, about 24 tries; 4xx/500 are fatal. Buffers: maxBufferLength 30, maxMaxBufferLength 60, backBufferLength 90; startPosition is today's resume position. hls.js is pinned exactly, at least two weeks old, and dynamically imported only after a 200. Existing Loading, Playing and Error states are reused; Preparing is new. | 1 (Scope 4) |
| Q8 | Config, deploy, observability | The existing options section, keys and defaults are reused; concurrency counts runs plus scans. New numbers are internal constants, driven in tests by `TimeProvider`. Options used only by the whole-file path are removed, and tracked settings files drop those keys; binding must tolerate an old key. No change to nginx, manifests or Compose; any later change needs a new item 6 ruling. Logging uses existing ILogger/OTel; the plan lists the events. | 6 |
| Q9 | Concurrent viewers, full gate | Runs are per movie, one per active position, and each takes a gate slot (cap 2). Segment rule: (a) on disk, serve with no gate; (b) covered by a run (start ≤ s, within 30 s of its frontier), wait 20 s; (c) free slot, start with pre-roll; (d) replace this movie's least-recently-requested run; (e) otherwise 503 + Retry-After 5. Stops apply per run. Ahead restarts never preempt another movie. The playlist, a written init and on-disk segments need no slot. A third movie sees Loading, then Error when the retry budget runs out. Recorded as a risk, not a defect. | 4 |
| Q10 | Fixtures and CI | Reuse the DEV-572 AC3 fixture if it is MKV with Cues and has at least 4 keyframes over at least 20 s. Otherwise generate one: 30 s, 320x180 testsrc + sine, H.264 with 2 s GOP, AC3, MKV with Cues, under 1 MB (cap 2 MB), synthetic so it falls under the repo licence, with its generation command kept beside it. The integration test must run in CI and is never skipped. A CI ffmpeg step is added if missing (item 6, AC13). Cleanup is tested with `FakeTimeProvider` and real ffmpeg, awaiting completion with no sleeps. AC12 uses the existing Playwright harness and test portal on both environments with `webkitAudioDecodedByteCount`. AC5 is a manual listening check. | 6 |
| Q11 | Proof-first, failure, removal | T001 is a throwaway proof on movie 959 in a real browser before any production code (P1–P5, below). Some failures can be fixed inside the spec; others escalate as `blocked: structural` (lists below). Whole-file conversion is removed in the same PR after the HLS path is green; no flag, no intermediate merge. | — |

Taste: Preparing copy "Preparing this movie. This can take a minute." `[assumed]` (Q2).

## Needs recon before plan freeze (route to Wisp via Bernstein)

- **R1** (Q5): how `web/` loads and renders subtitles today (route, track element or custom overlay, keyed on `video.currentTime`?), and where subtitle delay is applied.
- **R2** (Q6): cold and warm ffprobe audio probe time for movie 959 on the home cluster; whether the player offers an audio track choice today and, if so, its parameter.
- **R3** (Q7): how the web player authenticates the stream request today (cookie or header).
- **R4** (Q10): DEV-572 AC3 fixture path, size, container, whether it has Cues, keyframe count and duration.
- **R5** (Q10): whether the CI workflow that runs `LamuFlix.IntegrationTests` provides ffmpeg/ffprobe (and which workflow file), and how `StreamEndpointTests` treats a missing binary today.
- **R6** (Q10): where the Playwright e2e harness lives, how it targets the home cluster vs Compose, and whether it already reads `webkitAudioDecodedByteCount`.
- **R7** (Q10): library ids of one AC3 MKV and one DTS MKV with usable Cues (AC4), and one AAC movie for the AC7 baseline.

## Plan decisions

### Approach

The server owns one HLS delivery service that replaces whole-file conversion. It has four parts: keyframe source (Cues reader, then sidecar, then scan), playlist builder, segment store (layout, completeness, idle, eviction, startup wipe) and run scheduler (Q3/Q9 rules and gate). It reuses the existing audio probe and cache, `ProbeSelection.NeedsConversion` (`ac3`/`eac3`/`dts`, `StreamConversionInternals.cs:8-13`), `IProcessRunner` (`StreamConversionService.cs:269-273`), the options section and scratch root, and the concurrency gate. `StreamEndpoints.cs` stays limited to auth, resolution and dispatch. The web player decides at play time from the playlist response and lazy-loads hls.js.

### Files touched (existing, from recon; new names are Quill's to propose)

- `src/LamuFlix.Api/Endpoints/StreamEndpoints.cs` (`:27-90`): map the three `hls/` routes under the existing group, with the same folder authorization; the stream route gains 409 "HLS required" for conversion codecs.
- `src/LamuFlix.Core/Ports/IStreamConversionService.cs`: whole-file `PrepareAsync`/`OpenReadAsync`, result and lease types removed, replaced by the HLS port in the same Core layer (no new layer or project).
- `src/LamuFlix.Infrastructure/Streaming/StreamConversionService.cs`, `.Probe.cs` and `StreamConversionInternals.cs`: probe kept; whole-file convert/publish, reattachment grace and wall-clock timeout removed.
- `src/LamuFlix.Infrastructure/Streaming/StreamingServiceCollectionExtensions.cs` (`:15-32`): DI registration and options; removed keys dropped.
- New files in `src/LamuFlix.Infrastructure/Streaming/` for the Cues reader, scan fallback and sidecar, playlist builder, segment store and run scheduler. No new folder at the top level.
- `tests/LamuFlix.UnitTests/Streaming/StreamConversionServiceTests.cs`: whole-file tests (`:111-134` conversion, `:413-541` cancel, reattach and grace) replaced by HLS equivalents where the behaviour lives on; probe and selection tests (`:40-64`) kept. New unit test files go beside it.
- `tests/LamuFlix.IntegrationTests/StreamEndpointTests.cs`: the AC13 integration test, with the fixture per R4.
- `web/src/api/openapi.json` and `web/src/api/types.ts`, regenerated only, never hand-edited.
- The web player component(s) and `web/src/features/playback/streamSource.ts` (DEV-572 consumer), with Vitest tests; exact files per R1 and R3.
- `web/package.json` and lockfile: `hls.js`, exact pin (Scope 4).
- Tracked settings files that carry removed keys (`appsettings*.json`, `docker/api.settings.example.json`), Q8 item 6.
- CI workflow file only if R5 shows no ffmpeg (Q10, item 6).
- Not touched: nginx, home cluster manifests, Compose, `Dockerfile.api` (Q8); `PlaybackEndpoints.cs`, `PlayMovieCommandHandler.cs`, `PlayRequestBoundary.cs` and `Features:LocalPlay` (recon §LocalPlay boundary); DB schema.

### Charter §2.3 summary

Item 1 (dependency): `hls.js`, approved by Scope 4 (Q7); no NuGet (Q1). Item 2 (architecture): none; the work goes in the existing Core and Infrastructure layers. Item 3 (schema): none (Scope 7). Item 4 (API shape): three routes, plus 409 and 503 + Retry-After and 500 problem types, ruled in Q2, Q3, Q4, Q6 and Q9. Item 5 (process): ffmpeg and ffprobe only through `IProcessRunner`, with structured arguments and server-resolved input; LocalPlay untouched (Q2, Q3). Item 6 (file scope): settings files that drop keys (Q8) and a CI workflow if R5 requires it (Q10).

### Test strategy

- **Unit** (AC13): EBML/Cues reader on synthetic byte arrays: Cues at start and at end with chained SeekHead, missing Cues, no video cue, oversize gap, truncated element, 1–8 byte VINTs, unknown size, non-default TimecodeScale, multi-CueTrackPositions, cues out of order or duplicated. Playlist builder: segment 0 at 0, segment n at kf_n, tail to Duration, TARGETDURATION, VOD + ENDLIST, relative URIs. Codec routing: ac3/eac3/dts go to HLS (stream route 409); aac/mp3/opus/vorbis go direct (playlist 409); other codecs keep today's behaviour. Scan fallback: parsing with a stubbed `IProcessRunner`, sidecar round trip and invalidation. Scheduler: Q9 rules a–e, Q3 stop rules, Q4 eviction order and startup wipe, all on `FakeTimeProvider` with a fake gate and runner.
- **Integration** (AC13): AC3 fixture with real ffmpeg covering first play, seek past the frontier, and cleanup. Silence and idle are driven by `FakeTimeProvider`, and the test awaits the run's completion signal (no sleeps). Asserts: no child process, no `*.tmp` or pre-roll files, directory gone after 61 min, a failed run leaves no partials, unauthorized requests start no process. It runs in CI and fails clearly if ffmpeg is missing.
- **Web** (Vitest + RTL): 200 attaches hls.js; 409 sets direct src; 503 shows Preparing, then proceeds; a fatal error shows Error; unmount and movie change call destroy; the direct path never imports hls.js; subtitle delay survives a seek on the hls.js path.
- **Browser** (AC12): Playwright on the home cluster and Compose through the test portal, on movie 959 and the R7 AC3/DTS/AAC movies. Covers AC1–AC4 and AC7–AC9 assertions, decoded audio bytes and frames above zero, and currentTime advancing across three joins. AC5 is a manual listening check near the start, in the middle, in the last 10 min and after a seek. AC6 (no re-encode) is checked by ffprobe of produced segments in T001 and at acceptance. AC10 is checked with process and scratch checks 30 s after leaving.

### Gate expectations

Complexity of at most 15 at implement and at most 6 at refactor: keep the EBML reader and scheduler rules as small private helpers and guard clauses, never suppressions. Roslyn, InspectCode and format gates clean on changed `.cs` files. Mutation ≥ 80% on the new streaming code (the reader, playlist builder and scheduler rules are pure and should mutate well). Web lint, typecheck, Vitest and build gates. Contract drift check is green after regenerating `openapi.json` and `types.ts`. Dependency scan covers the new `hls.js`.

### Task ordering constraints

1. **T001 proof gate**, on movie 959 on the home cluster: real ffmpeg in the API pod, real Chrome with hls.js via the test portal, throwaway tooling, outputs in the private artifact dir. Production code waits for it. The proof report pins the ffmpeg flag set. Checks:
   - P1: each segment's first video pts equals its keyframe within 1 ms.
   - P2: the init from the 0 s run and the 1200 s run are decode-equivalent.
   - P3: decode at 0, 5400 and 9000 s with decoded bytes and frames above zero, AC1/AC2-shaped timings, and cold time-to-first-segment.
   - P4: subtitle cue timing within one frame from 0 and after a seek.
   - P5: audio continuity within 21.3 ms at three in-run joins and the run join, A/V offset unchanged, no audible artifact.

   Fixable inside the spec (Patron rules, brief amended): ffmpeg flags, the segment-muxer fallback, longer pre-roll, init normalization, hls.js config, an explicit offset instead of segment 0 at 0.

   Escalates as `blocked: structural` (the Builder stops): HEVC Main 10 in fMP4 not decodable through MSE in Chrome; AC5 not attainable after the in-spec remedies; AC1 or AC2 not attainable without changing a limit or the delivery method; any write outside scratch or any schema change.
2. Keyframe source (Cues reader, scan fallback, sidecar) ∥ playlist builder with codec routing.
3. Segment store and run scheduler (Q3, Q4, Q9).
4. Routes, the 409 and 503 contracts, the stream-route 409, OpenAPI.
5. Regenerate `types.ts`. Web work must not start before this step (contract chain).
6. Web player: hls.js, states, tests.
7. Remove the whole-file path and its settings keys, after steps 2–6 are green and before review (Scope 6).
8. Integration test (AC13), plus the CI ffmpeg step if R5 requires it.
9. Deployment check (no change expected, Q8).
10. Integrated acceptance on both environments (AC1–AC12), then code review with all three axes.
