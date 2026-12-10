# DEV-584 Build receipts — Phase 1 web-implement (T001–T010)

Worktree `F:/Dev/LamuFlix.worktrees/DEV-584`, branch `feature/DEV-584`.
Pickup head `060f926f`; pre-edit Build head `823bae59caa8926cbd24c1cee7792355955b45fe`.

## T001 — Focused baseline

- Drift check before baseline: `git diff --name-status 060f926f HEAD -- web/src/features/playback/` → empty output, exit 0. The target case and its restoration path are identical at pickup `060f926f` and at Build head `823bae59`, so no refreshed baseline was required.
- Command: `cd web && npx vitest run src/features/playback/BrowserPlayer.test.tsx -t "recovers on a fresh native element when a bound source becomes ineligible"`
- Result: `Tests 1 passed | 184 skipped (185)`, exit 0, at head `823bae59`.
- A green baseline closes nothing (ticket paragraph 3 documents intermittent pass/fail on main); T002–T003 supply the ordered evidence.

## T002 — Ordered observation (temporary test-only probe, reverted)

Probe: inside the target case, the replacement discovery response (`GET /api/movies/1/stream/hls/index.m3u8`) was held open so the sampling order became observable, and the `loadedmetadata` dispatch was recorded against both the old and the replacement element.

- Event routing: `oldElement` listener → `[]`; replacement listener → `["loadedmetadata","loadedmetadata"]`. No metadata event reaches the stale element; both dispatches landed on the replacement.
- Replacement identity: `freshElement === video()` → `true` throughout.
- Listener readiness is NOT established by the identity wait. Observation while discovery was still pending: `listenerAttached: false`, `time: 0`, `paused: true`, `volume: 1`, `muted: false`, `rate: 1`, `media.calls` = `src:/api/movies/1/stream|load|play|play|pause|clear:src|load` (no `src:/api/movies/1/stream?via=unverified`). The dispatch was dropped: nothing restored.
- After the discovery hop settled: `listenerAttached: true`, `paused: false`, `volume: 0.75`, `muted: false`, `rate: 1.25`, `time: 0`; `media.calls` gained `src:/api/movies/1/stream?via=unverified|load|play`.

Recorded event order (replacement element): `src` → `load` → continuity volume/muted/rate applied → `loadedmetadata` listener attached → `play` issued → test dispatch of `loadedmetadata` → seek to 73.

## T003 — Real asynchronous prerequisite, continuity timing, play outcome

- Prerequisite driven explicitly: resolution of the HLS discovery fetch, which lets `discoverHlsPlayback` take the `direct` branch and run `startDirectPlayback` in `useBrowserPlayer.ts`. That block is what re-applies volume/muted/rate, attaches the `onMetadata` `loadedmetadata` listener, and calls `requestPlay(video)`. Evidence it is the real prerequisite: `src:<url>?via=unverified` appears in `media.calls` only after the response is released, and the metadata dispatch is inert before it (`listenerAttached: false`, all five continuity values unrestored, `paused: true`).
- Continuity timing relative to the original assertion: before the prerequisite nothing is restored; after the prerequisite `paused` is already `false` and volume/muted/rate are restored but `currentTime` is still `0` (the seek is applied only by `onMetadata`); the synchronous dispatch on the ready replacement yields full continuity — `time 73`, `paused false`, `volume 0.75`, `muted false`, `rate 1.25` — i.e. inside the same synchronous turn as the dispatch, before any further await.
- Play outcome: `play` recorded for the replacement in `media.calls`; the stub settles synchronously, `paused` flips to `false`; no promise rejection and no `autoplay-blocked`/`error` status was observable.
- Probe reverted at this checkpoint: `git checkout -- web/src/features/playback/BrowserPlayer.test.tsx`, `git status --short` empty. No diagnostic-only change survived into the delivery.

## T004 — Branch decision

**Early sampling.** Restoration completes fully once the discovery hop settles; the failure mode is a metadata dispatch sampled before that hop, which drops the seek and the resume. No production restoration race was observed, so `useBrowserPlayer.ts` stays unedited (Q1 scope boundary; Q2).

## T005 — Delivery (early-sampling branch)

`web/src/features/playback/BrowserPlayer.test.tsx`, target case `recovers on a fresh native element when a bound source becomes ineligible`:

1. `await waitFor(() => expect(media.calls).toContain(\`src:${UNVERIFIED_MATCHING_STREAM}\`))` — the discovery hop has settled and `startDirectPlayback` has attached the metadata listener (same synchronous block).
2. `await waitFor(() => expect(freshElement.paused).toBe(false))` — the resume request has been issued and settled on the confirmed replacement.
3. `expect(video()).toBe(freshElement)` — identity reconfirmed immediately before the dispatch, same synchronous turn, no intervening await.
4. Existing `media.setSeekable` + `fireEvent(freshElement, new Event('loadedmetadata'))` + `expectPlaybackContinuity(freshElement, continuity)` unchanged, all five checks on the replacement element.

Waited condition: `freshElement.paused === false` on the confirmed replacement. Effective timeout: RTL `asyncUtilTimeout` = 5000 ms (`web/src/test/setup.ts:9`), `waitFor` interval default. No fixed wall-clock sleep, no retry-as-fix, `paused === false` not weakened or removed.

Green: `Tests 1 passed | 184 skipped`, exit 0.

## T007 — Diff boundary

`git diff --stat` → `web/src/features/playback/BrowserPlayer.test.tsx | 5 +++++`, 1 file changed. `useBrowserPlayer.ts` unedited; `BrowserPlayer.tsx`, unrelated tests, unrelated playback paths, `web/src/api/openapi.json` and `web/src/api/types.ts` unedited; no probe remains; no dependency, project, folder, layer, schema, API shape, `Features:LocalPlay`, secret or `Process.Start` change.

## T008 — Resume sensitivity (red → green in the same phase)

- Mechanism: temporary test-side suppression of `HTMLMediaElement.prototype.play` to a no-op promise, installed immediately before the `rerender` that swaps the element, so only the replacement's play/resume effect is withheld. Metadata handling and the current-time/volume/muted/rate restorations stayed active.
- Red command: `npx vitest run src/features/playback/BrowserPlayer.test.tsx -t "recovers on a fresh native element when a bound source becomes ineligible"` → exit 1, `Tests 1 failed | 184 skipped`.
- Red assertion: `expected true to be false // Object.is equality` at the `paused === false` wait (T005 step 2). Continuity observed at that point: `time 0` (vs 73), `volume 0.75` (ok), `muted false` (ok), `rate 1.25` (ok) — i.e. the other four restorations still landed.
- Suppression removed; the same case re-ran green with all five checks: exit 0, `Tests 1 passed | 184 skipped`.
- Post-cleanup diff rechecked: still only `BrowserPlayer.test.tsx`, +5 lines.

## T009 — Repeat budget (20 fresh focused runs)

- Command per run: `npx vitest run src/features/playback/BrowserPlayer.test.tsx -t "recovers on a fresh native element when a bound source becomes ineligible"` — 20 separate Vitest processes.
- Result: `run1..run20 exit=0`, failures 0.
- Configuration (defaults included): `pool: 'forks'`, `maxWorkers: '50%'`, `testTimeout: 20000`, `hookTimeout: 30000`, `teardownTimeout: 15000` (`web/vite.config.ts`); no `sequence.seed`/`sequence.shuffle` configured, so Vitest's default ordering applies (shuffle disabled, seed unused). Single test file per process, so worker count is 1 file worker.

## T010 — Q2 full web gate

`pwsh -NoProfile -File scripts/run-web-gates.ps1` on the full delivery head → **exit 0**, `Web gates: PASS (lint, tsc, vitest, build)`.

- lint: `check:vocabulary`, `check:api`, `eslint --max-warnings 0`, `prettier --check` — pass.
- tsc: `tsc --noEmit`, `tsc --noEmit -p tsconfig.node.json`, `typecheck:e2e` — pass.
- vitest: full suite pass (duration 56.27s).
- build: `vite build` pass (411 modules).
- `dotnet format --verify-no-changes` → exit 0 (no C# change in this delivery).

## UI route affected

None. Test-only delivery: no production component, hook, route or API surface changed.
