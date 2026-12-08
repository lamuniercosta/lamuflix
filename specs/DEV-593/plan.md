# Implementation Plan: Subtitle side panel and Find subtitles popup

**Branch**: `feature/593-spec` (worktree `F:/Dev/LamuFlix.worktrees/feature-593-spec`) | **Date**: 2026-12-08 | **Spec**: `specs/DEV-593/spec.md`

**Input**: Grill-closed `brief.md` (Q1–Q6); `CONCLUSIONS.md`; Maestri notes `DEV-593`, `recon-DEV-593`; `specs/PRODUCT.md`; `.specify/memory/constitution.md` (cite only).

**Recon citation convention**: `recon-DEV-593` citations below use **current note line anchors**: playback evidence `:18–23` (callers and symbols `:19–21`, in-scope envelope `:22`, §2.3 ruling `:23`); verbatim ticket Scope `:28–104` (side panel `:31–43`, popup `:45–52`, results table and group states `:53–71`, footer provider line and download bar `:73–89`, Must keep working `:91–104`); verbatim ticket Acceptance `:109–140` (Chromium receipts `:110–124`, web tests `:125–135`, e2e `:136–139`, Web gates `:140`). The ticket-internal line numbers printed inside the note headings (`ticket lines 32-111`, `ticket lines 113-147`) are **historical** and are not used as anchors.

**Status**: Draft — Gate 1 pending. Palette `specs/DEV-593/design.md` (Phase 2 step 4) and Keel's `docs/adr/0058-in-player-find-subtitles-dialog.md` (Phase 2 step 5) are complete and are cited below. Plan challenge at Phase 2 step 6 has been run on all three size-L axes; its accepted fixes are applied in this plan, `spec.md`, `tasks.md` and `checklists/subtitle-ui.md`. No structural owner checkbox. Implementation starts only after Gate 1 (`brief.md` Q5). The Spec Kit PR boundary is unchanged: `specs/**` only.

**Artifacts**: `spec.md`, `plan.md`, `tasks.md`, `research.md`, `data-model.md`, `quickstart.md`, `design.md` (Palette, step 4), `checklists/requirements.md`, `checklists/subtitle-ui.md`, `DRAFTING_RECEIPT.md`, plus the Keel ADR `docs/adr/0058-in-player-find-subtitles-dialog.md` (step 5). Private Spec Kit mirrors: `plan.md` / `tasks.md` under `C:\Users\lamun\AppData\Local\LamuFlix\artifacts\LamuFlix\DEV-593\`. No `contracts/` directory: the feature exposes no new or changed interface (FR-031).

## Summary

Move subtitle acquisition out of the CC side panel and into a new in-player **Find subtitles** popup. The side panel becomes a right-docked list of the tracks this movie already has, with Off, DEV-553 grouping, wrapping `release name · provider` labels, the persisted selection and a **Find more subtitles** button, and starts no search. The popup is rendered inside the player so it shows in fullscreen, owns focus and hotkey arbitration while open, streams a grouped results table across preferred languages and every enabled provider, and drives a viewer-submitted serial batch with a single track refresh and display-order activation. All data comes from the existing subtitle routes and generated TypeScript contracts; nothing outside the Q3 web file envelope changes.

## Technical Context

**Language/Version**: React 19 / TypeScript (strict) / Vite web app per `specs/PRODUCT.md` §1 and the constitution Technology Stack Constraints. No C# feature scope (`brief.md` Chromium receipts and gates; `recon-DEV-593:18–23`).

**Primary Dependencies**: Existing playback feature modules only — `BrowserPlayer.tsx`, `SubtitlePanel.tsx`, `SubtitlesTab.tsx`, `SubtitlesTab.css`, `useSubtitleAcquisition.ts`, `subtitleAcquisition.ts` — plus the existing generated contract at `web/src/api/types.ts`. No new npm or NuGet dependency (`brief.md` File envelope; `specs/PRODUCT.md` §5 item 1; `recon-DEV-593:22`).

**Storage**: N/A — no database, schema or file-system change. Existing subtitle routes and generated types supply the data (FR-031).

**Testing**: React Testing Library + Vitest in the existing `web/src/features/playback/subtitlesTab.test.tsx` and `web/src/features/playback/BrowserPlayer.test.tsx` suites; one deterministic two-provider e2e added in the existing web e2e conventions under `web/e2e/`; Chromium receipts through the connected Test URLs portal, kept separate from the automated e2e (`brief.md` Test and task order; Q5). No new test framework.

**Target Platform**: Browser player in the Compose stack, including fullscreen.

**Project Type**: Existing web feature (`web/src/features/playback/`). No new project, top-level folder or architectural layer (`specs/PRODUCT.md` §5 item 2; `recon-DEV-593:22`).

**Performance Goals**: No new performance target in the ticket. Results stream in as each provider answers, so the popup renders partial groups rather than waiting for all providers; the batch refreshes the track list exactly once (FR-014, FR-024).

**Constraints**: Q3 web file envelope plus the supplemental Q3 e2e rebinding ruling (FR-032); no API shape, generated artifact, database, dependency, configuration, `Features:LocalPlay`, secret or `Process.Start` change (FR-031); downloads stay viewer-selected and never automatic (FR-027); video never pauses while the popup is open (FR-012); a page-delivered Escape dismisses only the dialog and never requests a fullscreen exit, and native Chromium fullscreen exit with the dialog open is handled through `fullscreenchange` on the same common dismiss path (FR-011, ADR 0058); a submitted batch is claimed synchronously as a movie-scoped single flight before any async work (FR-023–FR-026); standing gate result semantics preserved, with `SKIPPED (scope-empty)` non-blocking only where the gate truly has no applicable diff and `Could not run` blocking (`brief.md` Chromium receipts and gates).

**Scale/Scope**: Size L; five user stories; six production files inside the envelope plus one new `FindSubtitlesDialog.tsx`, two updated web test suites, three rebound e2e specs plus one new e2e file, and fifteen Chromium layout receipts plus one real Chromium native-fullscreen-exit interaction receipt.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

Checked against `.specify/memory/constitution.md` (worktree current). No structural owner checkbox (`specs/PRODUCT.md` §5; `brief.md` Q6).

| Principle | Gate | Plan response |
|---|---|---|
| I (Ports and Adapters) | Named ports; Core isolation; ArchitectureTests | **N/A** — no C# production change, no new port, no adapter. The one architectural decision the ticket forces (fullscreen requires rendering under the player boundary, which owns focus and hotkey arbitration; a document-root overlay is rejected) is recorded in the accepted `docs/adr/0058-in-player-find-subtitles-dialog.md` (`brief.md` Q2). |
| II (Explicit Handlers) | Handlers + `AddHandler` | **N/A** — no C# handler change. |
| III (Typed query model) | `MovieQuery` | **N/A** — no browse/filter change. |
| IV (Domain transitions) | `Movie` mutators | **N/A** — no `Movie` lifecycle mutation. |
| V (Validated inputs / errors) | ProblemDetails | **N/A** — no endpoint, no error contract change. Existing routes and status codes are consumed unchanged (FR-031). |
| VI (Observability) | Safe diagnostics | **N/A** — no new logging, metric or telemetry surface. |
| VII (Configuration / LocalPlay / Process.Start) | Options; LocalPlay gated | **PASS** — no configuration, no `Features:LocalPlay`, no secrets, no `Process.Start`. Subtitle acquisition is not local playback execution and its execution semantics are unchanged (`recon-DEV-593:23`). |
| VIII (Ubiquitous Language) | `CONTEXT.md` | **PASS** — no new domain term is introduced; `spec.md` carries a spec-local vocabulary section that restates ticket and brief meanings only, and no `CONTEXT.md` edit is planned (outside the Q3 envelope). |
| IX (Test Pyramid) | Meaningful layers | **PASS** — regression-first React/Vitest coverage in the existing suites, one deterministic two-provider e2e in the existing web conventions, and separate Chromium receipts (`brief.md` Q5). |

### Stack / workflow checks

| Check | Plan response |
|---|---|
| Tech stack | **PASS** — React 19 / TypeScript strict / Vite / Vitest / React Testing Library already mandated; nothing added. |
| API docs / contract chain | **N/A** — no DTO, endpoint, OpenAPI or generated TypeScript change; web consumes the existing `web/src/api/types.ts` only (FR-031). No `contracts/` artifact is produced. |
| Static-analysis gates (C#) | **N/A** — no `.cs` in scope. Scope-empty results are reported as the gate reports them and never as PASS; `Could not run` blocks. |
| Web gates | **Required** — diff-scoped `scripts/run-web-gates.ps1` on the implementation head, plus lint, typecheck, tests and `check:vocabulary` (`brief.md` Chromium receipts and gates; `recon-DEV-593:140`). |
| Dependency / vulnerability | No new dependency; `scripts/run-vulnerable-packages.ps1` has no new package surface. |
| Mutation | **N/A** — no production C# under `src/` changes. |
| Documentation rules | The numbered ADR is Keel's Phase 2 step 5 artifact and exists as `docs/adr/0058-in-player-find-subtitles-dialog.md`; it is cited, not edited, by this plan. `README.md` is not touched (not named by the ticket). No CHANGELOG exists in this repository. |

### Complexity Tracking

No constitution violations requiring justification.

## Approach

- **Phase A (this ask)**: Quill drafts the Spec Kit artifacts from the closed grill. **Done**: Palette wrote `specs/DEV-593/design.md` at Phase 2 step 4; Keel drafted the narrow numbered ADR `docs/adr/0058-in-player-find-subtitles-dialog.md` at step 5; plan challenge ran at step 6 on all three size-L axes and its accepted fixes are applied here. **Open**: Rigger records the `ui:` tag on DEV-593; Patron gives provisional Gate 1; Bernstein/Rigger open the Spec Kit PR (`specs/**` only); the user merge completes Gate 1.
- **Phase B pickup**: After Gate 1, confirm against the pickup HEAD that the six envelope files, the two web test suites, the e2e conventions under `web/e2e/`, the three e2e specs named in the supplemental Q3 ruling (`web/e2e/dev525-subtitle-search.e2e.ts`, `web/e2e/dev552-subtitle-batch.e2e.ts`, `web/e2e/dev567-api-failure-toast.e2e.ts` — exactly these three paths, reconfirmed at T001) and the acquisition hook and helpers still match `recon-DEV-593:18–23` (caller chain `:19`, current acquisition ownership `:20`, existing tests `:21`, envelope `:22`, §2.3 ruling `:23`). The restored note carries no route or generated-shape inventory, so the existing routes and the generated contract at `web/src/api/types.ts` are checked against the pickup-HEAD code at T001. Any tracked edit outside the envelope returns to Patron for a fresh ruling (Q3).
- **Build order** (`brief.md` Test and task order; Q5):
  1. Regression-first: add failing React Testing Library / Vitest coverage in the existing web suites for the DEV-552 / DEV-553 / DEV-501 / DEV-507 behaviour that must keep working — cross-provider groups, sequential downloads, continuation after failure, expiry, known quota, named provider failures, three downloads publishing three tracks, track switching, quota / timeout / read-only messaging, and visible captions with controls hidden.
  2. Installed-only tab and dialog shell: side-panel geometry and containment, both tabs and close, Off plus DEV-553 grouping and persisted selection, full language names, wrapping labels, **Find more subtitles** including the no-tracks state, removal of the acquisition controls, no search on CC; then the in-player modal with sizing, title, three dismissal methods and restored focus, Space and arrow isolation, focus containment and dialog announcement. Prove no search on CC and search on Find more. The tab content lands first (T005); the panel geometry, containment and player wiring land next (T006), so the US1 test set is fully green only after T006. In the shell slice, Space and arrow isolation is proven against an already-required shell control (the close button or another control the shell must render), because the real search-row checkbox does not exist until the results slice; the real-checkbox Space assertion is rebound there, and no control is added for testing.
  - **Two proof classes, kept distinct in `tasks.md`**: *DOM-level unit witnesses* are the React Testing Library / Vitest assertions in the two existing suites — structure, roles, accessible names, text, absence of removed controls, dismissal, focus return, focus containment, hotkey arbitration, no search on CC. *Browser layout and visibility proofs* are the real-browser facts no jsdom run can establish — docked position and vertical extent, the ~22rem and ~36rem width behaviour, containment inside the player at each receipt size, fullscreen visibility, the popup's ~90% / ~64rem / ~85% sizing and narrow fill, and the per-cell `scrollWidth <= clientWidth` check. Unit tests may assert the structural hooks that carry those rules (container relationship, sizing class or attribute) and nothing more; the layout and visibility facts are proven by the fifteen Chromium receipts and the integrated e2e, which stay in full.
  3. Search, streamed groups, language additions, retry, results and provider controls: group headings with counts and answering progress, preferred-then-added group order, match-then-downloads ranking, the five columns, row-click ticking with labelled checkboxes, "On this movie" and out-of-quota rows untickable, read-only behaviour, no-results and failed-search Retry, the footer provider line and **Details**, and protection against cross-movie results.
  4. Batch path: display-order snapshot at submission, serial processing through the existing route, per-row waiting / done / failure and expiry, batch progress, failure isolation, a single track refresh, first-success activation with captions, all-success close, partial-failure and expiry retention with "On this movie" on successes, and dismiss / reopen without duplicate submission.
- **Q4 lifecycle, clarified** (`brief.md` Q4; `CONCLUSIONS.md` Q4):
  - Dialog-only search closes independently: an explicit dismiss always closes the popup, restores focus to **Find more subtitles**, and detaches or cancels dialog-only search work. Dismissal never cancels a submitted batch.
  - **Dismissal and fullscreen** (plan challenge decision 1; ADR 0058; design §6): a page-delivered Escape dismisses only the open dialog and never requests a fullscreen exit. Chromium may exit native fullscreen without a reliable page keydown, so a `fullscreenchange` exit with the dialog open re-enters the same common dismiss path — popup dismissed once, CC panel retained and still open, **Find more subtitles** focused once after the exit, dialog-only search detached once, playback state and position unchanged. The two event paths are coordinated so dismissal, detachment and focus return each happen once. The backdrop consumes its dismissing pointer interaction so it cannot pause or seek. All three dismissal controls leave playback state and position unchanged.
  - **Search isolation** (plan challenge decision 2): each opening carries a unique generation; every provider result, error and settle write is guarded by the active generation and the movie, and the generation is invalidated on dismissal or navigation, so late results populate neither a reopened dialog for the same movie nor a newly shown movie.
  - **Batch single flight** (plan challenge decision 3): the existing movie-scoped player/hook boundary claims one running batch **synchronously before any async work**; submit is disabled while a batch is running and reopening renders that progress; tracks refresh once after the entire display-order snapshot settles terminally, and the first successful row in that snapshot is activated.
  - **Row behavior and rendering** (plan challenge decision 4): provider- and release-supplied strings, reasons and reset text render as literal text, with a markup-shaped witness proving markup-shaped content never enters the HTML tree; row body, native checkbox, checkbox label and Space each produce exactly one native toggle per action; narrow rows stack below about 36rem keeping table/header associations and accessible checkbox names; the shrinkable Release cell uses `overflow-wrap: anywhere` with `min-width: 0` on the relevant item.
  - A submitted batch is movie-scoped. Its state and progress **outlive dialog dismissal** and are reusable on reopen: reopening during the same batch shows its progress and prevents duplicate submission.
  - The **existing player / acquisition-hook boundary** (`BrowserPlayer.tsx` with `useSubtitleAcquisition.ts` / `subtitleAcquisition.ts`) is the lifetime boundary that owns a submitted batch. `FindSubtitlesDialog.tsx` renders that state and owns none of it. Targeted edits to the hook and helpers are allowed where ticket behaviour requires them.
  - All batch and results UI stays inside the new dialog; no UI moves out of it. A batch from a previous movie must not update the newly shown movie.
  5. Deterministic two-provider e2e after integration: opens CC and Find more, ticks two rows from two providers, presses **Download 2**, then observes the closed popup, both new tracks, and the first active track with captions. Then gather the fifteen real-movie Chromium receipts through the connected Test URLs portal, kept separate from the automated e2e.
- **Do not**: pause the video; request a fullscreen exit from the modal Escape handler; start a search from CC; destroy or cancel submitted batch state on dismissal; move batch or results UI out of the new dialog; leave any acquisition control, provider summary or quota text in the side panel or above the first result group; truncate or ellipsise Release; add a per-row Get button; download automatically; refresh the track list more than once per batch; activate a row outside display order; edit any tracked file outside the Q3 envelope; touch API shape, generated artifacts, databases, dependencies, configuration, `Features:LocalPlay` or backend tests; lower a gate threshold; report `SKIPPED`, `SKIP` or `Could not run` as a pass; claim Gate 1 or merge readiness from drafting.

## Authorized project files

All production paths are relative to `web/src/features/playback/` (`brief.md` File envelope; Q3 §2.3 item 6 ruling).

| Area | Files and scope |
|---|---|
| Player / CC integration | `BrowserPlayer.tsx`, `SubtitlePanel.tsx` — targeted edits only where ticket behaviour requires them |
| Installed tracks | `SubtitlesTab.tsx`, `SubtitlesTab.css` — installed-track list, Find more button, removal of acquisition controls; styling stays local to the feature |
| New dialog | `FindSubtitlesDialog.tsx` — search controls, results, provider line and Details, download bar; styled from the already-authorized `SubtitlesTab.css` and existing theme tokens, with no new token (plan challenge decision 5) |
| Acquisition reuse | `useSubtitleAcquisition.ts`, `subtitleAcquisition.ts` — targeted edits only where ticket behaviour requires them |
| Web tests | `subtitlesTab.test.tsx`, `BrowserPlayer.test.tsx` (updated); new `web/e2e/dev593-find-subtitles-dialog.e2e.ts` for the ticket-required two-provider case |
| Rebound e2e | `web/e2e/dev525-subtitle-search.e2e.ts`, `web/e2e/dev552-subtitle-batch.e2e.ts`, `web/e2e/dev567-api-failure-toast.e2e.ts` — targeted selector and navigation rebinding only, each opening CC then **Find more subtitles** instead of the removed in-tab search region, with every existing behavioural assertion preserved (supplemental Q3 ruling; plan challenge decision 6) |
| Out of envelope | The web e2e **runner configuration** stays outside this envelope and is not edited. Any other tracked edit, deletion or rewrite returns to Patron for a fresh ruling; API shape, generated artifacts, databases, dependencies, configuration, `Features:LocalPlay` and backend tests are out of scope |

## Project Structure

### Documentation (this feature)

```text
specs/DEV-593/
├── brief.md
├── CONCLUSIONS.md
├── spec.md
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── design.md                     # Palette, Phase 2 step 4 (complete)
├── tasks.md
├── checklists/
│   ├── requirements.md
│   └── subtitle-ui.md
└── DRAFTING_RECEIPT.md

docs/adr/0058-in-player-find-subtitles-dialog.md   # Keel, Phase 2 step 5 (complete)
```

`design.md` (Palette) and `docs/adr/0058-in-player-find-subtitles-dialog.md` (Keel) are assigned artifacts owned by those seats; this plan cites them and edits neither. The Spec Kit PR boundary stays `specs/**` only.

### Source Code (repository root)

```text
web/src/features/playback/
├── BrowserPlayer.tsx
├── SubtitlePanel.tsx
├── SubtitlesTab.tsx
├── SubtitlesTab.css
├── FindSubtitlesDialog.tsx        # new
├── useSubtitleAcquisition.ts
├── subtitleAcquisition.ts
├── subtitlesTab.test.tsx
└── BrowserPlayer.test.tsx

web/e2e/
├── dev525-subtitle-search.e2e.ts        # rebound: CC then Find more subtitles
├── dev552-subtitle-batch.e2e.ts         # rebound: CC then Find more subtitles
├── dev567-api-failure-toast.e2e.ts      # rebound: CC then Find more subtitles
└── dev593-find-subtitles-dialog.e2e.ts  # new two-provider e2e, existing conventions

web/src/api/types.ts                # consumed unchanged (generated)
```

**Structure Decision**: Stay inside the existing playback feature folder and the existing web e2e folder. No new project, top-level folder or layer (Q3; `specs/PRODUCT.md` §5 item 2). The popup renders under the player boundary rather than the document root so it stays visible in native fullscreen, and that boundary owns focus and hotkey arbitration (`docs/adr/0058-in-player-find-subtitles-dialog.md`; Q2).

## Verification Approach

1. Regression-first web tests in the existing suites for every "Must keep working" behaviour (ticket `recon-DEV-593:91–104`), green at the pickup baseline before the layout change lands. **Baseline and rebinding rule**: extraction moves the acquisition entry point out of the tab, and the dialog shell ships with no search and no download, so a pinned case whose entry point moves cannot stay green in between. Each such case is mapped to its new entry point (the Find subtitles popup) and rebound in the matching slice — search, groups, provider line, quota and read-only in T010–T013; download, batch, refresh, activation and failure in T014–T016. Interim checkpoints (T006, T009) require only the **applicable** interaction tests to stay green; every restored case must be green by T016 and the full suite at T020. No case is dropped, weakened or rewritten.
2. Web tests for the installed-only tab. DOM-level unit witnesses: both tabs and close retained, Off plus DEV-553 grouping / order / persisted selection, full language names on the headings, wrapping labels, Find more including the no-tracks state, absence of the removed controls, no search on CC. Cross-surface assertions that need the real popup (the tab's language names matching the popup's group names) are rebound in T010–T013, not asserted in this slice. Browser layout and visibility proofs (Chromium receipts, not jsdom): docked position and vertical extent, ~22rem width, full width below ~36rem, containment inside the player at each receipt size and in fullscreen. The tab-content witnesses pass at T005; the geometry, containment and player-wiring witnesses pass at T006.
3. Web tests for the dialog shell. DOM-level unit witnesses: title, dialog role and accessible name, dismissal by close button / Escape / outside click with focus returning to Find more, video not paused, focus containment, and hotkey arbitration proven against an already-required shell control — the shell's close button or another control the shell must render — because the real search-row checkbox does not exist until the results slice; the real-checkbox Space assertion is rebound there, and no control is added for testing. **Dismissal precedence and fullscreen (plan challenge decision 1; ADR 0058)**: a page-delivered Escape closes only the open dialog and never requests a fullscreen exit; a `fullscreenchange` exit with the dialog open runs the same common dismiss path exactly once, leaving the CC panel open, **Find more subtitles** focused after the exit, dialog-only search detached once, and playback state and position unchanged; every dismissal control (close button, Escape, backdrop) returns focus to Find more with playback unchanged; the backdrop consumes its dismissing pointer interaction so the pause and seek handlers underneath never receive it. Browser layout and visibility proofs (Chromium receipts, not jsdom): rendering inside the player boundary, fullscreen visibility, ~90% width up to ~64rem, ~85% height, narrow-player fill.
4. Web tests for search and results: search on open across preferred languages and every enabled provider, streamed headings with counts and answering progress, group order, ranking, the five columns, row-click toggling with labelled checkboxes, "On this movie" and out-of-quota rows untickable, read-only library, no-results and failed-search Retry, Add language, footer provider line and Details, no quota or provider text above the first group, no cross-movie results. **Search isolation (plan challenge decision 2)**: a unique generation per opening guards every provider result, error and settle write by active generation and movie, invalidated on dismissal or navigation, with witnesses that a late result populates neither a reopened dialog for the same movie nor a newly shown movie. **Row behavior (plan challenge decision 4)**: provider- and release-supplied strings, reasons and reset text render as literal text, including a markup-shaped witness; row body, native checkbox, checkbox label and Space each produce exactly one native toggle per action; rows stack below about 36rem keeping table/header associations and accessible checkbox names; the shrinkable Release cell uses `overflow-wrap: anywhere` with `min-width: 0` on the relevant item.
5. Web tests for the batch: one-row and n-row button labels, count and metered spend, display-order snapshot, serial processing, per-row waiting / done / failure and expiry, batch progress, failure isolation, single refresh, first-success activation, all-success close, partial-failure and expiry retention, dismiss / reopen without duplicate submission, no cross-movie mutation. **Single flight (plan challenge decision 3)**: the movie-scoped claim happens synchronously before any async work, submit is disabled while a batch is running, reopening renders that batch's progress, and tracks refresh once after the entire snapshot settles terminally with the first successful displayed row activated; rapid double submit and dismiss/reopen each produce exactly one batch and one refresh. The tests also assert the lifetime boundary: dialog dismissal does not cancel a submitted movie-scoped batch, its state and progress survive and are reused on reopen, and dialog-only search still detaches on dismiss. Only the batch UI is implemented in the dialog; the already-approved lifetime and operation of a submitted batch belong to the existing movie-scoped player / acquisition-hook boundary. Every must-keep case rebound in the search and batch slices is green by T016, and the full suite at T020.
6. Deterministic two-provider e2e after integration, in the existing web e2e conventions, added as `web/e2e/dev593-find-subtitles-dialog.e2e.ts`; the three existing e2e specs named in the supplemental Q3 ruling are rebound in T019 to open CC then **Find more subtitles** while preserving every existing behavioural assertion.
7. Fifteen real-movie Chromium layout receipts through the connected Test URLs portal at 1920×1080, 1366×768, 1024×768, 480×800 and 1920×1080 fullscreen — three screenshots each — plus the 1366×768 first-screen checks, the per-cell `scrollWidth <= clientWidth` and no-ellipsis check, the absence of quota and provider text in the panel and above the first popup group, and the keyboard-only flow with dialog, checkbox and count announcements. The keyboard-only Escape proof is taken in the windowed player against a still-open dialog (a partial-failure batch, which keeps the popup open), and the all-success auto-close is proven separately as its own case. The per-cell Release check includes a long unbroken release token, and the 480×800 receipt keeps the narrow checkbox-name and selected-count screen-reader witnesses. **Plus one real Chromium interaction receipt** for native fullscreen exit with the popup open: open the popup in native Chromium fullscreen, then press the **real Escape key** while the dialog is open (a fullscreen-control click or a synthetic keydown does not exercise the finding); record the browser leaving fullscreen, the popup dismissed through the common dismiss path, the CC panel retained, **Find more subtitles** focused, and playback uninterrupted. The separate page-keydown test still covers modal precedence. All fifteen layout screenshots stay. Kept separate from the automated e2e.
8. Diff-scoped `scripts/run-web-gates.ps1` on the implementation head, plus lint, typecheck, tests and `check:vocabulary`. Standing gate result semantics apply: `SKIPPED (scope-empty)` is non-blocking only where the gate truly has no applicable diff, `Could not run` blocks, and a scope-empty result does not prove the web changes were checked.

## Phase 0 / Phase 1 note

Grill Q1–Q6 froze every inventable unknown. `research.md`, `data-model.md` and `quickstart.md` record those rulings for Build; they do not reopen decisions. No `contracts/` artifact is produced because the feature changes no interface (FR-031).
