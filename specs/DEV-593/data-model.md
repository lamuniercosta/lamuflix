# Data model: Subtitle side panel and Find subtitles popup (DEV-593)

**Date**: 2026-12-08 | **Source**: `spec.md` FR-001–FR-033; `brief.md` Frozen scope and Q4; ticket Scope `recon-DEV-593:28–104` (current note lines; the ticket-internal numbers in the note heading are historical)

This is a client-side view model. No server entity, DTO field, database table or generated contract changes (FR-031). Every field below restates a requirement that the ticket or a Patron ruling already fixes.

## Movie

- **Fields**: title, year.
- **Use**: popup title `Find subtitles · <title> (<year>)` (FR-010); scopes every search session and every batch (FR-014, FR-026).

## Installed subtitle track

- **Fields**: language, `release name · provider` label, persisted selection state.
- **Rules**:
  - Listed in the Subtitles tab after Off, grouped by language exactly as DEV-553 built them — same order, same labels, selection kept on reload (FR-004).
  - Group heading uses the full language name, the same name the popup's groups use (FR-004).
  - Labels wrap and are never cut short (FR-005).
- **Derived**: the "On this movie" test for a result row — a result whose provider, release name and language match a track on this movie (FR-019).

## CC side panel state

- **Fields**: open/closed, active tab (Subtitles or Options).
- **Rules**: docked right from player top to just above the control bar; about 22rem wide; full player width below about 36rem; inside the player at every tested size and in fullscreen; keeps both tabs and the close button; Options unchanged apart from the taller panel (FR-001–FR-003).
- **Rules**: opening starts no search; no language select, Add language, provider list, quota line, Download selected, spend line or search result appears (FR-007, FR-008).

## Search session

- **Fields**: movie, dialog instance, languages searched (preferred languages in configured order, then added languages), per-language state, per-provider progress.
- **Per-language state**: answering (heading shows how many providers have answered), results, no results, failed with Retry (FR-016, FR-020).
- **Transitions**:
  - Created on popup open; covers every preferred language across every enabled provider; results stream in as each provider answers (FR-014).
  - Extended only by explicit actions: **+ Add language** and per-language Retry (FR-014, FR-015, FR-020).
  - Ended by explicit dismiss: the popup closes, focus returns to **Find more subtitles**, and dialog-only search work is detached or cancelled (FR-011, FR-014).
- **Invariant**: a session is scoped to one movie and one dialog; results from a previous movie cannot appear for the newly shown movie (FR-014; Q4).

## Result row

- **Fields**: release name, match percent, hash-match evidence, download count, provider name, language group, tick state, ineligibility reason.
- **Rules**:
  - Columns are tick, Release, Match, Downloads, Provider; Release is the full release name and wraps, never cut short; Match is the percent with an "Exact file" mark for a hash match; Downloads is the compact count; Provider is the provider's name (FR-017).
  - Clicking anywhere on the row toggles its labelled checkbox; there is no per-row Get button (FR-018).
  - Order inside a group is match percent, then download count (FR-016).
- **Ineligibility reasons** (row stays visible, cannot be ticked):
  - `On this movie` — provider, release name and language match a track on this movie (FR-019).
  - Provider out of quota — shows when that provider's downloads reset, where known (FR-019).
  - Read-only library — no row can be ticked, one reason line sits above the table, and the results still show (FR-019).

## Provider summary

- **Fields**: name, state (answered, failed with its reason, off, out of quota), downloads left, known reset time.
- **Rules**: surfaced only in the footer provider line and its **Details** list; this is the only place quota shows apart from the spend line; no quota or provider text appears above the results (FR-021).

## Download bar state

- **Fields**: selected count, metered spend (when the selection spends metered quota), button label.
- **Rules**: shown only when at least one row is ticked; `Download and play` for one row, `Download n` for more (FR-022).

## Download batch

- **Fields**: movie, display-order snapshot of ticked rows taken at submission, per-row state, progress, single refresh marker, first successful row in the snapshot.
- **Per-row state**: waiting, done, failed with its reason, expired (FR-023).
- **Transitions**:
  - Submitted by the viewer; never automatic (FR-027).
  - Processed serially through the existing download route; one failure does not stop the rest; the bar reports progress (FR-023).
  - On completion the track list reloads exactly once, and the first successful row in popup display order becomes the active track with its captions showing (FR-024).
  - All rows succeeded → popup closes, side panel shows the new tracks with the active one checked (FR-025).
  - Any row failed or expired → popup stays open on those rows; successful rows show `On this movie` (FR-025).
- **Invariants**:
  - A submitted batch runs to completion for the same movie even if the popup is dismissed; reopening during the same batch shows progress and prevents duplicate submission (FR-026).
  - A batch from a previous movie cannot update the newly shown movie (FR-026).

## Popup shell state

- **Fields**: open/closed, trigger element for focus return.
- **Rules**: rendered inside the player so it shows in fullscreen; about 90% of player width up to about 64rem and up to 85% of player height; fills a narrow player; never pauses the video; suppresses player hotkeys while open (Space ticks a checkbox, arrows do not seek); keeps focus inside; announced as a dialog (FR-009, FR-012, FR-013, FR-030).
- **Dismissal**: close button, Escape, or a click outside; focus returns to **Find more subtitles** (FR-011).

## Relationships

- One movie → many installed subtitle tracks (side panel) and at most one active search session per open dialog.
- One search session → many result rows, grouped by language, and many provider summaries.
- One search session → at most one download batch at a time (reopening during a batch shows its progress and prevents duplicate submission).
- One download batch → one track refresh → updated installed subtitle tracks, with the first successful row in the snapshot active.
