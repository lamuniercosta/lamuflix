# Feature Specification: Player controls: full-width seek bar, one compact control row, volume boost in the settings menu, player fits the window

**Feature Branch**: `feature/592-spec`

**Created**: 2026-12-08

**Status**: gate1: provisional

**Input**: DEV-592 ticket and the settled rulings in `specs/DEV-592/brief.md`, `specs/DEV-592/CONCLUSIONS.md` and `specs/DEV-592/ASSUMPTIONS.md`.

## What the User Will See

- **Where**: The browser player on a movie details page, in windowed and fullscreen playback.
- **What the user sees or does**:
  - Two control rows sit over the bottom of the video and appear and disappear together. The first is a seek bar across the width of the player. The second is a single line with play/pause, volume and time on the left and CC, settings (gear) and fullscreen on the right.
  - The volume slider opens beside the mute button on hover or keyboard focus and closes again. As the player narrows, the volume slider goes first, then the duration half of the time; current time, mute, play, seek, CC, gear and fullscreen stay.
  - The whole player, controls included, fits inside the browser window, the video letterboxes inside it, and opening the player brings it fully into view.
  - The gear opens a settings menu with **Playback speed** and, when the stream can take boost, **Volume boost**. Each shows its current value and opens a checked submenu. Volume boost offers Off (100%), 125%, 150%, 175%, 200%, 250% and 300%; Off is the reset. The bar carries no boost control, no percentage readout, no pending sentence and no Reset button.
  - Boost is never saved: every page load and every movie starts at Off and the menu reads `Off`.
  - Hovering the seek bar shows the time under the pointer.
  - A single click on the video plays or pauses; a double-click on the video toggles fullscreen and leaves the play/pause state as it was.
- **What it needs to show up**: The default application stack with at least one playable movie in the library. The Chromium receipts named in `brief.md` are captured against a real library movie.

### Smoke Test

- **SMOKE-001**: **Given** a movie is playing in the browser player with the controls showing, **When** the viewer looks at the player at 1920×1080, 1366×768, 1366×600, 1024×768, 768×1024 and 480×800 windowed and at 1920×1080 fullscreen, **Then** the seek bar spans at least 90% of the player width, the current time is visible, play, mute, seek bar, CC, gear and fullscreen are fully visible and clickable, the second row is a single line, and the bottom of the player is inside the window.
- **SMOKE-002**: **Given** the settings menu is open, **When** the viewer opens Volume boost and picks 150% before the reload proof, and picks 150% again, separately, before the movie-switch proof, **Then** each time the item shows `150%` with that entry checked; after the reload, and after opening the other movie, the item reads `Off`, the entry reads as checked at Off and the bar shows no boost control.
- **SMOKE-003**: **Given** a movie is playing, **When** the viewer hovers the seek bar, **Then** the media-chrome preview time under the pointer is shown; **When** the viewer double-clicks the video, **Then** fullscreen toggles and the play/pause state is unchanged; **When** the viewer single-clicks the video, **Then** playback toggles.
- **SMOKE-004**: **Given** the player is open, **When** the viewer uses the keyboard alone to reach the gear, change speed, change boost and close with Escape, and to reach volume and change it with the arrows, **Then** every action completes without a pointer.

## User Scenarios & Testing

### User Story 1 - Controls stay on screen at every size (Priority: P1)

As a viewer watching a movie in a small or short browser window, I want the seek bar to get the width and the rest of the controls to stay on one line, so that no control wraps away or falls off the bottom of the window.

**Why this priority**: The ticket's stated problem is that controls go missing at some window sizes and that boost takes more room than the seek bar. Owner ruling 6 forbids narrowing this design.

**Independent Test**: Render the player at the six windowed sizes and 1920×1080 fullscreen with the controls showing and measure the seek bar against the player width, the single-line second row and the player bottom against the window.

**Acceptance Scenarios**:

1. **Given** the controls are showing, **When** the player is measured at any tested size, **Then** the seek bar spans at least 90% of the player width and the second row is a single line whose longest text is the time display.
2. **Given** the second row is shown, **When** its left and right groups are read, **Then** play/pause, mute/volume and time are on the left and CC, gear and fullscreen are on the right.
3. **Given** the mute button is hovered or receives keyboard focus, **When** the volume control expands, **Then** the slider appears beside mute and collapses again when the hover or focus ends.
4. **Given** the player narrows, **When** items must drop, **Then** the volume slider drops first and the duration half of the time drops second, and current time, mute, play, seek, CC, gear and fullscreen remain available.
5. **Given** the controls auto-hide and show again, **When** they return, **Then** both rows show and hide together.

---

### User Story 2 - The player fits the window and panels stay inside it (Priority: P1)

As a viewer in a short or narrow window, I want the whole player inside the window and the CC panel and menus inside the player, so that I can reach every control and read subtitles.

**Why this priority**: Today the whole bar can sit below the bottom of the window, and panels must work in fullscreen and by keyboard.

**Independent Test**: Open a movie at each tested size and confirm the player bottom is inside the window, the player is brought fully into view on opening, and the CC panel and menus open above the controls inside the player in windowed and fullscreen playback.

**Acceptance Scenarios**:

1. **Given** any tested window size, **When** the player is displayed, **Then** its height is capped to the window, the video letterboxes inside the player, and the control bar is inside the window.
2. **Given** the player is opened, **When** the page settles, **Then** the entire player is in view, including when it started partly or wholly out of view.
3. **Given** the CC panel or a settings menu is opened, **When** it is displayed in windowed or fullscreen playback, **Then** it opens above the control bar, stays inside the player, closes on Escape and closes on an outside click.
4. **Given** the controls auto-hide, **When** subtitles are showing, **Then** the subtitles stay visible, and while the bar shows the subtitles move above it.
5. **Given** the CC panel and the menus, **When** the viewer uses the keyboard alone, **Then** each can be reached and used, focus stays inside the surface that is open, and Escape closes it and returns focus to the trigger it was opened from.
6. **Given** the controls have auto-hidden, or the player is in fullscreen, **When** the viewer shows the controls again, **Then** every control and both menus are operable, and the CC panel keeps its DEV-503 appearance.

---

### User Story 3 - Volume boost lives in the settings menu (Priority: P1)

As a viewer who wants louder playback, I want boost behind the gear with a checked list, so that the control bar keeps its width and boost is an explicit choice.

**Why this priority**: The ticket moves boost off the bar and makes an above-Off selection the activation gesture; DEV-569 FR-004 still governs AudioContext creation.

**Independent Test**: Open the gear, open Volume boost, pick each value, and confirm the checked state, the current value shown on the parent item, the analyser level at 200% against Off, and that opening the gear or picking Off creates no audio resources.

**Acceptance Scenarios**:

1. **Given** the gear is opened on a stream that can take boost, **When** the settings menu shows, **Then** it lists **Playback speed** and **Volume boost**, each showing its current value and each opening its own submenu.
2. **Given** the Volume boost submenu is open, **When** its entries are read, **Then** they are Off (100%), 125%, 150%, 175%, 200%, 250% and 300% as a checked list, and the current value is checked.
3. **Given** the Playback speed submenu is open, **When** its entries are read, **Then** the existing 0.5–2× choices are unchanged, the current speed is checked and the parent item shows that current speed; the existing speed choices, current value and checked state are covered by the existing player test file.
4. **Given** an eligible stream and a value above Off picked explicitly, **When** the selection is made, **Then** the player acquires or resumes the audio graph for that media element only as needed — reusing the graph already bound to that element and falling back to the native path when it cannot be bound. Opening the gear and picking Off acquire nothing.
5. **Given** Off is picked while boost is active, **When** the selection completes, **Then** boost is reset to unity and the parent item reads `Off`, and the reset itself acquires no new audio resources.
6. **Given** a stream that fails the existing same-origin eligibility check, or a browser without Web Audio, **When** the settings menu is opened, **Then** the Volume boost item is absent.
7. **Given** boost is active, **When** the viewer changes volume or mutes, **Then** boost multiplies on top of volume and mute silences at any boost.
8. **Given** boost has been activated for a media element, **When** the component re-renders, remounts or hot reloads, **Then** the audio context and media source for that element are not created again.

---

### User Story 4 - Boost is never saved (Priority: P1)

As a viewer, I want boost to start at Off for every page and every movie, so that a movie never plays louder than I asked for in this session.

**Why this priority**: The ticket supersedes DEV-569's saved boost and pending indication; nothing is persisted, so there is no pending state anywhere.

**Independent Test**: Set 150%, reload, and open another movie; confirm Off both times, confirm no boost storage read or write occurs and that the old saved key is removed on load, and confirm a storage failure leaves playback usable.

**Acceptance Scenarios**:

1. **Given** boost was set to 150%, **When** the page reloads, **Then** boost is reset to unity, the menu reads `Off` and Off is the checked entry.
2. **Given** boost was set to 150%, **When** another movie is opened, **Then** boost is reset to unity and the menu reads `Off`.
3. **Given** the player loads, **When** storage is inspected, **Then** no boost value is read or written and the old boost key is deleted on load.
4. **Given** the player loads and browser storage fails, **When** playback starts, **Then** playback remains usable.
5. **Given** unrelated browser storage, including subtitle preferences, **When** the player loads, **Then** it is preserved.

---

### User Story 5 - Seek preview, click arbitration and keyboard ownership (Priority: P2)

As a viewer, I want the time under the seek pointer, fullscreen on a double-click and unchanged hotkeys, so that the additions do not disturb existing control.

**Why this priority**: These are the ticket's two small additions plus the preserved hotkey and focus rules; they are required but secondary to the layout and boost changes.

**Independent Test**: Hover the seek bar for a preview timestamp; single-click and double-click the video and count play/pause calls; run the preserved hotkeys with a focused slider and an open menu.

**Acceptance Scenarios**:

1. **Given** the pointer is over the seek bar, **When** the viewer hovers, **Then** the time under the pointer is shown.
2. **Given** the video surface, **When** the viewer single-clicks, **Then** playback toggles exactly once.
3. **Given** the video surface, **When** the viewer double-clicks, **Then** fullscreen toggles and playback state is unchanged, with no play/pause action.
4. **Given** the control bar, a menu or the CC panel, **When** the viewer double-clicks, **Then** nothing extra happens.
5. **Given** Space/K, M, seek arrows ±10 s, F, Escape and G/H subtitle delay, **When** they are used, **Then** each keeps its existing behaviour.
6. **Given** a focused slider or an open menu, **When** the arrow keys are pressed, **Then** the slider or menu takes them; otherwise the arrows seek.

### Edge Cases

- A window shorter than the 16:9 player height: the player is capped to the window and the video letterboxes rather than pushing the controls off-screen.
- A player that opens with any part out of view, or wholly offscreen: the conditional open reveal brings the whole player into view; a player already fully in view is not scrolled.
- A player narrow enough that both the volume slider and the duration would drop: the drop order is slider first, then duration, and current time, mute, play, seek, CC, gear and fullscreen stay.
- A boost selection that completes after the viewer picked another value or switched source: the superseded completion is ignored.
- A boost activation that fails, or a source that cannot be bound: playback stays usable on the native path.
- Browser storage unavailable or throwing on load: playback stays usable and the legacy key deletion is best effort.
- A double-click landing while a single-click action is pending: the pending single-click action is cancelled.
- A lifecycle transition while a single-click action is pending: the pending action is cancelled. The transitions are unmount and remount, movie change, source change, `fullscreenchange`, the seek bar or an open panel taking interaction ownership, and a context-menu gesture.
- A third click inside the same recognized multi-click sequence: it leaves no pending play/pause toggle behind.
- A touch double-tap or long-press on the video: no custom gesture is recognised; only browser-delivered click and double-click handling applies.
- Escape closing a panel or menu whose trigger is no longer mounted: focus falls back to the player rather than being lost.
- A width-hidden volume slider that still holds focus: focus moves to the mute button so it is never left on a hidden control.
- A temporary detach, remount or hot reload of a retained media element: one playable binding stays alive; only final retirement disconnects the owned nodes and closes the owned context, once.
- An open menu or the CC panel during fullscreen: it stays inside the player and closes on Escape and outside click.

## Requirements

### Functional Requirements

- **FR-001**: The player MUST overlay two control rows on the video and MUST show and hide them together.
- **FR-002**: The first row MUST be a seek bar spanning at least 90% of the player width at every tested size.
- **FR-003**: The second row MUST stay on one line, with play/pause, mute/volume and time on the left and CC, settings and fullscreen on the right, and MUST hold no text longer than the time display.
- **FR-004**: The volume slider MUST expand beside the mute button on hover or keyboard focus and MUST collapse again afterwards.
- **FR-005**: The rows MUST adapt to the player width, not the window width, and MUST drop the volume slider first and the duration half of the time second as the player narrows. Current time, mute, play, seek, CC, gear and fullscreen MUST stay available whenever the controls show.
- **FR-006**: The player MUST be capped to the browser viewport, MUST letterbox the video inside it, and MUST be brought entirely into view when it opens. The open reveal is conditional: it runs when any part of the player is out of view, including when the player is wholly offscreen.
- **FR-007**: The CC panel and the settings menus MUST open above the controls, MUST stay inside the player, MUST work in fullscreen and by keyboard alone, and MUST close on Escape and on an outside click.
- **FR-008**: Subtitles MUST stay visible while the controls auto-hide and MUST move above the bar while it shows.
- **FR-009**: The settings menu MUST contain **Playback speed** and **Volume boost**, each showing its current value and opening its own checked submenu. The existing 0.5–2× speed choices MUST be kept. FR-013 governs when the Volume boost item is absent.
- **FR-010**: The Volume boost submenu MUST offer Off (100%), 125%, 150%, 175%, 200%, 250% and 300% as a checked list. Selecting Off MUST reset boost.
- **FR-011**: The control bar MUST NOT contain a boost slider, a boost percentage readout, a pending sentence or a Reset boost button, and boost MUST have no remembered or pending state.
- **FR-012**: Opening the gear or choosing Off MUST NOT acquire audio resources. An explicit eligible selection above Off MUST be the activation gesture, and it MUST acquire or resume the graph for that media element only as needed — reusing an existing per-element graph and falling back to the native path when the graph cannot be bound. Any activation still in flight MUST be cancelled when media-element ownership or the source changes.
- **FR-013**: A stream that fails the existing same-origin eligibility check, or a browser without Web Audio, MUST omit the Volume boost item. This is the only condition under which the item is absent. The hook MUST also refuse an ineligible selection at its own entry point, not only through the menu.
- **FR-014**: Boost MUST multiply on top of the existing volume and mute, and mute MUST silence at any boost. Gain MUST stay purely multiplicative through 300%; loud source peaks MAY clip and no compressor or limiter is added. The audio context and media source MUST be reused for the same media element across render, remount and hot reload: a temporary detach, remount or hot reload of a retained element MUST keep exactly one playable binding, and the applied gain and the graph MUST survive an eligible same-movie source change on that same element. On final retirement of the media element the owned nodes MUST be disconnected and the owned context MUST be closed exactly once.
- **FR-015**: Boost MUST begin at Off, with gain at unity, on every page load and on every movie load. A new movie MUST reset boost to unity even when the same media element is kept, and a newly activated media element MUST start at unity.
- **FR-016**: The player MUST NOT read or write any boost storage value and MUST delete the old boost key by exact key in a load effect as a best effort, so that storage that throws leaves playback usable. Unrelated storage entries, including subtitle preferences, MUST survive the load.
- **FR-017**: Hovering the seek bar MUST show the time under the pointer using media-chrome's preview time. Composing media-chrome's preview-time element in the existing player is permitted; no new dependency is added.
- **FR-018**: A single click on the video MUST toggle play/pause. A recognized double-click on the video MUST toggle fullscreen and MUST NOT invoke play/pause. Controls, menus and the CC panel MUST have no extra double-click action.
- **FR-019**: The hotkeys Space/K, M, seek arrows ±10 s, F, Escape and G/H subtitle delay MUST be preserved. A focused slider or an open menu MUST take the arrow keys; otherwise the arrows MUST seek.
- **FR-020**: While the CC panel or a settings menu is open, keyboard focus MUST stay within that active surface, and Escape MUST close it and MUST return focus to the trigger it was opened from when that trigger is still mounted.
- **FR-021**: Every control and both menus MUST remain operable after the controls auto-hide and show again, and in fullscreen. The CC panel MUST keep its DEV-503 appearance.
- **FR-022**: Implementation MUST stay inside the approved file scope: `BrowserPlayer.tsx`, `BrowserPlayer.css`, `useBrowserPlayer.ts` and `BrowserPlayer.test.tsx`. `MovieDetailsView.tsx` MUST stay unchanged unless proving or fixing the open-into-view criterion forces a minimal caller edit, which MUST cite that criterion under charter §2.3(6).
- **FR-023**: No dependency, new project or layer, schema, public API shape, `Features:LocalPlay`, secret or `Process.Start` change is permitted.
- **FR-024**: A boost activation that completes after the viewer picked another value, after media-element ownership changed, or after the source changed, MUST be ignored. A pending activation MUST be cancelled on those transitions. This rejects superseded and late completions. An eligible same-movie source change on the same element alone does not reset applied gain, and the active gain and graph are kept; a new movie starts at Off with gain at unity, and explicit Off and the initial page load still reset as FR-010 and FR-015 specify.

## Success Criteria

### Measurable Outcomes

- **SC-001**: At 1920×1080, 1366×768, 1366×600, 1024×768, 768×1024 and 480×800 windowed and 1920×1080 fullscreen, with the controls showing on a real library movie, the seek bar spans at least 90% of the player width, the current time is visible, play, mute, seek bar, CC, gear and fullscreen are fully visible and clickable, the second row is a single line and the bottom of the player is inside the window.
- **SC-002**: The narrow-width drop order matches the owner mockup: the volume slider goes first, then the duration half of the time.
- **SC-003**: Choosing 200% in Volume boost approximately doubles the measured post-gain linear RMS level against Off, measured on the same quiet, unclipped excerpt of the same real movie at identical track, base volume and unmuted state, on the same already-activated graph with no activation caused by Off; a ratio of 1.8–2.2× counts as about double. The bar shows no boost control.
- **SC-004**: With 150% set and shown as the checked value before the reload proof, and with 150% set and shown as the checked value separately before the movie-switch proof, the reload and the other movie both show boost Off, with Off checked in the submenu and the menu reading `Off`.
- **SC-005**: A seek-hover screenshot shows the media-chrome preview time under the pointer.
- **SC-006**: Double-clicking the video enters and leaves fullscreen with the playback state unchanged afterwards, and a single click still toggles play. The automated regression records zero play/pause calls for a double-click and one for a single click.
- **SC-007**: A keyboard-only pass reaches the gear, changes speed, changes boost, closes with Escape, and changes volume with the arrows. Focus stays inside the open surface during the pass and Escape returns focus to the gear trigger.
- **SC-008**: Automated tests in the existing player test file cover the menu values and checked state, the existing speed choices with their current value and checked state, no boost storage read or write plus best-effort old-key removal, boost reset to unity on movie change, rejection of superseded selection and source completions, the hidden item for an ineligible stream, focus retention and Escape focus return, and double-click versus single click, with the existing HLS and subtitle regressions still passing.
- **SC-009**: The web gates lint, typecheck, tests and `check:vocabulary` pass. A scope-empty gate exit is reported with the pipeline's skip vocabulary and is never reported as a pass.
- **SC-010**: After the controls auto-hide and show again, and in fullscreen, every control and both menus are reachable and operable by keyboard and pointer, including the CC surface, and the CC panel shows its DEV-503 appearance.

## Assumptions

- The existing media-chrome controller, control composition and subtitle ownership stay in place; no new player library or dependency is introduced (DEV-503 series ruling 1).
- The CC panel keeps its DEV-503 appearance.
- The owner-agreed `player-controls-mockup.png` governs placement, order and narrow-width omissions; exact colours and dimensions are flexible.
- A short delay before a pointer single-click on the video takes effect is accepted so a recognized double-click can cancel it; keyboard and control activation remain immediate. The grill set no fixed delay. One named arbitration duration is chosen and recorded with its Chromium evidence in `ASSUMPTIONS.md` at Build, tagged `[assumed]` per the existing assumptions convention.
- Custom touch double-tap recognition and separate long-press gestures are outside this contract; browser-delivered click and double-click handling stays in scope.
- Loud source peaks may clip at high boost. Pure multiplicative gain through 300% is the agreed behaviour and no compressor or limiter is added (Patron Sentry F2 ruling in `CONCLUSIONS.md`).
- Owner rulings 1, 2 and 4 from DEV-503 remain in force. Ruling 5 supersedes only the DEV-569 row placement, 1% slider, pending indicator and saved boost; DEV-569 FR-004 still governs audio context activation.
- DEV-584 touches the same test file; whichever lands second rebases.
- The ticket has no delivery dependencies, and its scope is frozen for this review cycle.
