# DEV-592 player controls brief

Phase 2 grill handoff for Quill. Worktree `F:/Dev/LamuFlix.worktrees/feature-592-spec`, branch `feature/592-spec`, intake base `03b6536f8fe2f7e1ff2f4a2d162b96da8e0205af`. Size M, `ui: none` (DEV-592 note, lines 6–12).

The authoritative sources are the DEV-592 ticket (Scope, Acceptance, Owner rulings and Reference), `recon-DEV-592`, `specs/PRODUCT.md` §§3–5, charter §2.3, and `task-pipeline` Phase 2. The owner-agreed `player-controls-mockup.png` governs placement, order and narrow-width omissions. Exact colours and dimensions are flexible. The CC panel retains its DEV-503 appearance.

## Frozen scope

1. Overlay both rows on the video and let media-chrome show and auto-hide them together. The first row is a seek bar spanning at least 90% of the player at all tested sizes. The second row stays on one line, with play/pause, mute/volume and time on the left and CC, gear and fullscreen on the right. Its longest text is the time display. The volume slider expands beside mute on hover or keyboard focus. As the player narrows, omit the slider first, then the duration portion of the time. Current time, mute, play, seek, CC, gear and fullscreen stay available when controls show.
2. Cap the player to the browser viewport, letterbox the video inside it and bring the entire player into view on opening. CC and settings open above the controls, stay inside the player, work in fullscreen and by keyboard, and close on Escape and outside click. Subtitles remain visible during auto-hide and move above the bar while it shows.
3. Move boost to gear → Volume boost alongside gear → Playback speed. Each parent item shows its current value and opens a checked submenu. Keep existing 0.5–2× speed choices. Boost options are Off (100%), 125%, 150%, 175%, 200%, 250%, 300%. Selecting Off resets boost. The bar has no boost controls or pending UI, and boost has no remembered/pending state. Opening the gear or choosing Off acquires no Web Audio resources. An explicit above-Off selection is the activation gesture. Ineligible streams (no Web Audio or a source that fails the existing same-origin eligibility check) omit the option. Preserve gain on top of media-chrome volume and mute and audio source/context reuse across render, remount and hot reload for the same media element.
4. Begin at Off on each page load and movie load. Remove all legacy boost-key reads/writes and remove the old key on load. Storage failure must leave playback usable. Preserve unrelated storage, including subtitle preferences.
5. Use media-chrome preview time under the seek pointer. A single click on the video toggles play/pause. A recognized video double-click toggles fullscreen without invoking play/pause. Controls, menus and the CC panel have no extra double-click action. Preserve Space/K, M, seek arrows (±10 s), F, Escape and G/H subtitle delay. Focused sliders and open menus take arrow precedence.

Owner rulings 1, 2 and 4 from DEV-503 remain in force. Ruling 5 supersedes only the DEV-569 row placement, 1% slider, pending indicator and saved boost. DEV-569 FR-004 still governs AudioContext activation. Ruling 6 fixes the design. DEV-584 shares a test file and whichever lands second rebases. The ticket has no delivery dependencies. The current ticket scope is frozen for this review cycle. Anything else is a follow-up issue, not a finding in this round.

## Test and runtime evidence

1. Use the existing `BrowserPlayer.test.tsx` harness for explicit menu values and checked state, selection and activation, no boost-key reads/writes plus legacy deletion, reset on movie change, hidden item when ineligible, and a true double-click with zero play/pause calls versus a single click with one call. Cover Off/gear inactivity, storage failure, graph reuse, mute and base volume, and the applicable focus and keyboard behavior alongside the changed feature. Keep the existing HLS/subtitle regressions in the web gate run.
2. Capture real-library Chromium screenshots with controls showing at 1920×1080, 1366×768, 1366×600, 1024×768, 768×1024 and 480×800 windowed, plus 1920×1080 fullscreen. Record seek width against player width (≥90%) and verify the essential controls are fully visible and clickable, the lower row is single-line and the player bottom is within the viewport at each size. Check that the owner mockup’s narrow-width order holds and that opening brings the whole player into view.
3. Capture a seek-hover timestamp screenshot. Record Off vs 200% analyser measurements on the same real movie under comparable volume/audio conditions (approximately double at 200%). Prove 150% resets to Off after reload and after opening another movie. Record video-only single/double-click behavior in both fullscreen directions, settings and volume with keyboard alone, and the preserved menu/CC/subtitle/hotkey behavior, including in fullscreen.
4. Build must pass lint, typecheck, tests and `check:vocabulary` through the web gates. Record scope-empty exits using the pipeline's skip vocabulary if reported. This brief closes the grill only. Spec Kit drafting, read-only analysis, plan challenge and owner Gate 1 follow in pipeline order. Browser receipts and build gates are delivery evidence after Gate 1.

## Build task order and files

1. After the owner merges the spec PR at Gate 1, add failing regressions in `web/src/features/playback/BrowserPlayer.test.tsx` and replace its legacy remember/restore expectations. If DEV-584 has landed, rebase first and rerun the shared test suite.
2. Establish the boost lifecycle and coverage in `web/src/features/playback/useBrowserPlayer.ts` and `BrowserPlayer.test.tsx`. Prove Off/reload/movie-switch, eligible activation and graph reuse before wiring the new menu to the hook. Preserve base volume and mute.
3. Compose both rows, settings submenus, player fitting and seek preview in `web/src/features/playback/BrowserPlayer.tsx` and `BrowserPlayer.css`. Wire the boost menu and tested keyboard, outside-click, CC and subtitle ownership within the same fullscreen container. Cover video-only click arbitration in the existing player and test files before runtime acceptance.
4. Run the targeted regressions, full web gates and real-library Chromium acceptance once the integrated controls are available. Treat `web/src/features/movie-details/MovieDetailsView.tsx` as the existing caller. Change it only if proving or fixing the ticket’s open-to-view criterion forces a minimal integration edit. Cite the criterion under charter §2.3(6) if that edit is needed.
5. Keep production changes frontend-only. The ticket authorizes no dependency change. No new project/layer, schema or API change, local-play execution, secrets or `Process.Start` is implicated. Reuse the existing media-chrome and web test stack.

## Closing bar and round caps

- Block on all verified Critical and High findings and any verified in-scope acceptance violation regardless of severity. Require passing lint, typecheck, tests and `check:vocabulary` and the complete real-library Chromium receipts in this brief.
- Allow two review/fix rounds and up to two fix commits per round. Route unresolved above-bar items through the PR process. Anything else is a follow-up issue, not a finding in this round.
- The grill cap is 12 questions. From question 13 onward, log Keel's accepted recommendation as `[assumed]` in `ASSUMPTIONS.md`, subject to charter §2.3 escalation. This grill used six questions. The single-click timing trade-off is logged in `ASSUMPTIONS.md`. No owner checkbox arose from the grill.

## Grill record

### Q1 — Layout approach

#### Keel
[from Keel] DEV-592 Q1. How should the layout achieve the owner's fixed design? I recommend keeping both overlays under the existing media-chrome controller, using player-width containment for the drop order, capping the video canvas to the viewport with letterboxing, bringing the player fully into view on open, and keeping panels within that same fullscreen container. This preserves a single responsive layout and the existing control and subtitle ownership. The cost is real Chromium geometry evidence at all seven required configurations. Use the ticket mockup as the referenced acceptance authority for placement, order, and dropouts, with exact sizes and colours flexible. Please rule on this approach and confirm the ruling goes into specs/DEV-592/CONCLUSIONS.md.

#### Patron
Q1 ruling: Approved — keep both overlay rows under the existing media-chrome controller, use player-width containment for the drop order, cap the player to the viewport with letterboxing, bring the player fully into view on open, and keep CC/menus inside the same fullscreen container; the ticket mockup is the acceptance authority for placement, order, and dropouts, with exact sizes and colours flexible.
- Basis: DEV-592 ticket Scope & Acceptance — two overlaid rows, full-width seek, never-wrapping row 2, player-width drop order (volume slider, then duration half), viewport fit with letterboxing, scroll into view, panels inside player/fullscreen, and Chromium receipts at six windowed sizes plus 1920x1080 fullscreen; owner ruling 6 forbids narrowing that design.
- Basis: DEV-592 ticket Owner rulings — series ruling 1 (keep media-chrome, no new player library) still applies, and ruling 4 requires real-library receipts; `specs/PRODUCT.md` §3 makes the ticket Scope authoritative.
- Basis: recon-DEV-592 lines 9-12 — existing `BrowserPlayer.tsx:514-519` composes the controls under media-chrome, `BrowserPlayer.css:19-32` shows the current 16/9 frame and wrapping bar to replace, and the sole caller is `MovieDetailsView.tsx:394`, so no new layer or container ownership is needed.

### Q2 — Boost selection, reset, and in-flight activation

#### Keel
[from Keel] DEV-592 Q2. How should a boost selection behave across Off, movie changes, and in-flight activation? I recommend defaulting/resetting state and gain to unity on every movie load, reusing the graph per media element, ignoring completion for superseded selections or sources, and treating legacy-key deletion on load as best effort. Only an eligible above-Off selection can create or resume the graph. Existing volume and mute continue to control playback and an unsuccessful activation must leave playback usable. This requires testing the source switch separately from remount/reload. Do you agree?

#### Patron
Q2 ruling: Approved — default/reset boost state and gain to unity (Off) on every page and movie load, reuse the graph once per media element, ignore completion from superseded selections/sources, delete the legacy key on load best-effort, create/resume the graph only on an eligible above-Off selection, and keep volume/mute and usable playback on failed activation; test source switch separately from remount/reload.
- Basis: DEV-592 ticket Scope — boost is not saved, every page load and every movie starts at Off, localStorage read/write are removed and the old key deleted on load, no pending state, and only picking above Off creates/resumes the AudioContext (picking Off does not); owner ruling 5 supersedes DEV-569 saved boost and pending indication.
- Basis: DEV-592 ticket Must keep working / Acceptance — boost multiplies media-chrome volume/mute, AudioContext/media source are created once per element across re-render/remount/hot reload, reload and movie-change receipts show Off, and unit tests cover no storage read/write, old-key removal, and reset on movie change.
- Basis: recon-DEV-592 lines 11 and 15-17 — `useBrowserPlayer.ts:83,113-135,221-225,517-520,592-606` holds the legacy key/read/write/remembered state to remove, and `BrowserPlayer.test.tsx:2398-2562` legacy storage expectations must be replaced; DEV-503 series ruling 2 (storage failure never breaks playback) makes deletion best-effort.

### Q3 — Single-click versus double-click arbitration

#### Keel
[from Keel] DEV-592 Q3. How should we distinguish a single video click from a double-click? I recommend deferring only the pointer single-click action long enough to cancel it on a recognized double-click, keeping the fullscreen toggle on the actual double-click gesture, and cancelling pending clicks on lifecycle transitions. Scope the arbiter to the video surface and leave keyboard/control activation immediate. The cost is a small delay before a pointer single-click takes effect. The regression must verify zero play/pause calls for a double-click. Do you agree?

#### Patron
Q3 ruling: Approved — defer only the video-surface pointer single-click briefly so a recognized double-click cancels it, toggle fullscreen on the double-click gesture itself, cancel any pending click on lifecycle transitions, and keep keyboard/control activation immediate; the small pointer single-click delay is accepted, and tests must verify zero play/pause calls for a double-click.
- Basis: DEV-592 ticket Scope — a single click still plays/pauses, double-clicking the video toggles fullscreen and must leave play/pause state as it was (not toggle twice), and double-clicks on the control bar, menus, or CC panel do nothing extra.
- Basis: DEV-592 ticket Must keep working / Acceptance — hotkeys (Space/K and others) keep their scope, double-click enters/leaves fullscreen with playback state unchanged afterwards, a single click still toggles play, and unit tests cover double-click versus single click.
- Basis: recon-DEV-592 line 16 — no existing double-click or seek-hover implementation or test evidence exists in the scoped player files, so the arbiter is new ticket-required behaviour, not a change to an established mechanism.

### Q4 — Menu and controls keyboard ownership

#### Keel
[from Keel] DEV-592 Q4. How should the menu and controls divide keyboard ownership? I recommend preserving the existing CC panel behavior and media-chrome hotkeys, using a settings parent with checked speed and boost submenus, retaining focus within the active surface on navigation, returning focus to the relevant trigger on Escape, and consuming slider/menu arrow input before global seek. Verify that the controls remain operable after auto-hide and in fullscreen, and use media-chrome preview time without a new dependency. The cost is explicit tests for the focus and interaction paths. Do you agree?

#### Patron
Q4 ruling: Approved — preserve existing CC panel behaviour and media-chrome hotkeys, use a settings parent with checked Playback speed and Volume boost submenus, retain focus in the active surface, return focus to the relevant trigger on Escape, consume slider/menu arrows before global seek, verify operability after auto-hide and in fullscreen, and use media-chrome preview time with no new dependency; explicit focus/interaction tests are required.
- Basis: DEV-592 ticket Scope — gear opens settings with Playback speed and Volume boost items showing current values and checked submenus (boost Off/125/150/175/200/250/300%), menus and CC panel work in fullscreen, close on Escape/outside click, are keyboard-only usable, and open above the bar inside the player.
- Basis: DEV-592 ticket Must keep working / Acceptance — hotkeys Space/K, M, arrows ±10s, F, Escape, G/H, an open menu or focused slider takes the arrows otherwise they seek, seek hover uses media-chrome preview time, keyboard-only receipt covers gear/speed/boost/Escape and volume arrows, and Dependencies: None.
- Basis: recon-DEV-592 lines 9-10 and 15 — `BrowserPlayer.tsx:562-584` already holds the CC trigger and playback-speed settings to extend, and `BrowserPlayer.test.tsx:368-419,740+` already covers control-bar composition and the gear speed menu, so this extends existing ownership rather than adding a layer.

### Q5 — Permitted file scope (§2.3)

#### Keel
[from Keel] DEV-592 Q5. What is the permitted file scope under charter §2.3? I recommend edits confined to the existing BrowserPlayer.tsx, BrowserPlayer.css, useBrowserPlayer.ts, and BrowserPlayer.test.tsx, with existing HLS/subtitle suites used for regression verification. Keep MovieDetailsView.tsx as an integration caller unless the tested open-to-view criterion forces a caller change under §2.3(6). No dependency changes, new project/layer, schema, API changes, Features:LocalPlay, secrets, or Process.Start. The cost is rebase coordination with DEV-584 in the shared test file, as the ticket states. Do you agree?

#### Patron
Q5 ruling: Approved — implementation edits are confined to `BrowserPlayer.tsx`, `BrowserPlayer.css`, `useBrowserPlayer.ts`, and `BrowserPlayer.test.tsx`, with HLS/subtitle suites run as regression verification only; `MovieDetailsView.tsx` stays read-only unless the ticket-tested open-into-view criterion demonstrably forces a minimal caller change, which is then in scope as an AC-forced edit under §2.3(6) and must cite that criterion. No dependency, new project/layer, schema, API, `Features:LocalPlay`, secrets, or `Process.Start` change is permitted.
- Basis: recon-DEV-592 lines 8-17 — the existing implementation, styles, hook, and tests live in those four files, `MovieDetailsView.tsx:394` is the sole integration caller, and the HLS/subtitle suites are regression consumers.
- Basis: DEV-592 ticket Dependencies/Pipeline — Dependencies: None, and DEV-584 touches the same test file so whichever lands second rebases; ticket Scope names no dependency, schema, API, or local-play execution change.
- Basis: `specs/PRODUCT.md` §5 care list items 1-6 and recon-DEV-592 line 21 — no new dependency, project/layer, schema, public API shape, secret, or `Process.Start` change is implicated, and no `Features:LocalPlay` match exists in the scoped player files.

**Phase 2 SMOKE interpretation.** Q5 confines implementation to the approved player files and its conditional caller exception. SMOKE-001 through SMOKE-004 are end-to-end acceptance checks on a real library movie in Chromium. The SpecKit template normally turns SMOKE items into committed browser tests. For DEV-592, the ticket Acceptance, owner ruling 4 and Q5 govern the evidence path. Map each SMOKE item to its real-library receipt task, with automated regressions in the existing BrowserPlayer test file. New or modified files under web/e2e are outside Q5. Capture separate 150% starting states for the reload and movie-switch proofs.

### Q6 — Review closing bar, round cap, and scope closure

#### Keel
[from Keel] DEV-592 Q6. What review closing bar and round cap should apply? I recommend blocking all verified Critical and High findings, plus any verified in-scope violation of a ticket acceptance criterion irrespective of severity. Require the four passing web gates and complete real-library Chromium receipts, including the layout matrix, preview screenshot, and boost/audio and interaction checks. Cap at two review/fix rounds, up to two fix commits per round per pipeline, with unresolved above-bar items escalated through the existing PR process. Anything else is a follow-up issue, not a finding in this round. Do you agree, and if so is the remaining scope closed for Quill to draft?

#### Patron
Q6 ruling: Approved — block on all verified Critical and High findings and on any verified in-scope ticket acceptance-criterion violation regardless of severity; require the four web gates passing and complete real-library Chromium receipts (layout matrix, seek-preview screenshot, boost/audio and interaction checks); cap at two review/fix rounds with up to two fix commits per round per pipeline, escalating unresolved above-bar items through the existing PR process and routing everything else to a follow-up, not this round. Remaining scope is closed for Quill to draft.
- Basis: DEV-592 ticket Acceptance — Chromium receipts at six windowed sizes plus 1920x1080 fullscreen on a real library movie (owner ruling 4), seek spanning at least 90% of player width, 200% boost about doubling analyser level, Off after reload/movie change, seek-hover screenshot, double-click/single-click and keyboard-only receipts, named unit tests, and web gates lint, typecheck, tests, check:vocabulary.
- Basis: recon-DEV-592 lines 14-21 — no implementation, tests, or gates were run in Phase A recon, so all of the above remains Build/review evidence still to earn, and no open §2.3 ruling was identified in the ticket scope.
- Basis: DEV-592 ticket Owner ruling 6 and `specs/PRODUCT.md` §3 — the layout is the owner's fixed design and must not be narrowed, so an acceptance-criterion violation blocks irrespective of its severity label.

## Phase 2 plan challenge clarifications

- Apply Q2 by distinguishing temporary same-element detach from final media-element retirement. Invalidate pending activation when ownership or source changes, preserve a playable single binding on a retained element, and release owned audio resources once on final retirement. For an eligible same-movie source change on the same element, preserve applied gain and reject stale pending completions. A new movie starts at unity.
- Patron's Sentry F2 ruling in `CONCLUSIONS.md` accepts clipping on loud source peaks with pure multiplicative gain through 300%. Verify SC-003 using matched unclipped post-gain measurements. Compression and limiting are outside DEV-592.
- Apply Q3 cancellation on unmount/remount, movie/source and fullscreen transitions, when seek or a panel takes ownership, and on context menu. Suppress an extra pending toggle from a third click in the same recognized sequence. Use one named duration and record the chosen value with Chromium evidence in ASSUMPTIONS at Build. Browser-generated click handling stays in scope. Custom touch double-tap recognition is outside the current contract.
- Use dynamic viewport sizing and a one-time, non-animated nearest-edge reveal on a windowed open when needed. Keep focused controls reachable, move focus to mute before a width-hidden slider loses focus, and reveal the original panel trigger on Escape if it is still mounted. The player is the fallback when the trigger is gone.
- Pair failing component regressions with each implementation slice after the isolated hook checkpoint. Chromium owns computed layout and audio proof. Use the same seven required configurations, add a window-resize check between them and link the receipts in the delivery PR body. For Q6, report lint, build and test commands and exits, with vocabulary reported as a required lint subcheck.
