# Implementation Plan: Player controls: full-width seek bar, one compact control row, volume boost in the settings menu, player fits the window

**Branch**: `feature/592-spec` | **Date**: 2026-12-08 | **Spec**: `F:/Dev/LamuFlix.worktrees/feature-592-spec/specs/DEV-592/spec.md`

**Input**: Feature specification at `F:/Dev/LamuFlix.worktrees/feature-592-spec/specs/DEV-592/spec.md`, grounded in `F:/Dev/LamuFlix.worktrees/feature-592-spec/specs/DEV-592/brief.md`, `CONCLUSIONS.md`, `ASSUMPTIONS.md` and the `recon-DEV-592` note.

## Summary

Recompose the browser player controls into two overlaid rows under the existing media-chrome controller: a full-width seek row and a single-line control row that never wraps, with a player-width drop order (volume slider, then the duration half of the time). Cap the player to the dynamic viewport, letterbox the video inside it, and bring the whole player into view on a windowed open with a one-time, nearest-edge, non-animated scroll performed when any part of the player is out of view, including when it is wholly offscreen. Move volume boost off the bar into a gear submenu with a checked list (Off/125/150/175/200/250/300%), make an above-Off selection the only activation gesture, and remove all boost persistence plus the legacy key. Gain stays purely multiplicative through 300%: loud source peaks may clip and no compressor or limiter is added. The boost lifecycle distinguishes a temporary detach, remount or hot reload of a retained media element — one playable binding, gain and graph preserved — from final retirement, which disconnects the owned nodes and closes the owned context exactly once; pending activation is cancelled on ownership or source change, late completions are ignored, an eligible same-movie source change on the same element keeps the active gain and graph, and a new movie resets to unity. Add the media-chrome seek preview time and a video-surface click arbiter that defers only the pointer single-click so a recognized double-click toggles fullscreen with zero play/pause calls, using one named arbitration duration and fake timers; the chosen duration is recorded with its Chromium evidence in `ASSUMPTIONS.md` at Build, tagged `[assumed]` per the existing assumptions convention. Preserve hotkeys, CC panel behaviour and its DEV-503 appearance, subtitle ownership, base volume and mute, and graph reuse per media element. Keep focus inside the active surface while a panel or menu is open, return focus to the original trigger on Escape by revealing the controls, fall back to the player when that trigger is gone, and hand focus from a width-hidden slider to mute. All production changes are frontend-only inside the four approved files; `MovieDetailsView.tsx` stays read-only unless the open-into-view criterion forces a minimal caller edit, cited under charter §2.3(6).

## Technical Context

**Language/Version**: TypeScript with React and Vite, as already used by `web/`; no backend change. No exact package versions are asserted here; the existing `web/package.json` is the authority.

**Primary Dependencies**: The existing `media-chrome` package and the existing web test stack (Vitest, Testing Library, jsdom) already in `web/package.json`. No new dependency, per the ticket and Patron Q5.

**Storage**: No boost persistence. Remove the `lamuflix:volume-boost:v1` read and write and delete that exact key in a load effect, best effort, so a throwing storage leaves playback usable. Unrelated storage entries, including subtitle preferences, must survive the load.

**Testing**: `web/src/features/playback/BrowserPlayer.test.tsx` under Vitest for the explicit menu values and checked state (including the existing speed choices, their current value and their checked state), selection and activation, direct refusal of an ineligible selection at the hook entry point, no boost-key reads/writes plus best-effort exact-key legacy deletion with unrelated entries and subtitle preferences surviving and storage allowed to throw, reset to unity on movie load, rejection of superseded selection and source completions, both media-element lifetimes (temporary same-element reuse and final retirement), activation on a new element, active gain and graph preservation across an eligible same-movie same-element source transition, the hidden item when ineligible, double-click versus single click with fake timers and one named arbitration duration, Off/gear inactivity, graph reuse, mute and base volume, focus retention, Escape focus return and arrow precedence plus arrow fallback to seek. jsdom coverage is structural and behavioural only — container ownership, panel interactions, existing panel behaviour, dismissal, focus, subtitle presence, and observable volume and row state — with no class-name or inline-style geometry proxy and no CSS appearance or above-the-bar position asserted in jsdom; computed geometry, the DEV-503 appearance and actual CSS expansion and collapse belong to Chromium. Existing HLS and subtitle suites run as regressions. Real-library Chromium receipts for the layout matrix, seek preview, boost/audio measurements and interaction checks.

**SMOKE mapping**: SMOKE-001 → T017 (layout matrix receipts). SMOKE-002 → T018 (150% checked state, reload and movie-switch reset, no bar boost UI, Off vs 200% measurement). SMOKE-003 and SMOKE-004 → T019 (seek preview, video click arbitration, keyboard-only settings and volume, preserved menu/CC/subtitle/hotkey behaviour). No `web/e2e` file is created or edited, per the Q5 SMOKE interpretation in `brief.md`.

**Target Platform**: Existing web application, windowed and fullscreen Chromium.

**Project Type**: React SPA inside the existing multi-project repository; this ticket is frontend-only.

**Performance Goals**: No measurable performance target is stated. Boost gain and graph reuse must not repeat audio context or media source creation across render, remount or hot reload for the same media element.

**Constraints**: Row 2 never wraps; the seek bar spans at least 90% of the player width at every tested size; no text in row 2 longer than the time display; the player bottom stays inside the window at 1920×1080, 1366×768, 1366×600, 1024×768, 768×1024 and 480×800 windowed and 1920×1080 fullscreen. Approved file scope is `BrowserPlayer.tsx`, `BrowserPlayer.css`, `useBrowserPlayer.ts`, `BrowserPlayer.test.tsx`; `MovieDetailsView.tsx` only if the open-into-view criterion forces a minimal caller edit, cited under charter §2.3(6). No dependency, project/layer, schema, public API, `Features:LocalPlay`, secret or `Process.Start` change.

**Scale/Scope**: One player component, one hook, one stylesheet and one test file, plus the real-library receipt set. Seven Chromium configurations and one seek-hover receipt.

## Constitution Check

- **Principle I (ports and adapters, feature-organised core)**: no new project, folder, port or layer; the change stays inside the existing `web/src/features/playback` folder and the existing media-chrome ownership. No repository, mediator or state library is added.
- **Principle VII (configuration isolation, deterministic time)**: no configuration, secret or machine path is introduced; `Features:LocalPlay` and `Process.Start` are untouched.
- **Principle VIII (ubiquitous language in English)**: new menu and control copy uses the established player vocabulary; no new domain term is introduced, so `CONTEXT.md` is unchanged. The repository vocabulary check (`check:vocabulary`) runs as a required lint subcheck and its observed result is reported.
- **Coding conventions (comments)**: the constitution's comment policy applies — no explanatory comments, only the three exemptions (AAA test headers, intentional empty-block justifications, narrowly scoped warning suppressions). The best-effort legacy-key deletion needs a justified intentional empty catch under that exemption.
- **Principle IX (test pyramid with real infrastructure)**: the existing web test stack and the existing test file are reused; no second assertion or mocking library is introduced. The real-library Chromium receipts are the real-infrastructure evidence for this frontend change.
- **API and contract rules**: no endpoint, route, DTO or status code is involved, so the C# DTO → OpenAPI → generated TypeScript chain is unchanged and `web/src/api/openapi.json` and `web/src/api/types.ts` are not touched.
- **Documentation rules**: no architectural choice changes, so no ADR is drafted in this ticket's spec set; the README is not touched.
- **Backend-only gates**: the Roslyn analyzer, cyclomatic-complexity, JetBrains InspectCode, property-test, vulnerable-package and mutation gates are not applicable to this frontend-only change; the web gates (lint including `check:vocabulary` and `check:api`, typecheck, tests) apply instead.
- No constitution departure is identified in the brief or the Patron rulings. No owner checkbox arose from the grill.

## Project Structure

### Documentation

```text
F:/Dev/LamuFlix.worktrees/feature-592-spec/specs/DEV-592/spec.md
F:/Dev/LamuFlix.worktrees/feature-592-spec/specs/DEV-592/plan.md
F:/Dev/LamuFlix.worktrees/feature-592-spec/specs/DEV-592/tasks.md
F:/Dev/LamuFlix.worktrees/feature-592-spec/specs/DEV-592/brief.md
F:/Dev/LamuFlix.worktrees/feature-592-spec/specs/DEV-592/CONCLUSIONS.md
F:/Dev/LamuFlix.worktrees/feature-592-spec/specs/DEV-592/ASSUMPTIONS.md
F:/Dev/LamuFlix.worktrees/feature-592-spec/specs/DEV-592/DRAFTING_RECEIPT.md
```

### Source Code (approved scope)

```text
web/src/features/playback/
├── BrowserPlayer.tsx        # row composition, settings submenus, panels, click arbiter, seek preview
├── BrowserPlayer.css        # player fit, two-row overlay, drop order, panel placement
├── useBrowserPlayer.ts      # boost lifecycle, no persistence, graph reuse, legacy key deletion
└── BrowserPlayer.test.tsx   # regressions and new coverage (shared with DEV-584)
web/src/features/movie-details/
└── MovieDetailsView.tsx     # existing caller; read-only unless the open-into-view criterion forces a minimal edit
```

**Structure Decision**: Extend the existing playback feature in place. `BrowserPlayer.tsx:514-519` already composes the controls under the media-chrome controller, `BrowserPlayer.css:19-32` holds the 16/9 frame and wrapping bar to replace, `useBrowserPlayer.ts:83,113-135,221-225,517-520,592-606` holds the legacy key, read/write, remembered and pending state to remove, and `BrowserPlayer.test.tsx:2398-2562` holds the legacy storage expectations to replace. No new layer or container ownership is needed.

## Implementation Sequence

Each slice is red–green by behaviour: the failing regression for a slice is written immediately before that slice's implementation, and no implementation starts before its regression exists.

1. After the owner merges the spec PR at Gate 1, replace the legacy remember/restore expectations in `web/src/features/playback/BrowserPlayer.test.tsx` and add the hook-level failing regressions. If DEV-584 has landed, rebase first, rerun the shared suite, and record the retained case sets from both changes across the shared-file rebase.
2. Establish the boost lifecycle in `useBrowserPlayer.ts` and make the hook-level regressions green before any menu wiring: Off with unity gain on page load and movie load, no storage read or write, best-effort exact-key legacy deletion in a load effect that tolerates throwing storage and preserves unrelated entries including subtitle preferences, eligible-only activation on an above-Off selection with direct refusal of an ineligible selection at the hook entry point, Off resetting an active boost without acquiring resources, cancellation of pending activation on ownership or source change, rejection of late completions from superseded selections or sources, active gain and graph preserved across an eligible same-movie source change on the same element, unity reset on a new movie, one playable binding across temporary detach, remount and hot reload of a retained element, disconnect of owned nodes and a single close of the owned context on final retirement, activation on a fresh element, preserved base volume and mute, and the native fallback when the graph cannot be bound.
3. Then, slice by slice, add each component regression and immediately implement its slice: the row-composition regression before the two-row composition and width behaviour; the panel regression before the player fit, panel placement and settings keyboard ownership; the gear/menu-options regression before the settings menu and boost wiring; the click-arbiter, seek-preview and arrow-ownership regression before the arbiter and preview implementation. Keep local functions or small local components inside the approved files where useful; add no new hook, store or context layer.
4. Run the targeted regressions, the full web gates and the real-library Chromium acceptance once the integrated controls are available. Treat `web/src/features/movie-details/MovieDetailsView.tsx` as the existing caller and check its integration statically or in a unit test as warranted; T017 then verifies that caller integration at runtime, and T013 is revisited only if that real acceptance forces the permitted minimal caller edit, cited under charter §2.3(6).
5. Keep production changes frontend-only. No dependency, project/layer, schema, API, local-play, secret or `Process.Start` change.

## Verification

- Web gates: `npm run lint` (including the `check:vocabulary` and `check:api` subchecks, reported by their observed results), `npm run build` as the typecheck path for the app, node and e2e sources, and `npm test`. Record each command and its exit code; record scope-empty exits with the pipeline's skip vocabulary if reported and never report them as a pass. Backend-only gates are not applicable to this change.
- Real-library Chromium receipts per `brief.md` (SMOKE-001 to SMOKE-004, mapped to T017, T018 and T019 in `tasks.md`): controls showing at 1920×1080, 1366×768, 1366×600, 1024×768, 768×1024 and 480×800 windowed plus 1920×1080 fullscreen, recording seek width against player width, the current time visible, the actionable controls (play, mute, seek bar, CC, gear, fullscreen) fully visible and clickable, single-line lower row, player bottom inside the viewport, actual viewport fit and a resize check within that matrix, the conditional open reveal when any part of the player is out of view including wholly offscreen, the width/drop/no-wrap behaviour and actual CSS slider expansion and collapse separately for hover and for keyboard; narrow-width order against the owner mockup; actual geometry of both settings menus and the CC panel inside the player and above the bar, subtitle position, and the CC panel's DEV-503 appearance, in windowed and fullscreen; seek-hover preview-time screenshot; matched post-gain linear RMS for Off versus 200% on the same quiet, unclipped excerpt at identical track, base volume and unmuted state on the same already-activated graph, recording tap, conditions, readings and ratio, with 1.8–2.2× accepted as about double and no committed instrumentation; both separate 150% reset baselines, each set and shown as checked before its proof, with Off checked both times and no boost UI in the bar; video-only single/double-click behaviour in both fullscreen directions, with no play/pause change on a double-click and exactly one playback toggle on a single click; gear, speed, boost, Escape and volume arrows operated by keyboard alone; keyboard and pointer reachability and operability of every control and both menus after auto-hide and in fullscreen, including the CC surface and its Escape return to the trigger; real Chromium proof for every preserved hotkey; preserved menu, CC (DEV-503 appearance), subtitle and hotkey behaviour.
- Link the screenshot, measurement and interaction receipts from the delivery PR body; keep the raw receipts outside tracked source.

## Complexity Tracking

No constitution violations and no justified complexity exceptions.
