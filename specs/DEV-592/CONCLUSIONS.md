# DEV-592 grill conclusions

## Q1 — Layout approach

### Keel
[from Keel] DEV-592 Q1. How should the layout achieve the owner's fixed design? I recommend keeping both overlays under the existing media-chrome controller, using player-width containment for the drop order, capping the video canvas to the viewport with letterboxing, bringing the player fully into view on open, and keeping panels within that same fullscreen container. This preserves a single responsive layout and the existing control and subtitle ownership. The cost is real Chromium geometry evidence at all seven required configurations. Use the ticket mockup as the referenced acceptance authority for placement, order, and dropouts, with exact sizes and colours flexible. Please rule on this approach and confirm the ruling goes into specs/DEV-592/CONCLUSIONS.md.

### Patron
Q1 ruling: Approved — keep both overlay rows under the existing media-chrome controller, use player-width containment for the drop order, cap the player to the viewport with letterboxing, bring the player fully into view on open, and keep CC/menus inside the same fullscreen container; the ticket mockup is the acceptance authority for placement, order, and dropouts, with exact sizes and colours flexible.
- Basis: DEV-592 ticket Scope & Acceptance — two overlaid rows, full-width seek, never-wrapping row 2, player-width drop order (volume slider, then duration half), viewport fit with letterboxing, scroll into view, panels inside player/fullscreen, and Chromium receipts at six windowed sizes plus 1920x1080 fullscreen; owner ruling 6 forbids narrowing that design.
- Basis: DEV-592 ticket Owner rulings — series ruling 1 (keep media-chrome, no new player library) still applies, and ruling 4 requires real-library receipts; `specs/PRODUCT.md` §3 makes the ticket Scope authoritative.
- Basis: recon-DEV-592 lines 9-12 — existing `BrowserPlayer.tsx:514-519` composes the controls under media-chrome, `BrowserPlayer.css:19-32` shows the current 16/9 frame and wrapping bar to replace, and the sole caller is `MovieDetailsView.tsx:394`, so no new layer or container ownership is needed.
