# DEV-592 grill conclusions

## Q1 — Layout approach

### Keel
[from Keel] DEV-592 Q1. How should the layout achieve the owner's fixed design? I recommend keeping both overlays under the existing media-chrome controller, using player-width containment for the drop order, capping the video canvas to the viewport with letterboxing, bringing the player fully into view on open, and keeping panels within that same fullscreen container. This preserves a single responsive layout and the existing control and subtitle ownership. The cost is real Chromium geometry evidence at all seven required configurations. Use the ticket mockup as the referenced acceptance authority for placement, order, and dropouts, with exact sizes and colours flexible. Please rule on this approach and confirm the ruling goes into specs/DEV-592/CONCLUSIONS.md.

### Patron
Q1 ruling: Approved — keep both overlay rows under the existing media-chrome controller, use player-width containment for the drop order, cap the player to the viewport with letterboxing, bring the player fully into view on open, and keep CC/menus inside the same fullscreen container; the ticket mockup is the acceptance authority for placement, order, and dropouts, with exact sizes and colours flexible.
- Basis: DEV-592 ticket Scope & Acceptance — two overlaid rows, full-width seek, never-wrapping row 2, player-width drop order (volume slider, then duration half), viewport fit with letterboxing, scroll into view, panels inside player/fullscreen, and Chromium receipts at six windowed sizes plus 1920x1080 fullscreen; owner ruling 6 forbids narrowing that design.
- Basis: DEV-592 ticket Owner rulings — series ruling 1 (keep media-chrome, no new player library) still applies, and ruling 4 requires real-library receipts; `specs/PRODUCT.md` §3 makes the ticket Scope authoritative.
- Basis: recon-DEV-592 lines 9-12 — existing `BrowserPlayer.tsx:514-519` composes the controls under media-chrome, `BrowserPlayer.css:19-32` shows the current 16/9 frame and wrapping bar to replace, and the sole caller is `MovieDetailsView.tsx:394`, so no new layer or container ownership is needed.

## Q2 — Boost selection, reset, and in-flight activation

### Keel
[from Keel] DEV-592 Q2. How should a boost selection behave across Off, movie changes, and in-flight activation? I recommend defaulting/resetting state and gain to unity on every movie load, reusing the graph per media element, ignoring completion for superseded selections or sources, and treating legacy-key deletion on load as best effort. Only an eligible above-Off selection can create or resume the graph. Existing volume and mute continue to control playback and an unsuccessful activation must leave playback usable. This requires testing the source switch separately from remount/reload. Do you agree?

### Patron
Q2 ruling: Approved — default/reset boost state and gain to unity (Off) on every page and movie load, reuse the graph once per media element, ignore completion from superseded selections/sources, delete the legacy key on load best-effort, create/resume the graph only on an eligible above-Off selection, and keep volume/mute and usable playback on failed activation; test source switch separately from remount/reload.
- Basis: DEV-592 ticket Scope — boost is not saved, every page load and every movie starts at Off, localStorage read/write are removed and the old key deleted on load, no pending state, and only picking above Off creates/resumes the AudioContext (picking Off does not); owner ruling 5 supersedes DEV-569 saved boost and pending indication.
- Basis: DEV-592 ticket Must keep working / Acceptance — boost multiplies media-chrome volume/mute, AudioContext/media source are created once per element across re-render/remount/hot reload, reload and movie-change receipts show Off, and unit tests cover no storage read/write, old-key removal, and reset on movie change.
- Basis: recon-DEV-592 lines 11 and 15-17 — `useBrowserPlayer.ts:83,113-135,221-225,517-520,592-606` holds the legacy key/read/write/remembered state to remove, and `BrowserPlayer.test.tsx:2398-2562` legacy storage expectations must be replaced; DEV-503 series ruling 2 (storage failure never breaks playback) makes deletion best-effort.

## Q3 — Single-click versus double-click arbitration

### Keel
[from Keel] DEV-592 Q3. How should we distinguish a single video click from a double-click? I recommend deferring only the pointer single-click action long enough to cancel it on a recognized double-click, keeping the fullscreen toggle on the actual double-click gesture, and cancelling pending clicks on lifecycle transitions. Scope the arbiter to the video surface and leave keyboard/control activation immediate. The cost is a small delay before a pointer single-click takes effect. The regression must verify zero play/pause calls for a double-click. Do you agree?

### Patron
Q3 ruling: Approved — defer only the video-surface pointer single-click briefly so a recognized double-click cancels it, toggle fullscreen on the double-click gesture itself, cancel any pending click on lifecycle transitions, and keep keyboard/control activation immediate; the small pointer single-click delay is accepted, and tests must verify zero play/pause calls for a double-click.
- Basis: DEV-592 ticket Scope — a single click still plays/pauses, double-clicking the video toggles fullscreen and must leave play/pause state as it was (not toggle twice), and double-clicks on the control bar, menus, or CC panel do nothing extra.
- Basis: DEV-592 ticket Must keep working / Acceptance — hotkeys (Space/K and others) keep their scope, double-click enters/leaves fullscreen with playback state unchanged afterwards, a single click still toggles play, and unit tests cover double-click versus single click.
- Basis: recon-DEV-592 line 16 — no existing double-click or seek-hover implementation or test evidence exists in the scoped player files, so the arbiter is new ticket-required behaviour, not a change to an established mechanism.

## Q4 — Menu and controls keyboard ownership

### Keel
[from Keel] DEV-592 Q4. How should the menu and controls divide keyboard ownership? I recommend preserving the existing CC panel behavior and media-chrome hotkeys, using a settings parent with checked speed and boost submenus, retaining focus within the active surface on navigation, returning focus to the relevant trigger on Escape, and consuming slider/menu arrow input before global seek. Verify that the controls remain operable after auto-hide and in fullscreen, and use media-chrome preview time without a new dependency. The cost is explicit tests for the focus and interaction paths. Do you agree?

### Patron
Q4 ruling: Approved — preserve existing CC panel behaviour and media-chrome hotkeys, use a settings parent with checked Playback speed and Volume boost submenus, retain focus in the active surface, return focus to the relevant trigger on Escape, consume slider/menu arrows before global seek, verify operability after auto-hide and in fullscreen, and use media-chrome preview time with no new dependency; explicit focus/interaction tests are required.
- Basis: DEV-592 ticket Scope — gear opens settings with Playback speed and Volume boost items showing current values and checked submenus (boost Off/125/150/175/200/250/300%), menus and CC panel work in fullscreen, close on Escape/outside click, are keyboard-only usable, and open above the bar inside the player.
- Basis: DEV-592 ticket Must keep working / Acceptance — hotkeys Space/K, M, arrows ±10s, F, Escape, G/H, an open menu or focused slider takes the arrows otherwise they seek, seek hover uses media-chrome preview time, keyboard-only receipt covers gear/speed/boost/Escape and volume arrows, and Dependencies: None.
- Basis: recon-DEV-592 lines 9-10 and 15 — `BrowserPlayer.tsx:562-584` already holds the CC trigger and playback-speed settings to extend, and `BrowserPlayer.test.tsx:368-419,740+` already covers control-bar composition and the gear speed menu, so this extends existing ownership rather than adding a layer.

## Q5 — Permitted file scope (§2.3)

### Keel
[from Keel] DEV-592 Q5. What is the permitted file scope under charter §2.3? I recommend edits confined to the existing BrowserPlayer.tsx, BrowserPlayer.css, useBrowserPlayer.ts, and BrowserPlayer.test.tsx, with existing HLS/subtitle suites used for regression verification. Keep MovieDetailsView.tsx as an integration caller unless the tested open-to-view criterion forces a caller change under §2.3(6). No dependency changes, new project/layer, schema, API changes, Features:LocalPlay, secrets, or Process.Start. The cost is rebase coordination with DEV-584 in the shared test file, as the ticket states. Do you agree?

### Patron
Q5 ruling: Approved — implementation edits are confined to `BrowserPlayer.tsx`, `BrowserPlayer.css`, `useBrowserPlayer.ts`, and `BrowserPlayer.test.tsx`, with HLS/subtitle suites run as regression verification only; `MovieDetailsView.tsx` stays read-only unless the ticket-tested open-into-view criterion demonstrably forces a minimal caller change, which is then in scope as an AC-forced edit under §2.3(6) and must cite that criterion. No dependency, new project/layer, schema, API, `Features:LocalPlay`, secrets, or `Process.Start` change is permitted.
- Basis: recon-DEV-592 lines 8-17 — the existing implementation, styles, hook, and tests live in those four files, `MovieDetailsView.tsx:394` is the sole integration caller, and the HLS/subtitle suites are regression consumers.
- Basis: DEV-592 ticket Dependencies/Pipeline — Dependencies: None, and DEV-584 touches the same test file so whichever lands second rebases; ticket Scope names no dependency, schema, API, or local-play execution change.
- Basis: `specs/PRODUCT.md` §5 care list items 1-6 and recon-DEV-592 line 21 — no new dependency, project/layer, schema, public API shape, secret, or `Process.Start` change is implicated, and no `Features:LocalPlay` match exists in the scoped player files.

## Q6 — Review closing bar, round cap, and scope closure

### Keel
[from Keel] DEV-592 Q6. What review closing bar and round cap should apply? I recommend blocking all verified Critical and High findings, plus any verified in-scope violation of a ticket acceptance criterion irrespective of severity. Require the four passing web gates and complete real-library Chromium receipts, including the layout matrix, preview screenshot, and boost/audio and interaction checks. Cap at two review/fix rounds, up to two fix commits per round per pipeline, with unresolved above-bar items escalated through the existing PR process. Anything else is a follow-up issue, not a finding in this round. Do you agree, and if so is the remaining scope closed for Quill to draft?

### Patron
Q6 ruling: Approved — block on all verified Critical and High findings and on any verified in-scope ticket acceptance-criterion violation regardless of severity; require the four web gates passing and complete real-library Chromium receipts (layout matrix, seek-preview screenshot, boost/audio and interaction checks); cap at two review/fix rounds with up to two fix commits per round per pipeline, escalating unresolved above-bar items through the existing PR process and routing everything else to a follow-up, not this round. Remaining scope is closed for Quill to draft.
- Basis: DEV-592 ticket Acceptance — Chromium receipts at six windowed sizes plus 1920x1080 fullscreen on a real library movie (owner ruling 4), seek spanning at least 90% of player width, 200% boost about doubling analyser level, Off after reload/movie change, seek-hover screenshot, double-click/single-click and keyboard-only receipts, named unit tests, and web gates lint, typecheck, tests, check:vocabulary.
- Basis: recon-DEV-592 lines 14-21 — no implementation, tests, or gates were run in Phase A recon, so all of the above remains Build/review evidence still to earn, and no open §2.3 ruling was identified in the ticket scope.
- Basis: DEV-592 ticket Owner ruling 6 and `specs/PRODUCT.md` §3 — the layout is the owner's fixed design and must not be narrowed, so an acceptance-criterion violation blocks irrespective of its severity label.

## Sentry F2 — Gain through 300% and clipping (plan challenge)

### Keel
[from Keel] DEV-592 plan challenge, Sentry F2. Q2 and FR-014 preserve multiplicative gain through 300%, and SC-003 requires around 2x at 200%. Recommendation: keep existing gain behavior through the requested settings and record that loud source peaks can clip, with compression or limiter work routed to follow-up because it would change gain behavior and the agreed measurement contract. Keep all seven choices and require a matched post-gain measurement of unclipped samples.

### Patron
Sentry F2 ruling: Approved — keep pure multiplicative gain at all seven choices through 300%, record that loud source peaks can clip as accepted behaviour, add no compression or limiter in DEV-592, and verify gain with a matched post-gain measurement restricted to unclipped samples under otherwise comparable conditions.
- Basis: Q2 ruling above and `spec.md` FR-014 — boost multiplies on top of existing volume and mute, with gain at unity at Off; no dynamics processing is in that contract.
- Basis: `spec.md` FR-010 and SC-003 — the seven choices Off (100%), 125%, 150%, 175%, 200%, 250%, 300% are retained, and 200% must approximately double the measured analyser level against Off on the same real movie under comparable conditions; a limiter/compressor would break that linear measurement at exactly the levels being proven, so clipped samples are excluded from the measurement rather than the gain curve being changed.
- Basis: DEV-592 ticket scope — no compression/limiter is named; adding one would change gain behaviour and the agreed measurement contract, so it is out of scope for this ticket and a follow-up if ever pursued: noted, no ticket.
