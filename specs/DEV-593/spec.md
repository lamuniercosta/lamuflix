# Feature Specification: Subtitle side panel and Find subtitles popup

**Feature Branch**: `feature/593-spec`

**Created**: 2026-12-08

**Status**: gate1: provisional

**Input**: Ticket DEV-593 (size L); grill-closed `brief.md` (Q1–Q6); `CONCLUSIONS.md`; Maestri notes `DEV-593`, `recon-DEV-593`; `specs/PRODUCT.md`. Quill invents no decision beyond the brief.

**Recon citation convention**: `recon-DEV-593` citations below use **current note line anchors** — playback evidence `:18–23`, verbatim ticket Scope `:28–104` (Must keep working `:91–104`), verbatim ticket Acceptance `:109–140` (Chromium receipts `:110–124`, web tests `:125–135`, e2e `:136–139`, Web gates `:140`). The ticket-internal line numbers printed inside the note headings (`ticket lines 32-111`, `ticket lines 113-147`) are **historical** and are not used as anchors.

## Owner question — Gate 1

None. No ticket contradiction and no constitution departure (`brief.md` Frozen scope; Q6; `specs/PRODUCT.md` §5; `CONCLUSIONS.md` Q1–Q6 — "No owner checkbox and no blocked structural" on every ruling). Ordinary owner Gate 1 remains **pending** until the user merges the Spec Kit PR. Assigned artifacts that are not open decisions: Palette `specs/DEV-593/design.md` (Q1, complete), Keel's numbered ADR `docs/adr/0058-in-player-find-subtitles-dialog.md` (Q2, complete), and Rigger's recording of the `ui:` tag on DEV-593 (Q1, open).

## Clarifications

### Session 2026-12-08

- Q: Interactive `/speckit-clarify` after grill closure — any remaining critical ambiguity for drafting? → A: None. UI classification and design artifact (Q1), ADR (Q2), web file boundary including the deliberate §2.3 item 6 ruling (Q3), search and batch lifecycle (Q4), build and evidence order (Q5), and the closing contract (Q6) are settled in `brief.md` and `CONCLUSIONS.md`. `brief.md` records zero open decisions, zero assumptions and zero owner checkboxes. Conductor asked Quill to run specify/clarify/plan/tasks/checklist in one ask without inventing decisions. No `[NEEDS CLARIFICATION]` markers appear in this spec. Any gap Quill cannot close from `brief.md` / `CONCLUSIONS.md` goes to `DRAFTING_RECEIPT.md` as `needs decision:`.

## What the User Will See *(mandatory)*

- **Where**: Browser player, CC button side panel (`SubtitlePanel` / `SubtitlesTab` in the playback feature).
- **What the user sees or does**: CC opens a panel docked on the right of the player, from the top of the player to just above the control bar, about 22rem wide and the full player width when the player is narrower than about 36rem. It keeps the Subtitles and Options tabs and the close button, stays inside the player at every tested size and in fullscreen. The Subtitles tab lists only the tracks this movie has: Off, then the tracks grouped by language as DEV-553 built them, with full language names, wrapping `release name · provider` labels, and the persisted selection. Below the list sits **Find more subtitles**; with no tracks the tab says the movie has no subtitles yet and shows the same button. The tab no longer shows the language select, Add language, the provider list, quota lines, Download selected, spend lines or search results, and opening CC starts no search.
- **What it needs to show up**: Default Compose stack with the browser player, a library movie, and subtitle track listing available through the existing subtitle routes and generated types. For the no-tracks state, a movie with no installed subtitle tracks.

- **Where**: Browser player, **Find subtitles** popup (`FindSubtitlesDialog` in the playback feature).
- **What the user sees or does**: **Find more subtitles** opens a modal rendered inside the player so it shows in fullscreen, about 90% of the player width up to about 64rem and up to 85% of its height, filling a narrow player, titled `Find subtitles · <title> (<year>)`. It closes with its close button, with Escape, or with a click outside it, and focus returns to the Find more button. The video keeps playing behind it. While it is open the player hotkeys are off — Space ticks a checkbox instead of pausing and the arrow keys do not seek — and focus stays inside the popup. Opening starts one search for every preferred language across every enabled provider, and results fill in as each provider answers.
- **What it needs to show up**: The same movie plus at least one enabled subtitle provider; a search session is scoped to that movie and that dialog.

- **Where**: Browser player, **Find subtitles** popup — results table, group headings, header and footer.
- **What the user sees or does**: Results are a table grouped by language, one heading per group carrying its count, groups in preferred-language order followed by added languages, rows ordered by match percent then download count inside a group. Columns are tick, Release (full release name, wrapping, never cut short), Match (percent, with an "Exact file" mark for a hash match), Downloads (compact count), Provider (provider name). Clicking anywhere on a row toggles its labelled checkbox; there is no per-row Get button. Rows that cannot be ticked stay visible and say why on the row: "On this movie", provider out of quota with the reset time where known, or — for a read-only library — one reason line above the table with every tick disabled while the results still show. Group headings say how many providers have answered while providers are still answering, a language with no results says so, and a language whose search failed has a Retry in its heading. **+ Add language** in the header adds a group. The footer left shows one provider line (for example `4 providers answered · BSPlayer not answering · Details`) whose **Details** opens the per-provider list — name, state (answered, failed with its reason, off, or out of quota), and downloads left with the reset time where known — and this is the only place quota totals show apart from the spend line. No quota or provider text appears above the results.
  - **Three distinctions that keep the placement rules unambiguous**: (a) the installed track labels in the side panel (`release name · provider`) and the per-result **Provider** cell (one provider's name on one result row) are required content and are not provider summaries; (b) the in-row quota reset reason on an out-of-quota row is required row content, while quota **totals** — downloads left and reset times across providers — stay in the footer provider line, **Details** and the spend line; (c) the read-only library reason line above the table is a reason, not a quota or provider summary, and the prohibition in SC-004 still holds for the side panel and above the first result group.
- **What it needs to show up**: At least two enabled providers for the two-provider evidence; a movie with searchable candidates in more than one language for the multi-group evidence; a provider whose quota or state is known for the provider-line and Details evidence.

- **Where**: Browser player, **Find subtitles** popup — download bar and ticked rows.
- **What the user sees or does**: With at least one row ticked the footer right shows the download bar: "n selected", the metered spend when the selection spends metered quota (for example `uses 1 of 17 OpenSubtitles downloads left`), and a button reading **Download and play** for one row or **Download n** for more. During a download each ticked row shows waiting, done, or failed with its reason, an expired candidate says so on its row, one failure does not stop the rest, and the bar says how far the batch has got. After the download the track list reloads once, the first successful row in the order the popup shows them becomes the active track and its captions show. When every row succeeded the popup closes and the side panel shows the new tracks with the active one checked; when any row failed or expired the popup stays open on those rows and the successful rows now show "On this movie".
- **What it needs to show up**: The existing subtitle download route and the existing track refresh; no new endpoint, DTO field, generated artifact or dependency.

### Smoke Test *(mandatory when something is visible)*

- **SMOKE-001**: **Given** a library movie with at least two installed subtitle tracks in one language, **When** the viewer presses CC in the browser player, **Then** the side panel opens docked on the right of the player showing Off and the installed tracks under their language heading with wrapping `release name · provider` labels, a **Find more subtitles** button below the list, and no language select, provider list, quota line or search results, and no search starts.
- **SMOKE-002**: **Given** the same movie and at least two enabled subtitle providers, **When** the viewer presses **Find more subtitles**, **Then** a modal titled `Find subtitles · <title> (<year>)` opens over the still-playing video, results fill in grouped by language with tick / Release / Match / Downloads / Provider columns, and pressing Escape closes it and returns focus to **Find more subtitles**.
- **SMOKE-003**: **Given** the popup showing results from two providers, **When** the viewer ticks two rows and presses **Download 2**, **Then** the popup closes, the side panel lists two new tracks, and the first downloaded row in popup display order is the active track with its captions on screen.
- **SMOKE-004**: **Given** the popup showing results and one row whose provider, release name and language match a track already on the movie, **When** the viewer looks at that row, **Then** it stays visible with "On this movie" and cannot be ticked, and no quota or provider text appears above the first result group.

## Scope

**In scope** (`brief.md` Frozen scope; Q1–Q6; ticket Scope `recon-DEV-593:28–104`; ticket Acceptance `recon-DEV-593:109–140`):

1. **CC side panel**: right-docked panel from player top to above the control bar, about 22rem wide, full player width below about 36rem, inside the player at every tested size and in fullscreen, keeping the Subtitles and Options tabs and the close button, with the Options tab unchanged apart from the taller panel.
2. **Subtitles tab**: installed tracks only — Off, then DEV-553 grouping, order and persisted selection, full language names shared with the popup, wrapping `release name · provider` labels, **Find more subtitles** below the list including the no-tracks state, no search on open, and no acquisition controls, provider summaries or quota.
3. **Find subtitles popup**: in-player modal with its sizing, title, three dismissal methods, focus return, focus containment, player-hotkey suppression, and uninterrupted video.
4. **Search and results**: one scoped search session on open across preferred languages and all enabled providers with streamed results, explicit Add language and per-language Retry, grouped table with counts, ranking, columns, row-click ticking, labelled checkboxes, ineligible rows with on-row reasons, read-only library behaviour, group states, provider progress, the footer provider line and **Details**.
5. **Download and playback**: download bar with count, metered spend and button labels; serial viewer-initiated batch through the existing route; per-row waiting / done / failure and expiry; batch progress; failure isolation; one track refresh; display-order activation with captions; all-success close; partial-failure retention with "On this movie" on successes.
6. **Boundary**: existing subtitle routes and generated TypeScript types supply the data; delivery stays inside the Q3 web file envelope; API shape, generated artifacts, databases, dependencies, configuration, `Features:LocalPlay` and backend tests are out of scope.

**Out of scope**:

- New or changed API routes, DTO field sets, status codes, generated OpenAPI/TypeScript artifacts, database schema, NuGet/npm dependencies, configuration, `Features:LocalPlay`, secrets, `Process.Start`, and backend tests (`brief.md` File envelope; `recon-DEV-593:18–23`).
- Any tracked edit, deletion or rewrite outside the Q3 envelope; that returns to Patron for a fresh ruling.
- Deleting or renaming installed subtitle tracks, per-row Get buttons, automatic downloads, and any panel content other than what the frozen scope names.
- Palette `design.md`, the numbered ADR, and the `ui:` tag recording — assigned artifacts owned by Palette, Keel and Rigger (`brief.md` Q1, Q2); this spec neither creates nor edits them.
- The web e2e runner configuration; the supplemental Q3 ruling authorizes targeted selector and navigation rebinding in exactly three existing e2e specs plus the new ticket-required e2e, and nothing else.
- Anything else is a follow-up issue, not a finding in this round; a follow-up ticket requires Critical or High severity, broken behaviour, or an owner request, otherwise it is recorded as `noted, no ticket` in `specs/DEV-593/CONCLUSIONS.md`, and Patron decides while Rigger alone files (`brief.md` Q6).

**Precedence**: Ticket Scope and Acceptance (`recon-DEV-593:28–104` and `:109–140`) are approved authority (`specs/PRODUCT.md` §3). `brief.md` Q1–Q6 and `CONCLUSIONS.md` govern plan boundaries. Quill invents no decisions. The Spec Kit PR remains `specs/**` only.

**Dependencies**: DEV-552, DEV-553, DEV-501 and DEV-507 behaviour must keep working and is regression-first work (`brief.md` Q5; `recon-DEV-593:91–104`). Baseline at intake HEAD `187f0beadd129bd1a326795272eebfa099495a9c`: 195 of 195 targeted Vitest tests passing, clean direct typecheck and lint, intake wrapper result `SKIPPED (scope-empty)` (`DEV-593` note lines 16–19). Production work starts only after Gate 1 (`brief.md` Q5).

## Domain vocabulary *(spec-local restatement of ticket and brief meanings only)*

**CC side panel**
The player panel opened by the CC button. Docked on the right of the player from player top to just above the control bar; about 22rem wide; full player width below about 36rem; inside the player at every tested size and in fullscreen.
_Avoid_: a document-root overlay; search controls, provider summaries or quota inside it; starting a search when it opens

**Find subtitles popup**
The modal opened by **Find more subtitles**, rendered inside the player so it shows in fullscreen. Title `Find subtitles · <title> (<year>)`; about 90% of player width up to about 64rem and up to 85% of player height; fills a narrow player. Owns focus and hotkey arbitration while open.
_Avoid_: pausing the video; letting player hotkeys through; rendering it outside the player boundary

**Search session**
The single search started when the popup opens, scoped to the movie and the dialog: every preferred language across every enabled provider, streamed as providers answer. Added languages and per-language Retry are explicit actions that extend it. Explicit dismiss closes the popup, restores focus, and detaches or cancels dialog-only search work.
_Avoid_: a second session started by opening CC; a session that survives a dismiss and mutates a newly shown movie

**Result row**
One candidate in the grouped results table: tick, Release, Match, Downloads, Provider. Clicking anywhere on the row toggles its labelled checkbox. A row that cannot be ticked stays visible and carries its reason on the row.
_Avoid_: a per-row Get button; hiding ineligible rows; truncating or ellipsising Release

**Download batch**
The viewer-submitted set of ticked rows: snapshotted in display order at submission, processed serially through the existing download route, with one track refresh afterwards and activation of the first successful row in that snapshot. A submitted batch runs to completion for the same movie.
_Avoid_: automatic downloads; parallel downloads; more than one track refresh; activation of a row outside display order

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Side panel lists this movie's tracks (Priority: P1) 🎯 MVP

The viewer presses CC and gets a right-docked panel that lists only the subtitles this movie already has, with the acquisition controls gone and no search started.

**Why this priority**: It is the ticket's headline layout change and the visible half of the "side panel lists this movie tracks" summary (`DEV-593` note line 5; ticket Scope `recon-DEV-593:31–43`).

**Independent Test**: Web tests in `subtitlesTab.test.tsx` / `BrowserPlayer.test.tsx` assert panel geometry classes and containment, both tabs and the close button, Off plus DEV-553 grouping / order / persisted selection, full language names, wrapping labels, the Find more button including the no-tracks state, absence of the removed controls, and that opening CC starts no search.

**Acceptance Scenarios**:

1. **Given** a movie with installed tracks in more than one language, **When** the viewer opens CC, **Then** the panel appears docked on the right from the player top to just above the control bar, about 22rem wide, with Subtitles and Options tabs and a close button, and the Subtitles tab shows Off followed by the tracks grouped by language in the DEV-553 order with the persisted selection.
2. **Given** a player narrower than about 36rem, **When** the viewer opens CC, **Then** the panel takes the full player width and stays inside the player.
3. **Given** a movie with no installed tracks, **When** the viewer opens CC, **Then** the tab says the movie has no subtitles yet and shows **Find more subtitles**.
4. **Given** the panel is open, **When** the viewer looks at the Subtitles tab, **Then** no language select, Add language, provider list, quota line, Download selected, spend line or search result appears, and no search has started.

---

### User Story 2 - Find subtitles popup shell, focus and hotkeys (Priority: P1)

**Find more subtitles** opens an in-player modal that shows in fullscreen, dismisses three ways with focus returned, keeps the video playing, and takes over focus and hotkeys while open.

**Why this priority**: The ticket makes the popup the only place search happens and fixes its fullscreen, dismissal and keyboard behaviour (`recon-DEV-593:45–52`, Acceptance `:128–129`).

**Independent Test**: Web tests assert popup rendering inside the player boundary, sizing, title, dismissal by close button / Escape / outside click with focus returning to Find more, video not paused, Space ticking a checkbox rather than pausing, arrow keys not seeking, focus containment, and the dialog announcement.

**Acceptance Scenarios**:

1. **Given** the side panel is open, **When** the viewer presses **Find more subtitles**, **Then** a modal opens over the player titled `Find subtitles · <title> (<year>)`, about 90% of the player width up to about 64rem and up to 85% of its height, and the video keeps playing.
2. **Given** the popup is open in fullscreen, **When** the viewer looks at the player, **Then** the popup is visible inside the player.
3. **Given** the popup is open, **When** the viewer dismisses it with the close button, with Escape, or with a click outside it, **Then** the popup closes and focus returns to the **Find more subtitles** button, and playback state and position are unchanged. A page-delivered Escape closes only the dialog; **and given** the player leaves native fullscreen with the popup open, **Then** the popup closes once through the same dismiss path, the CC panel stays open, **Find more subtitles** has focus, and playback is uninterrupted.
4. **Given** the popup is open with a checkbox focused, **When** the viewer presses Space, **Then** that focused checkbox toggles and the video does not pause; **and when** the viewer presses an arrow key, **Then** the video does not seek and no checkbox toggles. Focus stays inside the popup in both cases.

---

### User Story 3 - Search, grouped results and provider line (Priority: P1)

Opening the popup searches every preferred language across every enabled provider, streams results into a grouped table with counts, ranking, tickable rows, visible ineligible rows with reasons, group states, Add language, Retry, and a footer provider line with Details.

**Why this priority**: This is the ticket's stated purpose — the release, match, downloads and provider of each file can be read in full in a larger popup (`recon-DEV-593:29`, `:53–80`).

**Independent Test**: Web tests assert search on open across preferred languages and providers, streamed group headings with counts, group order, ranking inside a group, the five columns, row-click toggling with labelled checkboxes, "On this movie" and out-of-quota rows untickable, read-only library behaviour, no-results and failed-search Retry states, Add language, the footer provider line and Details contents, and that results from a previous movie cannot appear for the newly shown movie.

**Acceptance Scenarios**:

1. **Given** the popup opens, **When** providers answer, **Then** one search runs for every preferred language across every enabled provider and results fill in as each provider answers, with each group heading showing its count and, while providers are still answering, how many have answered.
2. **Given** results in several languages, **When** the table renders, **Then** groups follow the preferred languages in their configured order followed by any added languages, and inside a group rows are ordered by match percent then download count.
3. **Given** a result row, **When** the viewer clicks anywhere on it, **Then** its labelled checkbox toggles, and the Release cell shows the full release name without truncation.
4. **Given** a result whose provider, release name and language match a track on this movie, **When** the table renders, **Then** that row stays visible showing "On this movie" and cannot be ticked.
5. **Given** a provider with no downloads left, **When** its rows render, **Then** they stay visible, cannot be ticked, and show when that provider's downloads reset where known.
6. **Given** a read-only library, **When** the popup opens, **Then** the search still shows the results, one line above the table gives today's reason, and no row can be ticked.
7. **Given** a language with no results and a language whose search failed, **When** their groups render, **Then** the first says it has no results and the second offers Retry in its heading.
8. **Given** the popup footer, **When** the viewer reads it, **Then** one provider line summarises the providers and offers **Details** listing each provider's name, state, failure reason, downloads left and known reset, and no quota or provider text appears above the first result group.

---

### User Story 4 - Viewer-submitted batch download and activation (Priority: P1)

The viewer ticks rows, sees the count and metered spend, submits, and gets a serial batch with per-row states, one track refresh, activation of the first successful row in display order, an all-success close, and retention on failure.

**Why this priority**: Batch behaviour, single refresh and display-order activation are ticket Acceptance items and DEV-501 behaviour extended to batches (`recon-DEV-593:77–89`, Acceptance `:133–135`).

**Independent Test**: Web tests assert one-row and n-row button labels, count and spend text, serial processing, per-row waiting / done / failure and expiry, failure isolation, batch progress, a single refresh, first-success activation, all-success close, partial-failure retention with "On this movie" on successes, reopen during a batch without duplicate submission, and no cross-movie mutation.

**Acceptance Scenarios**:

1. **Given** exactly one ticked row, **When** the download bar renders, **Then** it shows "1 selected", the metered spend when the selection spends metered quota, and a button reading **Download and play**; with more rows ticked the button reads **Download n**.
2. **Given** ticked rows in display order, **When** the viewer submits, **Then** the rows are snapshotted in display order, downloaded one after another through the existing route, each showing waiting, done, or failed with its reason, and the bar says how far the batch has got.
3. **Given** one row fails or its candidate expires during the batch, **When** the batch continues, **Then** the remaining rows still download and the failed or expired row says so on its row.
4. **Given** a finished batch, **When** the track list reloads, **Then** it reloads once, the first successful row in popup display order becomes the active track, and its captions show.
5. **Given** every row succeeded, **When** the batch finishes, **Then** the popup closes and the side panel shows the new tracks with the active one checked.
6. **Given** any row failed or expired, **When** the batch finishes, **Then** the popup stays open on those rows and the successful rows now show "On this movie".
7. **Given** a submitted batch for the current movie, **When** the viewer dismisses and reopens the popup, **Then** the batch keeps running for the same movie, the reopened popup shows its progress, and no duplicate submission is possible.
8. **Given** a submitted batch for a previous movie, **When** the viewer navigates to another movie, **Then** that batch cannot update the newly shown movie.

---

### User Story 5 - Keyboard-only and screen-reader operation (Priority: P2)

The whole flow works from the keyboard and is announced correctly: open CC, choose a track, open the popup, tick rows, download, and close with Escape; every tick has a label, the button announces the count, and the popup is announced as a dialog.

**Why this priority**: Ticket "Must keep working" names the keyboard-only flow and the screen-reader announcements as required behaviour (`recon-DEV-593:102`), and the brief requires the Chromium keyboard-only flow and dialog, checkbox and count announcements as evidence (`brief.md` Chromium receipts and gates).

**Independent Test**: Web tests drive the flow with keyboard events only and assert accessible names for every checkbox, the announced selection count on the button, the dialog role/label on the popup, and that focus stays inside the popup while it is open.

**Acceptance Scenarios**:

1. **Given** the player, **When** the viewer uses only the keyboard to open CC, choose a track, open the popup, tick rows, download, and press Escape, **Then** every step completes and the popup closes with focus back on **Find more subtitles**.
2. **Given** the popup is open, **When** a screen reader reads it, **Then** it is announced as a dialog, every tick has a label, and the download button announces the selected count.

---

### Edge Cases

- **Movie with no installed tracks**: the Subtitles tab says the movie has no subtitles yet and still offers **Find more subtitles**.
- **Dismiss during an in-flight search**: explicit dismiss always closes the popup, restores focus to Find more, and detaches or cancels dialog-only search work.
- **Dismiss during a submitted batch**: the batch runs to completion for the same movie; reopening shows its progress and prevents duplicate submission.
- **Navigation during a batch**: a batch from a previous movie cannot update the newly shown movie.
- **Provider out of quota**: rows stay visible and untickable with the reset time where known; the message does not stop the video.
- **Provider timeout / failed search**: the named provider appears in the provider line and Details, the affected language group offers Retry, and the video keeps playing.
- **Read-only library**: results still show, one reason line sits above the table, and every tick is disabled.
- **Expired candidate**: the row says so, as today, and does not stop the rest of the batch.
- **Partial failure**: the popup stays open on the failed or expired rows; successful rows show "On this movie".
- **Controls auto-hide**: captions stay visible (DEV-507).
- **Track switching during playback**: unchanged and still works.
- **Very long release names**: Release wraps and is never cut short; no ellipsis in any Release cell.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: The CC side panel MUST be docked on the right of the player, from the top of the player to just above the control bar, about 22rem wide, and MUST take the full player width when the player is narrower than about 36rem.
- **FR-002**: The CC side panel MUST keep the Subtitles and Options tabs and the close button; the Options tab (delay and caption style) MUST be unchanged apart from the taller panel.
- **FR-003**: The CC side panel MUST stay inside the player at every tested size and MUST work in fullscreen.
- **FR-004**: The Subtitles tab MUST show Off, then the installed tracks grouped by language exactly as DEV-553 built them — same order, `release name · provider` labels, and the selection kept on reload. Each language heading MUST use the full language name, the same name the popup's groups use.
- **FR-005**: Track labels MUST wrap and MUST NOT be cut short.
- **FR-006**: Below the track list the Subtitles tab MUST show a **Find more subtitles** button; with no tracks the tab MUST say the movie has no subtitles yet and MUST show the same button.
- **FR-007**: The Subtitles tab MUST NOT show the language select, Add language, the provider list, quota lines, Download selected, spend lines or search results. Acquisition controls, provider summaries and quota MUST NOT appear in the side panel.
- **FR-008**: Opening the CC panel MUST NOT start a search.
- **FR-009**: **Find more subtitles** MUST open a modal popup rendered inside the player so it shows in fullscreen. The popup MUST be about 90% of the player width up to about 64rem and up to 85% of the player height, and MUST fill a narrow player.
- **FR-010**: The popup title MUST be `Find subtitles · <title> (<year>)`.
- **FR-011**: The popup MUST close with its close button, with Escape, or with a click outside it, and focus MUST return to the **Find more subtitles** button. All three dismissal controls MUST leave playback state and position unchanged, and the dismissing outside click MUST NOT reach the player's pause or seek handling. A page-delivered Escape MUST close only the open dialog and MUST NOT request a fullscreen exit. If the player leaves native fullscreen while the popup is open, the popup MUST close once through the same dismiss path, the CC panel MUST stay open, focus MUST return to **Find more subtitles** after the exit, dialog-only search MUST detach once, and playback MUST continue uninterrupted.
- **FR-012**: The popup MUST NOT pause the video; the video MUST keep playing behind it.
- **FR-013**: While the popup is open, player hotkeys MUST be off — Space MUST tick a checkbox instead of pausing and the arrow keys MUST NOT seek — and focus MUST stay inside the popup.
- **FR-014**: Opening the popup MUST start one search session scoped to the movie and the dialog, covering every preferred language across every enabled provider, with results filling in as each provider answers. Added languages and per-language Retry MUST be explicit actions. An explicit dismiss MUST close the popup, restore focus, and detach or cancel dialog-only search work. Each opening MUST carry its own identity, and every provider result, error and settle MUST be ignored unless it belongs to the opening and the movie currently shown, so a late answer can populate neither a reopened popup for the same movie nor a newly shown movie.
- **FR-015**: The popup header MUST offer **+ Add language**; picking a language MUST add its group.
- **FR-016**: Results MUST be a table grouped by language with one heading per group carrying its count. Groups MUST follow the preferred languages in their configured order, then any added languages. Inside a group the order MUST be match percent, then download count, as today.
- **FR-017**: The columns MUST be tick, Release, Match, Downloads, Provider. Release MUST be the full release name and MUST wrap and never be cut short, including an arbitrary unbroken token. Match MUST be the percent with an "Exact file" mark for a hash match. Downloads MUST be the count in compact form. Provider MUST be the provider's name. Provider- and release-supplied text, row reasons and reset text MUST be shown as plain text exactly as supplied and MUST NOT be treated as markup.
- **FR-018**: A click anywhere on a row MUST toggle its tick, and each checkbox MUST keep its label. Each user action — clicking the row, clicking the checkbox, clicking the checkbox label, or pressing Space on the focused checkbox — MUST toggle that row's tick exactly once. There MUST NOT be a per-row Get button. Below about 36rem rows MUST stack and MUST keep their table and header associations and their accessible checkbox names.
- **FR-019**: Rows that cannot be ticked MUST stay visible and MUST say why on the row: "On this movie" when the result's provider, release name and language match a track on this movie; the provider's download reset where known when the provider has no downloads left. That in-row reset reason is required row content and is not a quota total. For a read-only library no row may be ticked, one reason line above the table MUST give today's reason, and the search MUST still show the results; that reason line is a reason, not a quota or provider summary. Every reason text MUST be shown as plain text exactly as supplied. The installed track labels in the side panel (`release name · provider`) and the per-result Provider cell are required content and are not provider summaries.
- **FR-020**: While providers are still answering, the group heading MUST say how many have answered. A language with no results MUST say so. A language whose search failed MUST offer a Retry in its heading.
- **FR-021**: The popup footer left MUST show one provider line (for example `4 providers answered · BSPlayer not answering · Details`). **Details** MUST open the per-provider list with name, state (answered, failed with its reason, off, or out of quota), and downloads left with the reset time where known. Quota **totals** MUST show only in the footer provider line, **Details** and the spend line; the required in-row quota reset reason (FR-019), the per-result Provider cell and the read-only reason line above the table are not quota totals or provider summaries. No quota or provider summary text MUST appear in the side panel or above the first result group (SC-004).
- **FR-022**: The popup footer right MUST show the download bar only when at least one row is ticked: "n selected", the metered spend when the selection spends metered quota, and a button reading **Download and play** for one row and **Download n** for more.
- **FR-023**: On submission the ticked rows MUST be snapshotted in popup display order and processed serially through the existing download route. Each ticked row MUST show waiting, done, or failed with its reason, an expired candidate MUST say so on its row, one failure MUST NOT stop the rest, and the bar MUST say how far the batch has got. Only one batch for a movie MAY run at a time, and that claim MUST be taken before any download work starts, so a rapid second submit cannot start a second batch.
- **FR-024**: After the whole batch has settled the track list MUST reload once. The first successful row in the order the popup shows them MUST become the active track and its captions MUST show.
- **FR-025**: When every row succeeded the popup MUST close and the side panel MUST show the new tracks with the active one checked. When any row failed or expired the popup MUST stay open on those rows and the successful rows MUST show "On this movie".
- **FR-026**: A submitted batch MUST run to completion for the same movie even if the popup is dismissed. Reopening during the same batch MUST show its progress, MUST keep submission disabled while it runs, and MUST prevent duplicate submission, so a dismiss and reopen produces no second batch. A batch from a previous movie MUST NOT update the newly shown movie.
- **FR-027**: Downloads MUST stay viewer-selected and MUST NEVER be automatic.
- **FR-028**: Quota exhausted, provider timeout and a read-only library MUST each show a message without stopping the video.
- **FR-029**: Captions MUST stay visible when the controls auto-hide, and switching tracks while watching MUST keep working.
- **FR-030**: The keyboard-only flow MUST work end to end — open CC, choose a track, open the popup, tick rows, download, close with Escape. Every tick MUST have a label, the download button MUST announce the count, and the popup MUST be announced as a dialog.
- **FR-031**: Web code MUST consume the existing generated TypeScript contracts and the existing acquisition endpoints and domain behaviour. API shape, generated artifacts, databases, dependencies, configuration, `Features:LocalPlay` and backend tests MUST NOT change.
- **FR-032**: Delivery MUST stay inside the Q3 web file envelope: targeted tracked edits only in `BrowserPlayer.tsx`, `SubtitlePanel.tsx`, `SubtitlesTab.tsx`, `SubtitlesTab.css`, `useSubtitleAcquisition.ts` and `subtitleAcquisition.ts` under `web/src/features/playback/`, a new `FindSubtitlesDialog.tsx` in the same folder styled from `SubtitlesTab.css` and the existing theme tokens, updates to `subtitlesTab.test.tsx` and `BrowserPlayer.test.tsx`, and the ticket-required e2e in the existing web test conventions. Under the supplemental Q3 ruling, targeted selector and navigation rebinding is also authorized in exactly `web/e2e/dev525-subtitle-search.e2e.ts`, `web/e2e/dev552-subtitle-batch.e2e.ts` and `web/e2e/dev567-api-failure-toast.e2e.ts`, each opening CC and then **Find more subtitles** instead of the removed in-tab search region while preserving every existing behavioural assertion, and the separate `web/e2e/dev593-find-subtitles-dialog.e2e.ts` is added for the ticket-required two-provider case. The web e2e runner configuration is outside this envelope. Any other tracked edit, deletion or rewrite MUST return to Patron for a fresh ruling.
- **FR-033**: Production work MUST NOT begin before Gate 1.

### Key Entities *(include if feature involves data)*

- **Movie**: The player subject; supplies the title and year used in the popup title and scopes every search session and batch.
- **Installed subtitle track**: A track this movie already has, listed in the Subtitles tab with its language, `release name · provider` label and persisted selection state.
- **Search session**: The dialog-scoped, movie-scoped search started on open; holds the set of languages searched (preferred plus added), per-language state (answering, no results, failed with Retry), and per-provider progress.
- **Result row**: One candidate with release name, match percent and hash-match evidence, download count, provider, language group, tick state, and any ineligibility reason.
- **Provider summary**: Name, state (answered, failed with reason, off, out of quota), downloads left and known reset, surfaced only in the footer provider line and **Details**.
- **Download batch**: The display-order snapshot of ticked rows at submission, its serial progress, per-row state (waiting, done, failed with reason, expired), the single refresh, and the first successful row in the snapshot.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: At 1366×768 the side panel's first screen shows Off and the first track without scrolling.
- **SC-002**: At 1366×768 the popup's first screen shows at least six result rows.
- **SC-003**: Every Release cell in the popup satisfies `scrollWidth <= clientWidth` with no ellipsis, at all five receipt sizes.
- **SC-004**: No quota or provider text appears in the side panel, or above the first result group in the popup.
- **SC-005**: The side panel and the popup stay inside the player at 1920×1080, 1366×768, 1024×768, 480×800 and 1920×1080 fullscreen.
- **SC-006**: The complete keyboard-only flow — open CC, choose a track, open the popup, tick rows, download, close with Escape — completes without a pointer.
- **SC-007**: Fifteen Chromium receipts exist for a real library movie with at least two enabled providers: three screenshots (side panel with tracks and Find more; popup with two or more languages and two or more providers, two rows ticked and the bar showing quota spend; side panel after download with the new active track and captions on screen) at each of the four sizes plus fullscreen. One further real-browser interaction receipt shows native fullscreen exit with the popup open: the popup closed, the CC panel still open, **Find more subtitles** focused, and playback uninterrupted.
- **SC-008**: The automated two-provider e2e opens CC and Find more, ticks two rows from two providers, presses **Download 2**, and observes the closed popup, two new tracks in the side panel, and the first one active with captions showing.
- **SC-009**: Every web test named in ticket Acceptance passes, and every DEV-552 / DEV-553 / DEV-501 / DEV-507 behaviour named in "Must keep working" still passes.
- **SC-010**: Web gates — lint, typecheck, tests and `check:vocabulary` — pass on the implementation head.

## Assumptions

- None. `brief.md` records zero assumptions and zero open decisions, and Q6 confirms the grill closed with no assumed decisions. Patron taste rulings, had any been made, would be tagged `[assumed]` in `specs/DEV-593/ASSUMPTIONS.md`; that file is not created because no such ruling exists.
- Baseline facts carried as given, not assumed: intake HEAD `187f0beadd129bd1a326795272eebfa099495a9c`; 195 of 195 targeted Vitest tests passing; clean direct typecheck and lint; intake wrapper result `SKIPPED (scope-empty)`; no C# feature scope (`DEV-593` note lines 16–19; `brief.md` Chromium receipts and gates).
- Standing gate semantics are preserved: `SKIPPED (scope-empty)` is non-blocking wherever the gate actually has no applicable diff, `Could not run` is blocking, and a scope-empty result does not prove the web changes were checked (`brief.md` Chromium receipts and gates).
