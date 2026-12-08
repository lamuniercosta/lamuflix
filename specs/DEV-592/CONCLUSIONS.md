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

## Phase 2 plan challenge adjudication

Sources are the DEV-592 task note (lines 22–41), `recon-DEV-592` (lines 5, 8–21), the ticket and owner rulings cited in this document, and the three named challenge notes. The following dispositions apply to the planning artifacts.

### Sentry — Risk

| Finding | Disposition | Basis and resolution |
|---|---|---|
| F1 High | Accept with constraints | FR-012/014/015 and Q2 distinguish reusable element ownership from permanent retirement. Cancel pending work on detach or source/movie change. A retained element keeps its single binding and playable route, including a unity reset on movie load. Release the graph when the element is truly retired, disconnect owned nodes and close the owned context once. Test temporary same-element reuse, terminal retirement, a fresh element and late completions. |
| F2 High | Resolved by Patron | The ruling above keeps pure gain through 300%, accepts clipping on loud peaks and requires matched unclipped post-gain measurements. Compression or limiting is a follow-up idea. |
| F3 High | Accept cancellation and guard cases | FR-018 and Q3 require cancellation on unmount/remount, movie or source change, fullscreen change and when seek or a panel takes interaction ownership. A third click in the same recognized multi-click sequence and a context-menu gesture cannot leave a pending play toggle. Custom touch double-tap recognition and separate long-press gestures are follow-up ideas. Preserve browser-delivered video clicks and fullscreen controls. |
| F4 Medium | Accept | FR-020/021 and Q4 require keyboard operability. Keep controls available while focused, move focus from a slider hidden by width to mute, and reveal and focus the original gear/CC trigger on Escape when it is still mounted. Use the player as a focus fallback if that trigger is gone. |
| F5 Medium | Accept viewport and scroll clarification | FR-006 and Q1 require viewport fit and whole-player visibility on open. Use dynamic viewport sizing and a one-time, nearest-edge, non-animated reveal only when needed on windowed open. Verify resizing within the required Chromium matrix. A separate mobile orientation or dynamic-toolbar device matrix is a follow-up idea. |
| F6 Medium | Accept | Q1/Q6 and SC-001/003/005 assign computed geometry and signal/preview proof to Chromium. Use jsdom for structure and behavior, re-show and capture both rows with an explicit repeatable procedure, and record matched post-gain RMS measurements and the allowed relative error in T018. |
| F7 Medium | Accept with constraints | Q2 and FR-024 distinguish stale pending activation from live boost on an eligible same-movie source transition. Verify the established gain and graph survive on the same element; retain stale-completion rejection and eligibility guards. Do not infer an HLS implementation detail from the note. |
| F8 Low | Accept as rebase evidence | The brief requires a DEV-584 rebase if it lands first. Confirm both changes retain their named test cases after any shared-file resolution. |
| F9 Low | Accept | FR-016 and recon lines 15–17 support single-key removal with error handling. Q6 and SC-009 keep the four required gate outcomes and identify `check:api` as a lint subcheck with its actually observed result. |

### Ledger — Standards

| Finding | Disposition | Basis and resolution |
|---|---|---|
| 1 Medium | Accept | Keep T001/T003 before hook work. Pair the other red tests with their component slices and make each completed checkpoint green. The tasks all share the existing test file. |
| 2 Medium | Accept | T005/T011 and SC-001/002 assign structure to jsdom and actual width, wrap and drop order to T017 Chromium. |
| 3 Medium | Accept with timing deferred to Build | Q3 and ASSUMPTIONS approve a brief pointer delay. Use one named duration and fake timers, then record the chosen value and Chromium evidence in ASSUMPTIONS. Use the Sentry F3 transition list. |
| 4 Medium | Accept as file-scope guidance | Q5 keeps settings and arbitration inside `BrowserPlayer.tsx`. Keep local functions or components small where useful. A new file requires a cited Q5 ruling. |
| 5 Low | Accept command/report wording | Q6 and SC-009 name the required outcomes. T020 records lint, build and tests with their command exits and identifies the aggregate lint subchecks and build typechecks, including e2e. Backend-only gates are N/A. |
| 6 Low | Accept | Q5 and its SMOKE interpretation require reviewable evidence without changing test-file scope. Link the T017–T019 receipts from the delivery PR body and keep raw receipts outside tracked source. |
| 7 Low | Accept as existing policy | The constitution Coding Conventions and Principle VIII already govern comments and vocabulary. Surface both in the Build plan. |
| 8 Low | Accept | FR-016 and recon lines 15–17 support best-effort removal in a load effect, with any intentional empty catch justified under the existing comment exemption. Q5 still governs any AC-forced, tested caller edit. Contract chain and file-scope checks pass at planning. |

### Compass — Spec

| Finding | Disposition | Basis and resolution |
|---|---|---|
| 1 Medium | Accept | FR-016, US4 scenario 5 and recon line 17 require an unrelated-key and subtitle-preference preservation assertion in T001. |
| 2 Medium | Accept | FR-004 and US1 scenario 3 require expansion and collapse. T011 implements both. T005 covers observable state where available and T017 proves CSS behavior with separate hover and keyboard paths. |
| 3 Medium | Accept | FR-007/008 require true placement in Chromium. T006 checks DOM/fullscreen ownership, interaction and focus. T017/T019 check actual panel placement and subtitle visibility/placement. |
| 4 Low | Accept eligibility defense | FR-012/013 require the hook to refuse ineligible activation, even through its direct entry point. T003 must prove it before T009 is wired to the UI. T002 owns the selectable options and visible menu contract. |
| 5 Low | Accept | FR-006/022. T013 checks caller integration during Build, and T017 independently verifies real scrolling and viewport fit. Revisit T013 in scope if T017 demonstrates a caller problem. |
| 6 Low | Accept | FR-019. Add both arrow-precedence and fallback seek assertions. Preserve and verify baseline hotkeys through targeted tests and T019. |
| 7 Low | Accept editorial fix | Preserve SC-010's identifier and wording and put it after SC-009. |

## PLAN FROZEN

2026-12-08. The DEV-592 spec, plan and tasks on `feature/592-spec` are frozen for the owner spec PR. All 24 findings were dispositioned across Sentry, Ledger and Compass. Quill applied two numbered repair rounds. The final read-only Spec Kit analysis resolved the canonical feature directory and independently checked 24 functional requirements, 10 success criteria, four smoke checks and 23 unique delivery tasks. Requirement and evidence coverage is 38/38, with no unmapped tasks, unresolved planning findings or constitution departures. Shared-file tasks run in sequence, with audio lifecycle regressions green before menu wiring and component regressions paired with implementation slices.

T006 covers the existing settings surface before the new submenus are wired in T014. T006a and T019 cover the integrated menu focus and interaction contract. The SC-003 receipt treats a measured post-gain RMS ratio of 1.8–2.2 as approximately double. Build records the chosen pointer click arbitration interval against Chromium as an assumption.

Owner Gate 1 is pending the spec PR merge. Implementation, web gates and real-library Chromium receipts remain delivery work.

Frozen snapshot hashes (SHA-256):
- `spec.md`: `26153802c93224fe8fbf2fe152c4434c27245e085e44d3d199223aa4b4d463cb`
- `plan.md`: `344c1acbbe68390c370ce47e0b1de75ac8f27e7d747c5e77404a193ade047d3a`
- `tasks.md`: `8b8215c4c30999dd83383ddb8349ca42610675ecb30cee5eff31a33e065f767d`
