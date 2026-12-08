# Research: Subtitle side panel and Find subtitles popup (DEV-593)

**Date**: 2026-12-08 | **Branch**: `feature/593-spec` | **Sources**: `brief.md` (Q1–Q6), `CONCLUSIONS.md`, `recon-DEV-593`, `DEV-593` note, `specs/PRODUCT.md`, `.specify/memory/constitution.md` (cite only)

`recon-DEV-593` anchors below are **current note lines**: playback evidence `:18–23` (callers and symbols `:19–21`, envelope `:22`, §2.3 ruling `:23`), verbatim ticket Scope `:28–104` (Must keep working `:91–104`), verbatim ticket Acceptance `:109–140` (Chromium receipts `:110–124`, web tests `:125–135`, e2e `:136–139`, Web gates `:140`). The ticket-internal numbers printed in the note headings are historical and are not anchors.

Every entry below records a decision that is already made. Nothing here reopens a ruling or introduces a new one.

## Decision: DEV-593 is UI-design work with a Palette design artifact

- **Decision**: Enter Phase 2 as UI-design work; Rigger records and verifies the `ui:` tag on DEV-593; Palette writes `specs/DEV-593/design.md` before plan challenge, covering the in-player modal, responsive and fullscreen layout, states, data needs and accessibility.
- **Rationale**: Ticket Scope requires a fullscreen-safe in-player modal, responsive panel/popup sizing and keyboard/focus/hotkey states (`recon-DEV-593:29`, `:32–35`, `:46–52`, `:102`); Acceptance requires four sizes plus fullscreen Chromium receipts (`:110–119`). Task-pipeline assigns Palette `design.md` on `ui:` size-L tickets before plan challenge.
- **Alternatives considered**: Treat the ticket as a plain web refactor with no design artifact — rejected by Patron at Q1.
- **Source**: `CONCLUSIONS.md` Q1.

## Decision: a narrow numbered ADR is required

- **Decision**: Keel drafts a narrow numbered ADR in `docs/adr/` at Phase 2 step 5, after the Conductor assigns the number. It records why fullscreen requires rendering under the player boundary and how that boundary owns focus and hotkey arbitration; a document-root overlay would not satisfy the fullscreen requirement.
- **Rationale**: Size L assigns Keel an ADR on the L tier; the ticket itself fixes the decision the ADR records (`recon-DEV-593:46–52`, `:102`).
- **Alternatives considered**: No ADR — rejected at Q2. A broader architectural ADR — rejected; the ADR stays narrow and changes no architecture, scope, dependency, schema or API.
- **Source**: `CONCLUSIONS.md` Q2. Quill does not write ADRs.

## Decision: web file boundary and the deliberate §2.3 item 6 ruling

- **Decision**: CC and player integration stay in `BrowserPlayer.tsx` and `SubtitlePanel.tsx`; installed tracks stay in `SubtitlesTab.tsx` (with `SubtitlesTab.css`); acquisition controls and results move to a new `FindSubtitlesDialog.tsx` in `web/src/features/playback/`; the existing acquisition hook and helpers are reused; styling stays local to the feature. Tracked edits are bounded to `BrowserPlayer.tsx`, `SubtitlePanel.tsx`, `SubtitlesTab.tsx`, `SubtitlesTab.css`, `useSubtitleAcquisition.ts`, `subtitleAcquisition.ts`, only where ticket behaviour requires them. Tests are bounded to `subtitlesTab.test.tsx`, `BrowserPlayer.test.tsx` and the ticket-required e2e in the existing web conventions. Any tracked edit, deletion or rewrite outside that envelope returns to Patron for a fresh ruling.
- **Rationale**: The ticket moves search, language, provider, quota and download controls from the Subtitles tab to an in-player popup while the tab keeps only installed tracks (`recon-DEV-593:41–53`). The new dialog file in the existing folder is not a new project, folder or layer (`specs/PRODUCT.md` §5 item 2).
- **Alternatives considered**: A new feature folder or a separate acquisition module — rejected; outside the envelope and would need a fresh ruling.
- **Source**: `CONCLUSIONS.md` Q3; `brief.md` File envelope; `recon-DEV-593:21–23`.

## Decision: search session and batch lifecycle

- **Decision**: Opening the dialog starts one search session scoped to the movie and the dialog, with explicit added-language and retry actions. Every explicit dismiss closes the popup, restores focus, and detaches or cancels dialog-only search work. An already submitted batch runs to completion for the same movie. Selected rows are snapshotted in display order at submission, processed serially, the track list refreshes once, and the first success in that snapshot is activated. Reopening during the batch shows progress and prevents duplicate submission. A batch from a previous movie cannot update the newly shown movie.
- **Rationale**: Ticket fixes open, close and focus behaviour (`recon-DEV-593:46–53`; Acceptance `:128–129`) and batch semantics — per-row states without one failure stopping the rest, one reload, and activation of the first successful row in popup display order (`:77–89`). Snapshot-in-display-order plus serial processing preserves that order without changing the existing sequential download route (Must keep working `:91–104`).
- **Alternatives considered**: Cancel a submitted batch on dismiss — rejected at Q4. Parallel downloads — rejected; the ticket keeps sequential downloads.
- **Source**: `CONCLUSIONS.md` Q4.

## Decision: build and evidence order

- **Decision**: Targeted React/Vitest regressions first; then installed tracks and the modal shell; then search and provider controls; then the batch path; then the deterministic two-provider e2e after integration; then fifteen distinct real-movie Chromium receipts through the connected Test URLs portal. Web gates apply to the implementation head; production work starts after Gate 1.
- **Rationale**: Acceptance fixes the evidence set (`recon-DEV-593:109–140`); must-keep behaviour from DEV-552 / DEV-553 / DEV-501 / DEV-507 is regression-first work (`:91–104`); the recorded baseline is 195 of 195 Vitest passing with clean direct typecheck and lint (`DEV-593` note lines 16–19).
- **Alternatives considered**: Evidence first, tests later — rejected at Q5.
- **Source**: `CONCLUSIONS.md` Q5; `brief.md` Test and task order.

## Decision: closing contract

- **Decision**: Block actionable Critical, High and Medium findings with a concrete in-scope user-facing failure or a ticket acceptance breach; block any explicit acceptance, required gate or evidence miss regardless of severity; record explicit dispositions for other Medium and Low findings. Two review rounds, up to two fix commits per round, re-review of the fix diff only. Unresolved above-bar items at the cap go to the owner through the PR without declaring closure. All three L-tier axes are required. A follow-up ticket requires Critical or High severity, broken behaviour, or an owner request; otherwise it is recorded as `noted, no ticket` in `specs/DEV-593/CONCLUSIONS.md`. Patron decides and Rigger alone files.
- **Rationale**: Task-pipeline review bar and caps; frozen scope is the ticket Scope and Acceptance within the Q3 web file boundary.
- **Alternatives considered**: Out-of-round items as findings — rejected at Q6; they are follow-up issues, not findings in this round.
- **Source**: `CONCLUSIONS.md` Q6.

## Baseline facts (not decisions)

- Intake HEAD `187f0beadd129bd1a326795272eebfa099495a9c` on `feature/593-spec` (`DEV-593` note lines 6–8).
- Web baseline: `npm ci` exit 0; `run-web-gates.ps1` exit 2 `SKIPPED (scope-empty)`; `tsc --noEmit` exit 0; eslint on 7 TS/TSX files with `--max-warnings 0` exit 0; vitest `subtitlesTab` + `BrowserPlayer` exit 0 with 195 of 195 passing; `prettier --check` on 8 files exit 0 (`DEV-593` note line 19).
- What the restored `recon-DEV-593` establishes, at `:19–23`, and nothing finer:
  - `:19` — the existing CC/panel caller chain: `BrowserPlayer.tsx` imports and renders `SubtitlePanel`; `SubtitlePanel.tsx` imports and renders `SubtitlesTab`; existing CC panel coverage begins in `BrowserPlayer.test.tsx`.
  - `:20` — `SubtitlesTab` still owns acquisition today and calls `useSubtitleAcquisition(movieId)`, renders search states, quota text and action controls; the ticket's `FindSubtitlesDialog.tsx` does not exist in the worktree and is a planned new component, not an existing caller.
  - `:21` — the existing focused web tests, including the existing batch e2e under `web/e2e/`.
  - `:22` — the approved in-scope production envelope: `BrowserPlayer.tsx`, `SubtitlePanel.tsx`, `SubtitlesTab.tsx`, `SubtitlesTab.css`, `useSubtitleAcquisition.ts`, `subtitleAcquisition.ts`, plus the new `FindSubtitlesDialog.tsx` in the same playback folder; the two web test suites are updated and the ticket-required e2e is added under the existing `web/e2e/` conventions.
  - `:23` — the §2.3 ruling: Patron approved that bounded tracked-file envelope, and any tracked edit, deletion or rewrite outside it returns to Patron; no new project/folder/layer, dependency, generated API or endpoint, database, `Features:LocalPlay`, configuration or backend test is in scope.
- The restored note carries no fine-grained symbol, route or generated-shape inventory. The exact existing route set and the generated contract shapes are **not** asserted here: they are checked at pickup **T001** against the existing code and the generated `web/src/api/types.ts`. This analysis requires no added API facts.
- No §2.3 touch identified: no new dependency, project/layer, schema, public API shape, `Features:LocalPlay`, secret or `Process.Start` change (`recon-DEV-593:23`).

## Open questions

- None. `brief.md` records zero open decisions, zero assumptions and zero owner checkboxes.
