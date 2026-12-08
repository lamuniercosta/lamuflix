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
