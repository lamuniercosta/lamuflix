---
status: accepted
---

# Render Find subtitles inside the fullscreen player

**Ticket** DEV-593 · **Accepted** 2026-12-08

## Context

The same Find subtitles popup must work in windowed and fullscreen playback. A document-root portal was considered. It sits outside the element Chromium displays in native fullscreen, so it cannot meet that requirement. The popup keeps focus inside while video continues playing and gives focus back to **Find more subtitles** on dismissal. [DEV-593 brief](../../specs/DEV-593/brief.md) · [Patron ruling Q2](../../specs/DEV-593/CONCLUSIONS.md#q2-numbered-adr)

## Decision

Render `FindSubtitlesDialog` and its backdrop inside the player element that enters fullscreen. `BrowserPlayer` coordinates visibility, the return-focus target and player hotkey suppression. Space acts on the focused checkbox and arrow keys cannot seek while the dialog is open. The close button, page-delivered Escape and the backdrop dismiss the dialog and return focus to **Find more subtitles** in the open CC panel. The backdrop consumes its dismissing interaction and playback continues.

Chromium may handle native fullscreen Escape without a reliable page keydown. On fullscreen exit with the dialog open, `BrowserPlayer` observes `fullscreenchange`, dismisses through the same path, keeps the panel open and restores **Find more subtitles** focus after the exit. Dismissal and focus restoration coordinate across both event paths. The modal Escape handler does not request a fullscreen exit.

A dialog opening owns one search generation for its movie. The movie-scoped player and acquisition hook own the viewer-submitted batch and retain its progress across dismiss and reopen. The dialog renders its state. [Patron ruling Q4](../../specs/DEV-593/CONCLUSIONS.md#q4-dialog-and-batch-lifecycle)

## Consequences

The popup follows the player into fullscreen. `BrowserPlayer` now coordinates the fullscreen transition with the dialog and CC panel focus paths, so those behaviors must be tested together. DOM tests cover modal Escape precedence, all dismissal paths and pointer and key isolation. For the native Chromium interaction receipt, press the real Escape key with the dialog open in native fullscreen. Verify fullscreen exit, dialog dismissal, retained CC panel, restored Find more focus and uninterrupted playback. Keep the fullscreen layout receipts. [DEV-593 plan](../../specs/DEV-593/plan.md#verification-approach)
