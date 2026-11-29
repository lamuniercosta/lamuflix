# DEV-575 Conclusions (Patron rulings)

## Already decided by ticket text (cited, not re-ruled)
- HLS fMP4, video copy, AAC stereo: Scope 1. hls.js approved npm dep: Scope 4. Playlist and segment routes under `/api/movies/{id}/stream`, same folder auth, only app-generated files: Scope 5. Whole-file conversion removed, replaces DEV-572 Q1/Q2: Scope 6. Limits 2 concurrent / 60 min idle / 20 GiB, nothing in library, no schema change: Scope 7.

## Q1 - Keyframe index reader (charter 2.3 item 1)
Ruling: own minimal EBML/Matroska Cues reader in `LamuFlix.Infrastructure/Streaming`; no new NuGet package.
- Basis: Scope 2 (no whole-file read with a usable index) and AC1; ticket evidence shows a small parser read 1888 cues in 0.18 s; only `hls.js` is an approved new dependency (Scope 4), and no .NET package was proposed.
- Element set and bounds per Keel A1: EBML DocType matroska/webm; Segment data base; SeekHead (one chained hop); Info TimecodeScale (default 1000000) and Duration; Tracks video TrackEntry (same track as primary video today); Cues CueTime per video CueTrack. Skip other elements by size; reject Cues over 32 MiB or any element overrunning EOF.
- Unusable index (routes to Q2 path): no Cues seek entry or wrong ID; no video-track cue; first cue over 1 s; any cue gap or tail-to-Duration gap over 20 s; no Duration (ffprobe duration fallback allowed only without a whole-file read).

## Q2 - No usable index and non-MKV containers (charter 2.3 items 4, 5)
Ruling: one-time keyframe scan is the single fallback for any file without a usable Cues index; no MP4 stss/stts reader in this ticket.
- Basis: ticket Open question 2 offers scan-with-preparing; PRODUCT 2 (no speculative work, container mix unmeasured); a later container reader plugs into the same keyframe-source seam as a follow-up if data warrants (noted, no ticket).
- Scan runs ffprobe (key packets of the primary video stream) through the existing `IProcessRunner`, never `Process.Start` directly; deduplicated per source version and counted against the same 2-concurrent gate as conversion (Scope 7). Result cached as a small sidecar in the scratch directory keyed by source version (path, size, mtime); survives restart, no schema change, evicted on version change or under the 20 GiB cap oldest first. MKV Cues results cached in memory only.
- API (item 4): playlist GET waits up to 10 s for a running scan, then returns 503 with `Retry-After: 5`, no body; other failures return the standard problem response (AC11). No new DTO field. Player retries the manifest on 503 with a Preparing message; any non-503 failure shows the error.
- Test selection: AC1/AC4 movies are MKVs whose Cues pass Q1 (Scope 2 limits the no-whole-read promise to usable-index files); index-less files must meet AC2, AC3, AC5-AC11 once prepared. AC13 AC3 fixture carries Cues; scan fallback unit-tested with a stubbed `IProcessRunner`.

## Q3 - ffmpeg run model (charter 2.3 items 4, 5)
Ruling: one continuous ffmpeg run per movie (source version + audio track), started at the viewer's keyframe; not one run per segment.
- Basis: AC5 and ticket Open question 3 (per-segment runs restart the AAC encoder at every join); ticket timing table (60 s of film in about 2-3 s) keeps AC2 with a restart.
- Boundaries: playlist segment i = [kf_i, kf_i+1), TARGETDURATION = ceil(max interval); hls muxer fMP4, `-c:v copy`, `-start_number i`, input `-ss kf_i`, `-copyts`, temp_file. Server serves only its own precomputed VOD playlist with ENDLIST, no EXT-X-DISCONTINUITY. First task is a proof that produced boundaries equal the keyframe list (movie 959 and AC3 fixture) and that init segments from runs at 0 s and mid-film are decode-equivalent; segment-muxer `-segment_times` is the fallback if the proof fails. Mismatched init fails the run.
- Seek joins: new run starts one keyframe early as pre-roll and discards that segment; audible artifact at joins revisits pre-roll length, not the run model.
- Stop/start: one run per movie, shared by viewers, one gate slot (as a scan). Restart at a requested segment more than 30 s of film ahead of the frontier or before run start; stop when 300 s of film ahead of highest request; restart at frontier when a request comes within 120 s and no run is active; stop after 15 s with no playlist/segment request (AC10). All ffmpeg via `IProcessRunner`.
- API (item 4): segment GET waits at most 20 s; if not ready or gate full, 503 with `Retry-After` (same contract as Q2); failed run returns the standard problem response and the player shows the error (AC9, AC11).

## Q4 - Segment retention and reuse (charter 2.3 item 4)
Ruling: keep complete segments and reuse them on any later request including seek back; delete a movie's segment directory 60 min after its last request with no active run; wipe the HLS media tree on API start; evict least-recently-requested directories first at 20 GiB, never one with an active run.
- Basis: Scope 7 (limits unchanged, nothing in library), ticket Open question 4, AC9, AC10, Q3 (a segment on disk is served without a run).
- Layout: `<configured scratch>/hls/<hashed source version>/<audio ordinal>/init.mp4, seg-<n>.m4s`; only a final-named file is served, `*.tmp` and the discarded pre-roll segment never are. Idle is per directory from the last playlist/init/segment request (in memory). Scan sidecars survive idle cleanup and restart, and go on source version change or last in eviction.
- Over limit with only active runs left: stop the run furthest ahead of its highest request and delete its segments beyond the requested range; never exceed the limit by more than one in-flight segment.
- API (item 4): a listed but missing segment or init goes through the Q3 start/wait/503 rule, never 404. 404 only for an index outside the playlist or a movie/track the caller may not see (Scope 5 folder authorization).

## Q5 - Subtitle timing vs HLS timestamps (charter 2.3 item 4 not touched)
Ruling: subtitles stay outside HLS on their current path, unchanged; no EXT-X-MEDIA subtitle renditions, no new route or DTO field. HLS timeline equals source time so the player applies no offset.
- Basis: AC8, Scope 4 (keep current controls), Scope 5 (only playlist and segment routes approved), PRODUCT 2.
- Playlist segment 0 always starts at 0 (EXTINF = kf_1), absorbing any non-zero source start time; segment n starts at kf_n; all runs use `-copyts`, so seeks and run joins cannot shift subtitles. Proof task measures currentTime at a known fixture cue from 0 and after a seek, within one video frame of the raw path.
- Tests: playlist builder unit test with a non-zero first keyframe; web test that subtitle delay survives a seek on the hls.js path; AC12 browser check of sync and delay at start, middle, last 10 min and after a seek.
- needs recon (Keel to route via Conductor before plan freeze): how web/ loads and renders subtitles today and where subtitle delay is applied. If subtitles turn out to ride in the stream response, Q5 reopens.

## Q6 - Codec routing and HLS discovery (charter 2.3 item 4)
Ruling: decide at play time. The player requests the HLS playlist first; the server probes (cached per source version) and returns the playlist, or 409 problem with a stable direct-play type, after which the player uses the existing range stream unchanged. No details/playback DTO field.
- Basis: AC7 (direct codecs unchanged, one extra LAN round trip; probe result reused), Scope 5 (only playlist and segment routes approved), PRODUCT 2; a redirect cannot attach hls.js, a details field forces a probe on browse.
- Routes, all under the approved `/api/movies/{id}/stream` prefix with today's folder authorization, serving only app-generated files: `GET .../stream/hls/index.m3u8` (200 `application/vnd.apple.mpegurl`, 409 direct play, 503 + Retry-After, 404/auth as today); `GET .../stream/hls/init.mp4` (200 `video/mp4`, 503); `GET .../stream/hls/{segment:int}.m4s` (200 `video/iso.segment`, 404 outside playlist, 503 while not ready). Generation failure: 500 problem (AC11). Playlist URIs relative. Problem types flow through the contract chain (C# -> openapi.json -> types.ts).
- Existing `GET .../stream` for AC3/E-AC3/DTS returns 409 problem (HLS required); no raw E-AC3, no redirect. Whole-file PrepareAsync/OpenReadAsync removed (Scope 6).
- Audio track: same selection rule as today; HLS directory keyed by source version + audio ordinal. If a track choice exists today it uses the same parameter; none is added otherwise.
- needs recon (Keel via Conductor): cold/warm audio probe time on movie 959; whether the player offers an audio track choice today and its parameter.

## Q7 - Player integration (charter 2.3 item 1 covered by Scope 4)
Ruling: hls.js always for HLS movies; Chrome native HLS is not used in this ticket.
- Basis: Scope 4 (native only if it meets every AC; ticket evidence is maybe and untried; native gives no 503 retry control for AC9/AC11). Native as a later replacement: noted, no ticket (needs the full AC1-AC12 browser matrix with hls.js disabled on both clusters).
- media-chrome keeps its video element and controls; hls.js attaches via `attachMedia`/`loadSource`; teardown on unmount and movie change calls `hls.destroy()` and clears src (AC10 silence). The player fetches the playlist itself: 409 direct src, 503 Preparing and re-fetch after 5 s (15 min cap, then Error), 200 hands the URL to hls.js. Fragment/init retry on 503 and timeouts at 5 s delay, about 24 tries; 4xx/500 fatal. maxBufferLength 30, maxMaxBufferLength 60, backBufferLength 90; startPosition from today's resume position if any.
- hls.js pinned to an exact version at least two weeks old via the lockfile; dynamically imported only after a 200 playlist, so direct play never loads it (AC7, Vitest asserts).
- States: reuse existing Loading, Playing and Error states and copy; new Preparing state only while the playlist answers 503 (copy per ASSUMPTIONS Q2).
- needs recon (Keel via Conductor): how the web player authenticates the stream request today (cookie or header).

## Q8 - Configuration, deployment, observability (charter 2.3 item 6)
Ruling: reuse the existing conversion options section, keys and defaults (scratch path, 2 concurrent, 60 min idle, 20 GiB); concurrency now counts runs plus scans. New Q1-Q4 numbers stay internal constants driven in tests by an injected `TimeProvider`. No deployment file change expected.
- Basis: Scope 7 (limits stay), Scope intro (time-limit changes need owner approval, so no operator knobs), PRODUCT 2.
- Options used only by whole-file conversion are removed (Scope 6); where a removed key appears in a tracked settings file (`appsettings*.json`, `docker/api.settings.example.json`) that file is edited to drop it - forced by Scope 6, consistent with the DEV-572 Phase 5 treatment. Binding must tolerate the old key in a deployed config.
- nginx, home cluster manifests and Compose unchanged: requests answer within 20 s, under the 360 s limit; scratch volume and ffmpeg already present. Any deployment file change found necessary later needs a new item 6 ruling citing the failing AC.
- Observability: existing ILogger structured logging and OpenTelemetry wiring, no new dependency; events for index read, scan, run start/stop with reason, segment wait, gate full, eviction, idle cleanup, startup wipe, with movie id, source-version key, audio ordinal; ffmpeg failures log exit code and last stderr lines without paths beyond the scratch key or secrets.

## Q9 - Concurrent viewers and a full gate (refines Q3)
Ruling: runs are per movie, one per active position; each run takes a gate slot, global cap stays 2. Segment request rule: (a) on disk, serve with no gate; (b) covered by a run of this movie (start <= s, within 30 s of its frontier), wait up to 20 s; (c) free slot, start a run at s with pre-roll; (d) this movie holds a run, replace its least-recently-requested run; (e) else 503 + Retry-After 5.
- Basis: Scope 7 (cap 2), AC2/AC10 measured one viewer at a time on an empty cache; Q3 single-viewer behaviour is preserved by (d).
- Silence (15 s) and ahead (300 s) stops apply per run; a slot frees when ffmpeg exits. Ahead restarts take only a free slot and never preempt another movie.
- Playlist, init once written, and on-disk segments need no slot. A third movie with a full gate gets its playlist (Cues or sidecar) at once; init/segments answer 503 and the player shows the existing Loading state (Preparing stays playlist-only, Q2); the retry budget ends in Error (AC11).
- Risk recorded in the spec, not a defect: no queue, so a third concurrent movie may wait until a slot frees; no AC requires three concurrent movies.
- Tests: unit tests for rules a-e with fake gate and runner; integration test (AC13) stays single-viewer.

## Q10 - Test fixtures and CI (charter 2.3 item 6)
Ruling: AC13 integration test is required in CI and never skipped on a missing binary; reuse the DEV-572 AC3 fixture if it is MKV with Cues and at least 4 keyframes over at least 20 s, else add one generated fixture.
- Basis: AC13, AC12, AC4, CLAUDE.md (a skipped gate is not a pass).
- New fixture if needed: 30 s, 320x180 lavfi testsrc + sine, H.264 with 2 s keyframes, AC3 stereo, MKV with Cues, under 1 MB (cap 2 MB), synthetic so under the repo licence; generation command kept beside it. Bad/missing Cues covered by synthetic EBML byte arrays.
- If CI lacks ffmpeg/ffprobe, the plan adds an install step to the workflow that runs the integration tests: item 6 edit forced by AC13. Missing binary at run time fails with a clear message.
- Cleanup proved with `FakeTimeProvider` and real ffmpeg, awaiting the run's completion signal (timeout only as hang guard), no sleeps or polling; asserts no child process, no `*.tmp`/pre-roll files, then directory gone after 61 min; a failed run leaves no partial files.
- AC12: existing Playwright e2e harness against home cluster and Compose via the test portal; `webkitAudioDecodedByteCount > 0` and video frames > 0 (Web Audio analyser fallback), seeks and +/-10 s within 5 s, duration at start, subtitles visible, currentTime advancing across 3 joins. AC5 listening check is manual at the four positions, recorded in acceptance evidence.
- Unit test list per Keel A10 item 5 (EBML, playlist builder, codec routing, scan fallback, run scheduler) plus the Q1/Q2 cases.
- needs recon (Keel via Conductor, R4-R7): DEV-572 AC3 fixture facts; CI ffmpeg availability and workflow file; Playwright harness location and targeting; library ids of one AC3 and one DTS MKV with usable Cues and one AAC baseline movie.

## Q11 - Proof-first ordering and proof failure
Ruling: T001 is a throwaway proof on movie 959 (home cluster, real ffmpeg in the API pod, real Chrome with hls.js via the test portal), before any production code; artefacts live in the ticket's private artifact dir, never `src/`.
- Basis: ticket evidence (HLS playback never tried in a browser) and Scope intro (delivery method is the owner's).
- Pass outputs P1-P5 per Keel A11: P1 segment first video pts equals the playlist keyframe within 1 ms; P2 init from 0 s and 1200 s runs decode-equivalent (named fields); P3 Chrome plays at 0/5400/9000 s with decoded audio bytes and frames above zero, AC1/AC2-shaped timings, cold time-to-first-segment; P4 subtitle cue timing within one frame from 0 and after a seek; P5 audio continuity within one AAC frame at 3 in-run joins and the run join, A/V offset unchanged, no audible artifact. Report pins the final flag set.
- In-spec remedies (Patron rules, brief amended): ffmpeg flag changes, segment-muxer fallback, longer pre-roll, init normalization, hls.js config, explicit offset instead of segment-0-at-0.
- Escalate as `blocked: structural` on the spec PR (Builder stops): copied video (HEVC Main 10) not decodable through MSE/hls.js in Chrome; AC5 unattainable with video copy and AAC after in-spec remedies; AC1/AC2 unattainable without changing a limit or the delivery method; any write outside scratch or schema change.
- Whole-file conversion removed in the same PR, after the HLS path is green and before review; no flag, no intermediate merge (Scope 6). Kept: audio probe and cache, `ProbeSelection.NeedsConversion`, `IProcessRunner`, options section and scratch root, concurrency gate. Removed tests are replaced by HLS equivalents where the behaviour lives on.
- Task order: T001 proof -> keyframe index and playlist builder with codec routing -> segment store and scheduler -> routes, contracts, OpenAPI -> types.ts -> web player -> removal and settings keys -> integration test and CI ffmpeg step -> deployment check -> integrated acceptance on both environments.

## Grill closed by Patron after 11 of 12 questions; no structural block raised.

## Phase 2 step 6 — Plan challenge adjudication (2026-11-28)

Challenged branch feature/575-spec at ec078575 with the current Spec Kit drafts and proposed ADR 0056. Reviewed findings-DEV-575-Sentry, findings-DEV-575-Ledger and findings-DEV-575-Compass. Decisions are recorded in brief.md C1–C9. Dispositions below describe the ruling. Draft integration and readback remain open.

| Finding | Disposition | Ruling and basis |
|---|---|---|
| Sentry F1 (High) | Accept | Require ambient same-origin credentials on discovery and hls.js media requests, successful authorized delivery and a fatal authorization-failure test. R3, Scope 5, AC11/AC12 and Q7 → C1. |
| Sentry F2 (High) | Accept in part | Require async cancellable waits and no extra waiter slot. Keep the ruled 5 s cadence with bounded retry budgets, shared scans and gate admission under Q2/Q3/Q7/Q9 and AC2/AC9 → C2. |
| Sentry F3 (High) | Accept in part | Require owned tree termination, forceful escalation, actual exit, forced-hang evidence and pre-traffic startup cleanup. Select platform-appropriate stop primitives behind IProcessRunner during Build. Q3/Q4/Q9/Q10, AC10 and Principle VII → C3. |
| Sentry F4 (High) | Accept | Full stable hash, version revalidation and no unsafe/cross-movie file delivery. Q2/Q4, Scope 5 and D1 → C1/C4. |
| Sentry F5 (Medium) | Accept | Single in-flight scan with waiter isolation and concurrent coverage. Q2/Q9 → C2. |
| Sentry F6 (Medium) | Accept | Global scratch accounting and serialized output reservations with concurrent coverage. Q4, Scope 7 and AC10 → C4. |
| Sentry F7 (Medium) | Accept in part | Validate each run's init before publishing its media; deliver the ruled complete playlist first, with 500 for failed dependents and a clean retry boundary. Q3/Q4/Q6, AC3 and AC11 → C5. |
| Sentry F8 (Medium) | Accept in part | Observe finalized media, keep stale progress from advancing the frontier, and exercise rapid seek churn. Preserve the existing scheduler order and AC2 responsiveness without adding a debounce. Q3/Q9 and AC2 → C5. |
| Sentry F9 (Medium) | Accept | Record reproducible P1/P2/P5 measurements and scripted AC5 listening evidence. Q10/Q11 and AC5/AC6 → C6. |
| Sentry F10 (Medium) | Accept | Record movie 959's actual codec/profile during T002 and verify R7 codec/Cues at pickup. D5 and Q11 → C6. R6/R7 stay pending for T021 targeting. |
| Sentry F11 (Low) | Accept in part | Clear idle state, test sidecar exclusion, preserve structured operands and bound/redact logs. Retain old-key compatibility without requiring new config inspection, and keep the complete VOD playlist without a new size rejection. Q3/Q4/Q8, AC3 and Principle VII → C3/C4/C9. |
| Ledger M1 (Medium) | Accept | Approved by Patron under charter §2.3 item 4 (ruling below): stable root-relative RFC 7807 `type` catalog, `traceId`, `Retry-After: 5` on 503, shared 404, generated `ProblemDetails`, client branches on `type` + `status` + request context. Q2/Q3/Q4/Q6/Q7/Q9, D1, Scope 5 and Principle V. |
| Ledger M2 (Medium) | Accept | Internal sealed collaborators are allowed within the existing adapter; no new boundary or interface per part. Principle I, D2 and complexity gates → C7. |
| Ledger M3 (Medium) | Accept in part | Ratified by Patron under charter §2.3 item 6 (ruling below): retain historical ADR 0050 verbatim; proposed ADR 0056 names the superseded whole-file portions and becomes accepted in Build. Scope 6, Q11 and Documentation Rules → C8. |
| Ledger M4 (Medium) | Accept | Use the concrete ADR path and recheck number conflicts at pickup and Build rebase. D4 and recon ADR-number entry → C8. |
| Ledger M5 (Medium) | Accept in part | Use Q8's structured logs with fixed events and a bounded redacted stderr tail. Additional metrics/spans are outside the current plan. Principle VI and Q8 → C9. |
| Ledger L1 (Low) | Accept | Give Infrastructure and API distinct event ownership. Q8 and Principle VI → C9. |
| Ledger L2 (Low) | Accept | State repository test conventions and verify existing FakeTimeProvider support at pickup. Q10, Principles VII/IX and charter item 1 → C9. |
| Ledger L3 (Low) | Accept | Require invariant numeric formatting and a non-invariant-culture test. Q3 and AC13 → C9. |
| Ledger L4 (Low) | Accept | Require mutation-safe EBML/scheduler initialization. AGENTS.md mutation rule and Q1/Q8 → C9. |
| Ledger L5 (Low) | Accept | Put generation in the fixture helper and keep the vocabulary gate. Q10, D3 and AGENTS.md comment rule → C9. |
| Compass Medium (T007/T009/T015) | Accept | Stage the port migration so the Phase 3 checkpoint builds; remove old members and types only in T015. Scope 6, FR-012, D2 and Q11 → C7. |
| Compass Low (T019) | Accept | T019 confirms the proposed draft; acceptance happens in Build. D4 and ADR 0056 front matter → C8. |
| Compass Low (checklists) | Accept | Update checklist references to proof task T002 and the claimed ADR. D4/D6 and T002/T019. |

### Patron rulings — Phase 2 step 6 (2026-11-28)

#### 1. Ledger M1 — Stream RFC 7807 problem-type catalog (charter §2.3 item 4)
Ruling: approve stable root-relative RFC 7807 `type` URIs `/problems/stream-direct-play` (`409`, `Direct play`), `/problems/stream-hls-required` (`409`, `HLS required`), `/problems/stream-preparing` (`503`, `Preparing`), `/problems/stream-busy` (`503`, `Stream busy`), `/problems/stream-generation-failed` (`500`, `Stream generation failed`), and `/problems/stream-not-found` (`404`, `Stream not found`).
- Surface and scope: introduces no new route, DTO field, or HTTP status code beyond the approved `/api/movies/{id}/stream` group and ruled status outcomes (DEV-575 Scope 5; `CONCLUSIONS.md` Q2, Q3, Q4, Q6, Q7, Q9; `brief.md` D1; `specs/PRODUCT.md` §5 item 4).
- Error mapping and headers: every non-2xx answer is RFC 7807 `ProblemDetails` with existing `traceId` via `AddProblemDetails()` and any exception mapping stays solely in the single `IExceptionHandler`; both `503` types carry `Retry-After: 5`; hidden (folder-unauthorized) and out-of-range segment requests return the same `404` (`/problems/stream-not-found`) without leaking visibility (Constitution Principle V; DEV-575 Scope 5; `CONCLUSIONS.md` Q2, Q3, Q4; `brief.md` D1).
- Contract chain and client branching: `ProblemDetails` flows C# → `web/src/api/openapi.json` → generated `web/src/api/types.ts` with no hand-rolled duplicate; the player reads `200` playlist responses as text, parses non-2xx JSON against generated `ProblemDetails`, and branches on `type` + `status` + request context, never `title` or detail text (`CONCLUSIONS.md` Q6, Q7; Constitution API and Contract Rules; `brief.md` D3 for any new `CONTEXT.md` terms).

#### 2. Ledger M3 — Retain historical ADR 0050 verbatim (charter §2.3 item 6)
Ruling: retain `docs/adr/0050-browser-stream-audio-conversion-port.md` verbatim with no edit; `docs/adr/0056-progressive-hls-audio-conversion.md` explicitly identifies the superseded portions and transitions from `proposed` to `accepted` in the Build PR.
- File scope: neither DEV-575 Scope 6, AC1–AC13, nor any repository gate forces editing `docs/adr/0050-browser-stream-audio-conversion-port.md`, an unnamed tracked file outside the ticket's scope (`specs/PRODUCT.md` §5 item 6; Charter §2.3 item 6).
- Partial supersession: ADR 0050 remains the historical record for the retained `IStreamConversionService` port name, audio probe, Infrastructure adapter placement, and `IProcessRunner` boundary, while ADR 0056 line 7 explicitly records replacement of whole-file completed-MP4 delivery (DEV-575 Scope 6; `CONCLUSIONS.md` Q11; Constitution Documentation Rules and v1.16.0 ADR-0038/0041 partial-supersession precedent).
- Lifecycle: ADR 0056 is carried outside the specs-only Spec Kit PR as `status: proposed`, rechecked for ADR number collisions at pickup and Build pre-PR rebase (`recon-DEV-575`), and marked `status: accepted` in the Build PR that removes whole-file conversion (`brief.md` D4, C8; Constitution Documentation Rules).

### Phase 2 step 6 freeze receipt

**PLAN FROZEN.** Quill applied the consolidated repair round. Keel independently read back all three challenge reports and the repaired briefing, spec, plan, tasks, both checklists and proposed ADR. Each of the 24 findings has a disposition and the 17 accepted and 7 partially accepted items are reflected in C1–C10 and the Build tasks. The six problem types match Patron's approved catalog. The proof and contract generation precede production HLS and web work respectively, and whole-file removal follows the green HLS path.

The drafting receipt records Quill's pre-freeze snapshot. These are the frozen SHA-256 values. The plan, tasks and proposed ADR were verified against their byte-identical private copies.

| Artifact | SHA-256 |
|---|---|
| spec.md | 1E08DA07A9AAAF6669ABE65BD21275A2FA627529AC16E0AE9BD663432A540BEC |
| plan.md | 7FADB63ABB71FAB62B13FDD044FC9A352D24AD94DCC7FCE69BD15AFE5A1D3D02 |
| tasks.md | F109C942EFDF377A65012A9EEA58FCFDC54079D36B4E9BB615B713DD13C22945 |
| ADR 0056, proposed | 892E07E6583DF67FE882E714D8D092FDEC51E18407594F6CE318E5AD6942294C |

The proposed ADR travels via the private DEV-575 ticket artifact directory. The Spec PR contains only `specs/DEV-575/`. T019 confirms the ADR at pickup and checks its number, and the Build PR accepts it after delivering the HLS path and removing whole-file conversion. ADR 0050 is retained verbatim.

Ordinary owner Gate 1 remains pending, with no structural owner checkbox. R6 home-cluster E2E targeting and R7 sample IDs and codec/Cues evidence remain Phase B prerequisites for their AC12 targets. T002 runtime proof, Build and integrated acceptance remain pending.

## Gate 1 — gate1: provisional (Phase 2 step 7, 2026-11-28)
Ruling: `gate1: provisional`; no structural owner checkbox on the Spec Kit PR (ordinary owner merge only).
- Readiness and freeze: `/speckit-analyze` is clean (`DEV-575` note line 9; `brief.md` D1–D7), all 24 three-axis plan-challenge findings from Sentry, Ledger, and Compass are adjudicated and frozen at `28f5d1f80471926d19386c7c8b0380ea357362e2` (`brief.md` C1–C10; `CONCLUSIONS.md` Phase 2 step 6 freeze receipt), and `specs/DEV-575/checklists/requirements.md` has all User-Visible Outcome items ticked (`spec.md` SMOKE-001–004).
- Charter §2.3 items 1–6 and recon: all §2.3 care items are covered by ticket Scope 1–7 or cited rulings in `CONCLUSIONS.md` (Q1–Q11, Ledger M1 problem-type catalog, Ledger M3 retaining ADR 0050 verbatim with proposed ADR 0056 carried outside the specs-only PR); `recon-DEV-575` resolved R1/R3/R4/R5 and ADR `0056`, R2 is closed informational, and `pending recon` R6/R7 are bounded Phase B pickup prerequisites surfaced as Spec PR notes (`brief.md` D5; `tasks.md` T000, T001, T021).
- Escalations (§2.3 a, b): neither escalation applies — the frozen package neither contradicts nor alters DEV-575 *Scope & Technical Design* 1–7 or AC1–AC13 (`spec.md` Owner question; `brief.md` Frozen scope) and requires no departure from `.specify/memory/constitution.md` (`plan.md` Constitution Check).

## Gate 1 merge receipt (T000, 2026-11-29)

GitHub records [Spec PR #528](https://github.com/lamuniercosta/lamuflix/pull/528) as merged into `main` at 03:32:57 UTC. The PR head was `9626fc332e22ad45abb92eb1746f9aa3c8bae0e3`. GitHub records `c0875e5b3a2a15ed08316236e863b4b05058e340` as the merge commit, which is the Phase B pickup HEAD and is present on `origin/main`. The `specs/DEV-575/` trees at the PR head and merge commit match. This merge satisfies ordinary owner Gate 1 and closes T000.

## Phase B pickup receipt (T001 and T019, 2026-11-29)

- **Baseline and reanalysis.** Wisp verified the existing API endpoint and Core port, Infrastructure/Streaming adapter and process runner boundary, unit and stream integration tests, and the browser playback, subtitle and E2E seams. The first recon was pinned to `c0875e5b`; follow-up recon was pinned to `2a798878`, whose only change from that baseline is the Gate 1 receipt. The Spec Kit prerequisite script rejected the pickup branch name with `PYTHONUTF8=1`. Keel's direct read-only review of the frozen brief, spec, plan and tasks found no scope or sequencing conflict. The staged port migration (T007 → T009 → T015), generated contracts before web integration, and T002 before production HLS remain in order. See `recon-DEV-575` lines 3–36 and 40–54.
- **R4/R5 and test seams.** Generate the Q10 synthetic AC3 MKV with Cues and the required keyframe and duration coverage. CI installs ffmpeg in the same job before running the tests (`.github/workflows/ci.yml:52–59`, verified in `recon-DEV-575` line 46). Segment-store and sidecar tests use real temporary directories following `StreamConversionServiceTests.cs:44–45` (`recon-DEV-575` line 50). The pickup found no existing `FakeTimeProvider` support. Use the test-local `TimeProvider` stub specified in the brief. The stub needs no Patron dependency ruling. Adding `Microsoft.Extensions.TimeProvider.Testing` would require one (charter §2.3 item 1).
- **R6/R7.** The home-cluster Playwright targeting method and AC3/DTS/AAC sample IDs remain `pending recon`. Obtain those targets and verify the sample codec/Cues before T021 uses them. R2 remains closed as informational.
- **T019.** The chain claims 0056 for DEV-575. Wisp found 0056 free in the pickup worktree and checked origin refs. The highest ADR in those refs is 0055 (`recon-DEV-575` line 44). The proposed ADR was drafted in the Build worktree from the frozen decisions because it was absent at pickup. The Phase 2 freeze hash above identifies the prior private draft. ADR 0050 is retained verbatim. Repeat the collision check at Build pre-PR rebase.

T000, T001 and T019 are complete. T002 can start on movie 959. Production HLS work still requires a passing P1–P5 proof.

## Phase B ruling — T002 proof target and T021 home-cluster posture (2026-11-29)
Ruling: waive home-cluster and movie-959 targeting for T002 and pre-merge T021/acceptance; run T002 and T021 against `http://localhost:3000` Compose using generated synthetic usable-Cues MKV fixtures (not `blocked: structural`).
- Authority and non-escalation: standing owner policy `test-portal-policy` lines 2–4 restricts agent browser work exclusively to `Test URLs` at `http://localhost:3000` Compose and forbids home-cluster ports (`3080`, `3100`, `3180`, `18888`, "the home deployment, not a test system") and external browsers, overriding Patron's earlier Q10/Q11 targeting (`AGENTS.md` §2.3 owner-finality rule); DEV-575 deliverables (Scope 1–7) and constitution compliance are unchanged, and unmerged code cannot run on `lamuflix-home` before owner merge (`AGENTS.md` Never merge; `specs/PRODUCT.md` §5).
- T002 execution on Compose: run throwaway P1–P5 and C1 same-origin authenticated init/fragment checks against `http://localhost:3000` Compose (real `ffmpeg`/`ffprobe` in Compose API + `Test URLs` portal obeying `test-portal-policy` lines 6–7 silent-media/cleanup rules) with private-artifact-dir synthetic usable-Cues MKV inputs (AC3/E-AC3 and DTS audio, subtitle cues, plus HEVC Main 10 stream-copy if Compose `ffmpeg` includes `libx265`, recording observed codec/profile per C6) and keyframe-aligned positions scaled to fixture length in place of movie 959's `1200/5400/9000 s` offsets (`CONCLUSIONS.md` Q11; `plan.md` P1–P5, C1, C6; `spec.md` SMOKE-001).
- T021 and pre-merge acceptance posture: author the parameterized AC12 Playwright spec in `web/e2e/` (`E2E_CONTEXT_FILE`, no hardcoded cluster URL or movie IDs) and run it against `http://localhost:3000` Compose with Compose-seeded AC3, DTS (usable Cues), and AAC baseline fixtures; unresolved R6/R7 do not block T021 or Build (`recon-DEV-575` line 52; `tasks.md` T021), and live `lamuflix-home` movie-959/R7 checks are recorded honestly as `SKIPPED` (never `PASS`) for owner post-merge verification (`AGENTS.md` Verification commands).

## Phase B ruling — T002 in-spec remedies: hls.js resume seek and single-input FFmpeg offsets (2026-11-29)
Ruling: ratify T002 P1–P5 pass to unblock Phase 3; for resume (`resumePosition > 0`), keep `hls.js` `startPosition: resumePosition` plus an explicit `video.currentTime = resumePosition` seek on `MANIFEST_PARSED`; for FFmpeg, use the single-input `-copyts` `-c:v copy` pipeline with no split inputs and no `-itsoffset` flags for DTS or B-frame HEVC.
- Resume duration (`hls.js` config, Q7/Q11): keeping `startPosition: resumePosition` prevents fetching segment `0` or spawning an unused keyframe-0 run on resume (DEV-575 Scope 3; `CONCLUSIONS.md` Q7, Q9), while setting `video.currentTime = resumePosition` on `Hls.Events.MANIFEST_PARSED` (omitted when starting at `0`) restores exact VOD playlist duration (`40.000 s` vs `41.957 s`) within `< 22 ms` settle time (`PROOF_REPORT.md` P3 lines 33–35; AC2, AC3).
- Leading-sample offsets (`ffmpeg` flags, Q3/Q5/Q11): reject dual-input demuxing and hardcoded `-itsoffset` (`-0.021` on DTS or B-frame shifts on HEVC), because encoder priming and B-pyramid CTS reorder offsets vary by source/frame rate and artificial per-stream shifts skew A/V sync (AC5, AC6); single-input `-ss <kf> -i <source> -copyts` with Q3's pre-roll discard and selected audio mapping preserves native relative A/V timestamps, canonical `init.mp4` equivalence (`P2`, `brief.md` C5), and clean HEVC Main 10 MSE playback (`PROOF_REPORT.md` lines 21–27, 59–61).
- P1 tolerance and Phase 3 gate (Q1/Q5/Q11): Q1 (`first cue <= 1 s`) and Q5 (`segment 0` at `0` with `EXTINF = kf_1` absorbing non-zero source start PTS under `-copyts`) absorb bounded codec/B-frame leading presentation offsets (`21.016 ms` DTS; `+80 ms` segment `0` / `+40 ms` later segments on 25 fps B-frame HEVC) while keeping exact keyframe segment cuts and one-frame subtitle alignment (`PROOF_REPORT.md` P1/P4/P5; AC8), so no `segment`-muxer fallback or `blocked: structural` applies and Phase 3 (`T003`–`T008`) is unblocked.

## Phase B ruling — AC5 manual listening and pre-merge acceptance bar (2026-11-29)
Ruling: defer the four-position AC5 human listening record to owner post-merge verification, recorded `SKIPPED` (never `PASS`), with no owner PR checkbox; full Compose integrated acceptance on `1f3eda0d` meets the pre-merge acceptance bar once it adds scripted AC5 evidence at the four positions.
- Authority and non-escalation: no agent seat can listen, and `test-portal-policy` requires silent media for agent browser work, so the brief Closing bar's human record cannot be produced before merge. This is the same timing waiver as the home-cluster ruling above (Phase B, T002/T021 posture). AC5 and the DEV-575 Scope stay as written. Only when and by whom the brief/Q10 evidence is produced changes, so neither §2.3 escalation (a, b) applies and no structural checkbox is added. The PR body lists AC5 listening at start, middle, last 10 min and after a seek, together with the movie-959/R7 home-cluster checks, under owner post-merge verification.
- Pre-merge substitute (Sentry F9 accepted scripted AC5 evidence; C6): T002 P5 (lag +1.125 ms, no sample gap or repeat, A/V offset <= 21.3 ms) proves the method with throwaway tooling only. The integrated run must repeat the PCM continuity and A/V offset measurement against the Build output served by Compose at the four positions, scaled to fixture length, covering at least two joins. It must meet P5's bounds.
- Bar: Compose `http://localhost:3000` acceptance at `1f3eda0d` (or a later HEAD whose non-`specs/` diff from it is empty) covering AC1–AC12, SMOKE-001–004 and T021, plus the scripted AC5 evidence above, satisfies the acceptance part of the closing bar. All harness gates and the three Size L axis reports with dispositions still apply unchanged.
