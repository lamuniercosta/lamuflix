---
description: "Task list for DEV-593 subtitle side panel and Find subtitles popup"
---

# Tasks: Subtitle side panel and Find subtitles popup

**Input**: Design documents from `specs/DEV-593/` — `spec.md`, `plan.md`, `research.md`, `data-model.md`, `quickstart.md`, `checklists/`; grill-closed `brief.md` (Q1–Q6); `CONCLUSIONS.md`; Maestri notes `DEV-593`, `recon-DEV-593`; `specs/PRODUCT.md`.

**Status**: Draft. Gate 1 (T000) is pending; nothing below T001 may start before it. Palette `design.md` (Phase 2 step 4), Keel's ADR `docs/adr/0058-in-player-find-subtitles-dialog.md` (step 5) and plan challenge (step 6) are complete; their accepted fixes are applied in this list, `spec.md`, `plan.md` and `checklists/subtitle-ui.md`.

**Tests**: Required (`brief.md` Test and task order; ticket Acceptance `recon-DEV-593:125–139`, Web gates at `:140`; FR proofs). Regression-first: pin the must-keep behaviour first, then author the failing tests for each slice before implementing it. Use the existing React Testing Library / Vitest suites and the existing web e2e conventions. No new test framework or dependency.

**Recon citation convention**: `recon-DEV-593` anchors are **current note lines** — playback evidence `:18–23`, verbatim ticket Scope `:28–104` (Must keep working `:91–104`), verbatim ticket Acceptance `:109–140` (web tests `:125–135`, e2e `:136–139`, Web gates `:140`). The ticket-internal numbers printed inside the note headings are historical and are not anchors.

**Two proof classes**: *DOM-level unit witnesses* are React Testing Library / Vitest assertions in `subtitlesTab.test.tsx` and `BrowserPlayer.test.tsx` — structure, roles, accessible names, text, absence of removed controls, dismissal, focus return, focus containment, hotkey arbitration, no search on CC. *Browser layout and visibility proofs* are real-browser facts no jsdom run can establish — docked position and vertical extent, the ~22rem and ~36rem width behaviour, containment inside the player at each receipt size, fullscreen visibility, the popup's ~90% / ~64rem / ~85% sizing and narrow fill, and the per-cell `scrollWidth <= clientWidth` check. A unit test may assert the structural hook that carries a layout rule (container relationship, sizing class or attribute) and nothing more. Layout and visibility are proven by the fifteen Chromium receipts and the integrated e2e, which stay in full.

**Format**: `- [ ] [ID] [P?] [Story?] Description with file path`. `[P]` = parallelisable once its own prerequisites are complete (different files, no incomplete dependencies). Same-file edits are never `[P]`. Shared gate, evidence and review work is never `[P]` and is not Build-dispatched.

**Conventions**: Edit only the authorized envelope in `plan.md` (`web/src/features/playback/` production files, `subtitlesTab.test.tsx`, `BrowserPlayer.test.tsx`, the new `web/e2e/dev593-find-subtitles-dialog.e2e.ts`, and — under the supplemental Q3 ruling — targeted selector/navigation rebinding only in `web/e2e/dev525-subtitle-search.e2e.ts`, `web/e2e/dev552-subtitle-batch.e2e.ts` and `web/e2e/dev567-api-failure-toast.e2e.ts`; the web e2e runner configuration stays outside the envelope); STOP for a cited Patron ruling before any other tracked file or §2.3 protected surface; STOP `needs recon` / `needs decision` if a required fact or decision is missing; no new dependencies; no API shape, generated artifact, database, configuration, `Features:LocalPlay`, secret or `Process.Start` change; no backend tests; never lower a harness threshold; never report `SKIPPED`, `SKIP` or `Could not run` as a pass. Local implementation tasks are owned by the web Build lane (Anvil, `web-implement`). Named seats own the Spec PR, pickup, gates, review and ship per `task-pipeline`.

**Pipeline note**: Numbered `## Phase N:` headings below are **LOCAL `tasks.md` phase IDs** for Build dispatch only. They are **not** canonical `task-pipeline` phases. One local phase per ask, in order.

---

## Local phase dependency / execution order

```text
Phase 0   T000            Spec PR + owner Gate 1 merge record — blocks everything below
Phase 1   T001            Pickup recon (read-only) — blocks production edits
Phase 2   T002 → T003     Must-keep regression coverage pinned green (foundational)
Phase 3   T004 → T006     US1 installed-only side panel
Phase 4   T007 → T009     US2 popup shell, dismissal, focus and hotkeys
Phase 5   T010 → T013     US3 search, grouped results, provider line and Details
Phase 6   T014 → T017     US4 viewer-submitted serial batch and activation
Phase 7   T018 → T020     US5 keyboard-only / screen-reader proof and the two-provider e2e
—— local Build ends ——
Downstream (not Build): gates on the implementation head → 15 Chromium receipts → review → rebase
```

Ordering per `brief.md` Test and task order and Q5. No dependency cycle. No production edit before T000 + T001 pass.

---

## Phase 0: Spec PR and Gate 1 merge record (blocks Phase 1+)

**Purpose**: Open the Spec Kit PR and confirm the ordinary owner Gate 1 merge before pickup and Build.
**Checkpoint**: Spec PR opened; verified user-merge receipt recorded in `specs/DEV-593/CONCLUSIONS.md`, or stop.

- [X] T000 After Keel plan challenge and Patron provisional Gate 1: **Bernstein** coordinates and **Rigger** prepares and opens the DEV-593 Spec Kit PR (`specs/**` only) for ordinary owner Gate 1. There is no structural owner checkbox (`brief.md` Q6; `CONCLUSIONS.md` Q1–Q6). Only the user merges. After merge, **Keel** records the verified Gate 1 merge receipt for DEV-593 in `specs/DEV-593/CONCLUSIONS.md`. Receipt only. T001+ MUST NOT proceed without the verified merge.

---

## Phase 1: Pickup recon (blocks production edits)

**Purpose**: Confirm the envelope, test seams and e2e conventions against the pickup HEAD.
**Checkpoint**: Written pickup receipt cites the six envelope files, the two web test suites, the e2e conventions, the acquisition hook and helpers, and the generated contract paths; Keel read-only reanalysis clear. T001 itself edits no production file.

- [X] T001 After T000: **Wisp** obtains pickup recon in the Build worktree confirming, against `recon-DEV-593:18–23` (caller chain `:19`, current acquisition ownership `:20`, existing tests `:21`, envelope `:22`, §2.3 ruling `:23`): (1) the six envelope files under `web/src/features/playback/` — `BrowserPlayer.tsx`, `SubtitlePanel.tsx`, `SubtitlesTab.tsx`, `SubtitlesTab.css`, `useSubtitleAcquisition.ts`, `subtitleAcquisition.ts` — plus the acquisition hook/helper seams, and, checked against the pickup-HEAD code because the restored note carries no route or generated-shape inventory, the existing subtitle routes and the generated contract at `web/src/api/types.ts`; (2) the two web test suites `subtitlesTab.test.tsx` and `BrowserPlayer.test.tsx`, and the existing web e2e conventions under `web/e2e/` for the ticket-required e2e; (2a) **exactly the three old e2e paths named in the supplemental Q3 ruling** — `web/e2e/dev525-subtitle-search.e2e.ts`, `web/e2e/dev552-subtitle-batch.e2e.ts`, `web/e2e/dev567-api-failure-toast.e2e.ts` — still present at the pickup HEAD with the in-tab subtitle search entry point they drive, and that the e2e runner configuration is outside the approved envelope and is not edited; (3) that no API shape, generated artifact, database, dependency, configuration, `Features:LocalPlay` or backend test change is implied. If any required fact is missing, **STOP** and route `needs recon`. **Keel** reanalyzes brief/spec/plan/tasks against the pickup HEAD **read-only**. Strictly read-only apart from the receipt artifacts the Build lane names.

**Checkpoint**: T002+ unlocks only when the Wisp receipt is recorded and Keel pickup analysis is clear.

---

## Phase 2: Foundational — must-keep regression coverage (blocks all user stories)

**Goal**: Pin every DEV-552 / DEV-553 / DEV-501 / DEV-507 behaviour the ticket says must keep working, green on the pickup head, before any layout change lands (ticket `recon-DEV-593:91–104`; `brief.md` Test and task order item 1).
**Independent Test**: The two existing web suites pass with the new must-keep coverage added and no production change.
**Order**: After Phase 1.
**Baseline and rebinding rule**: T002–T003 pin the pickup baseline green **before** extraction. T005 removes the acquisition UI from the tab and T008 deliberately ships no search and no download, so a pinned case whose entry point moves out of the tab cannot stay green in between. For every pinned case whose user entry point moves, record its new entry point and rebind it in the matching later slice — search, groups, provider line, quota and read-only cases in **T010–T013**; download, batch, refresh, activation and failure cases in **T014–T016**. Between T005 and T009 the affected cases are expected red for that reason alone, and the interim checkpoints require only the **applicable** interaction tests to stay green. No case is dropped, weakened or rewritten: every restored case must be green by **T016**, and the full suite must be green at **T020**.

- [X] T002 **Build lane**. After T001: Extend `web/src/features/playback/subtitlesTab.test.tsx` and `web/src/features/playback/BrowserPlayer.test.tsx` with coverage that pins the must-keep behaviour: groups by language across providers; downloads one after another through the existing route; a failed row does not stop the others; the expired-candidate row; the quota count where known; the failed provider named; three downloads publishing three tracks; switching tracks while watching; quota-exhausted, provider-timeout and read-only messages that do not stop the video; and captions staying visible when the controls auto-hide. No production edit in this task.
- [X] T003 **Build lane**. After T002: Run the two suites and confirm the pinned coverage is green on the pickup head, and record the baseline count alongside the intake figure of 195 of 195 targeted tests (`DEV-593` note line 19). For each pinned case whose user entry point moves out of the Subtitles tab, record the case and its new entry point (the Find subtitles popup) and the slice that rebinds it — T010–T013 for search, groups, provider line, quota and read-only; T014–T016 for download, batch, refresh, activation and failure. If a pinned case cannot be made green without a production change, **STOP** and route `needs recon` rather than weakening the case.

**Checkpoint**: Must-keep behaviour is pinned and green at the pickup baseline, and every case whose entry point moves has a named rebinding slice. Layout work may begin.

**Phase 2 baseline receipt (T003, Build lane)**: `npx vitest run src/features/playback/subtitlesTab.test.tsx src/features/playback/BrowserPlayer.test.tsx` at HEAD `91188c97` before the pin recorded **195 of 195** passing, matching the intake figure (`DEV-593` note line 19). After T002 the same two suites pass **201 of 201**: the 195 pinned baseline tests plus 6 new must-keep cases (5 in `subtitlesTab.test.tsx`, 1 in `BrowserPlayer.test.tsx`). No production file changed.

- Already pinned green by existing cases (kept, not duplicated): groups by language across providers (`subtitlesTab.test.tsx` "fills two preferred language groups from two providers before the slower provider settles"); one download after another through the existing route ("posts three checked ids once in visual order and reloads tracks once"); a failed row not stopping the others ("marks failed and expired rows but still downloads later rows and reloads once"); the expired-candidate row ("recovers an expired row with an explicit re-search and a fresh candidate in a later batch"); the quota count where known ("shows known search quota per provider and keeps unknown explicit"); the failed provider named ("names failed providers with safe reasons beside successful language outcomes").
- Newly pinned cases and their rebinding slice once the entry point moves out of the tab into the **Find subtitles** popup:

| Pinned case (new test)                                                                         | New entry point                                             | Rebinding slice                                  |
| ---------------------------------------------------------------------------------------------- | ----------------------------------------------------------- | ------------------------------------------------ |
| "publishes all three downloaded tracks after one serial batch"                                 | Find subtitles popup, ticked rows + download bar            | T014–T016 (download, batch, refresh, activation) |
| "keeps the video playing when a download hits the quota"                                       | Find subtitles popup, per-row batch failure                 | T014–T016 (failure)                              |
| "keeps the video playing when the provider times out"                                          | Find subtitles popup, failed language search + Retry        | T010–T013 (search failure)                       |
| "keeps the video playing under the read-only library message"                                  | Find subtitles popup, read-only reason line above the table | T010–T013 (read-only)                            |
| "switches between installed tracks while the video keeps playing"                              | stays in the side panel (installed tracks)                  | no rebinding                                     |
| "keeps the live captions on screen when the control bar auto-hides" (`BrowserPlayer.test.tsx`) | stays in the player overlay                                 | no rebinding                                     |

Every pinned case above is green at the pickup baseline without any production change, so no case needed a `needs recon` route.

---

## Phase 3: User Story 1 — installed-only side panel (Priority: P1) 🎯 MVP

**Goal**: The CC panel becomes a right-docked list of this movie's tracks with Off, DEV-553 grouping, order and persisted selection, full language names, wrapping labels, **Find more subtitles** including the no-tracks state, no acquisition controls, and no search on open (FR-001–FR-008).
**Independent Test**: DOM-level unit witnesses assert both tabs and the close button, Off plus grouping / order / persisted selection, full language names, wrapping labels, Find more including the no-tracks state, absence of the removed controls, no search on open, and the structural hooks that carry the docked geometry. Browser layout and visibility proofs (Chromium receipts, not jsdom) establish the docked position and extent, the ~22rem and ~36rem width behaviour, and containment inside the player at each receipt size and in fullscreen.
**Order**: After Phase 2. Q5 order inside this phase: tab content (T005) before panel geometry and player wiring (T006).

### Tests

- [X] T004 [US1] **Build lane**. After T003: Author failing tests in `web/src/features/playback/subtitlesTab.test.tsx` and `web/src/features/playback/BrowserPlayer.test.tsx`, split into two labelled groups.
  - **Group A — DOM-level unit witnesses (installed-tab content and the controls already present, made pass by T005)**: Subtitles and Options tabs plus the close button retained; Options unchanged apart from the taller panel; Subtitles tab showing Off then DEV-553 grouping, order and persisted selection; full language names on the language headings; wrapping `release name · provider` labels that are never cut short; **Find more subtitles** below the list and the no-tracks state; absence of the language select, Add language, provider list, quota lines, Download selected, spend lines and search results; and no search started when CC opens. Cross-surface assertions that need the real popup — that the tab's language names match the popup's group names — are rebound in T010–T013, not asserted here.
  - **Group B — DOM-level unit witnesses (panel structure and player wiring, made pass by T006)**: the panel is rendered inside the player container, is docked right from player top to just above the control bar, and carries the ~22rem width rule and the full-player-width rule below ~36rem as structural hooks (container relationship, sizing class or attribute). No jsdom assertion may claim a measured pixel or rem result.
  - **Browser layout and visibility proofs (not unit tests)**: docked position and vertical extent, the ~22rem and ~36rem behaviour at each receipt size, containment inside the player at 1920×1080, 1366×768, 1024×768, 480×800 and 1920×1080 fullscreen. These are proven by the fifteen Chromium receipts in the downstream checkpoints, which stay in full.

### Implementation

- [X] T005 [US1] **Build lane**. After T004: Update `web/src/features/playback/SubtitlesTab.tsx` and `web/src/features/playback/SubtitlesTab.css` to render only the installed tracks — Off, DEV-553 grouping, order and persisted selection, full language names, wrapping labels, **Find more subtitles** below the list and the no-tracks state — and remove the language select, Add language, provider list, quota lines, Download selected, spend lines and search results from the tab. Keep styling local to the feature. **Make T004 Group A pass.** Group B is T006's delivery and lands in the next task, so T004 is not fully green at the end of T005.
- [X] T006 [US1] **Build lane**. After T005: Update `web/src/features/playback/SubtitlePanel.tsx` and `web/src/features/playback/BrowserPlayer.tsx` for the docked panel geometry, the full-width narrow-player rule, containment inside the player including fullscreen, retention of both tabs and the close button, and no search on open. **Make T004 Group B pass**, so the whole of T004 is green after this task. Keep the **applicable** T002 interaction tests green — the installed-track, track-switching, caption-visibility and panel-interaction cases. The acquisition cases whose entry point moved out of the tab are red by design here and are rebound in T010–T013 and T014–T016 per the Phase 2 baseline and rebinding rule. Consume generated types only.

**Checkpoint**: After T005 the tab content is installed-only and starts no search; after T006 the whole T004 set is green and the side panel is docked and contained, with the applicable T002 cases still green. US1 is independently demonstrable, with the layout and visibility facts proven by the Chromium receipts.

**Phase 3 receipt (Build lane, Anvil)**: `npx vitest run src/features/playback/subtitlesTab.test.tsx -t "DEV-593 US1"` → **9 of 9 Group A witnesses pass**; `npx vitest run src/features/playback/BrowserPlayer.test.tsx -t "DEV-593 US1"` → **4 of 4 Group B witnesses pass**. `npx vitest run src/features/playback/BrowserPlayer.test.tsx` → **141 of 141 pass** (the caption-visibility and panel-interaction must-keep cases included). `npx tsc --noEmit` clean; `npm run lint` (vocabulary, api, eslint `--max-warnings 0`, prettier) clean.

- Applicable T002 cases still green: the pinned **"switches between installed tracks while the video keeps playing"** case and the `BrowserPlayer.test.tsx` **"keeps the live captions on screen when the control bar auto-hides"** case. The track-switch case's settle gate was rebound from the removed acquisition status copy to the installed list (`await screen.findByRole('radio', …)`); every assertion in it is unchanged — it is a gate change, not a rewritten or weakened case.
- Red by design at this checkpoint: the acquisition cases whose entry point moved out of the tab. A full `subtitlesTab.test.tsx` run at this head reports **63 failed / 10 passed of 73**; the one pinned case above was then rebound and passes on its own, leaving **62 acquisition cases red** — search, groups, provider line, quota, read-only, download, batch, refresh, activation and failure. They are rebound in T010–T013 (search, groups, provider line, quota, read-only) and T014–T016 (download, batch, refresh, activation, failure); none is dropped. The delivered code keeps the acceptance order: no case is deleted or weakened.

---

## Phase 4: User Story 2 — popup shell, dismissal, focus and hotkeys (Priority: P1)

**Goal**: **Find more subtitles** opens an in-player modal that shows in fullscreen, sizes as specified, dismisses three ways with focus returned, keeps the video playing, and owns focus and hotkey arbitration while open (FR-009–FR-013).
**Independent Test**: DOM-level unit witnesses assert the title, the dialog role and accessible name, dismissal by close button / Escape / outside click with focus returning to Find more, the video not pausing, focus containment, the structural hooks that carry the sizing and in-player rendering, and hotkey arbitration against an already-required control in the shell. Browser layout and visibility proofs (Chromium receipts, not jsdom) establish in-player rendering visible in fullscreen, the ~90% width up to ~64rem, the ~85% height, and the narrow-player fill.
**Order**: After Phase 3. This slice proves shell structure, dismissal, focus and hotkey behaviour only; the real search-row checkbox does not exist yet.

### Tests

- [X] T007 [US2] **Build lane**. After T006: Author failing tests in `web/src/features/playback/BrowserPlayer.test.tsx` and `web/src/features/playback/subtitlesTab.test.tsx`, split into two labelled groups.
  - **Group A — DOM-level unit witnesses**: the popup rendered inside the player container; title `Find subtitles · <title> (<year>)`; dismissal by close button, Escape and an outside click, each returning focus to **Find more subtitles** with playback state and position unchanged; the video never pausing; focus staying inside the popup; the popup announced as a dialog with an accessible name; and the ~90%-width / ~64rem / ~85%-height and narrow-fill rules carried as structural hooks (container relationship, sizing class or attribute) with no measured pixel or rem assertion. **Modal precedence and fullscreen (plan challenge decision 1; ADR 0058)**: a page-delivered Escape closes only the open dialog and never requests a fullscreen exit; a `fullscreenchange` exit with the dialog open re-enters the same common dismiss path exactly once, leaving the CC panel open and still rendered, **Find more subtitles** focused after the exit, dialog-only search detached once, and playback state and position unchanged; the two event paths are coordinated so dismissal, detachment and focus return each happen once. **Pointer isolation**: the backdrop consumes its dismissing pointer interaction so the pause and seek handlers underneath never receive it.
  - **Group B — DOM-level unit witnesses for hotkey arbitration, proven against an already-required shell control**: while the popup is open, Space activates the focused shell control instead of pausing the video, and arrow keys do not seek. Drive the shell's existing **close button** or another control the shell is already required to render; no control is added for testing. The real search-checkbox Space assertion is rebound in T010–T013, where the real labelled checkbox exists.
  - **Browser layout and visibility proofs (not unit tests)**: the popup visible inside the player in fullscreen, its measured width and height at each receipt size, and the narrow-player fill. These are proven by the fifteen Chromium receipts in the downstream checkpoints, which stay in full.

### Implementation

- [X] T008 [US2] **Build lane**. After T007: Add `web/src/features/playback/FindSubtitlesDialog.tsx` as the in-player modal shell with its sizing, title, close button, Escape and outside-click dismissal, focus return to **Find more subtitles**, focus containment, dialog announcement, and player-hotkey suppression while open. All three dismissal controls run the one common dismiss path, leave playback state and position unchanged, and the backdrop consumes its dismissing pointer interaction. The modal Escape handler dismisses only the dialog and never requests a fullscreen exit; `BrowserPlayer` observes `fullscreenchange` and, when the player leaves native fullscreen with the dialog open, runs the same common dismiss path once — CC panel retained and open, **Find more subtitles** focused after the exit, dialog-only search detached once, playback uninterrupted. Style the dialog from the already-authorized `web/src/features/playback/SubtitlesTab.css` and existing theme tokens, adding no new token (plan challenge decision 5). Wire the shell from `web/src/features/playback/BrowserPlayer.tsx` so it renders inside the player boundary and the video keeps playing. Do not add search, results or download behaviour in this task.
- [X] T009 [US2] **Build lane**. After T008: Make T007 Group A and Group B pass and keep the **applicable** T002 interaction tests green. This task ships no search and no download, so the acquisition cases pinned at T002 whose entry point moved out of the tab stay red here and are rebound in T010–T013 and T014–T016 per the Phase 2 baseline and rebinding rule.

**Checkpoint**: The popup shell opens, dismisses and owns focus and hotkeys, proven against an already-required shell control. No search yet; the real-checkbox Space assertion is rebound in the results slice.

**Phase 4 receipt (Build lane, Anvil, HEAD `c5e7fcde`)**:

- **Red first (T007)**: with the T008 production files stashed, `npx vitest run src/features/playback/BrowserPlayer.test.tsx -t "DEV-593 US2"` → **9 failed of 9**; `npx vitest run src/features/playback/subtitlesTab.test.tsx -t "DEV-593 US2"` → **2 failed of 2**. Same filters after T008 → **9 of 9** and **2 of 2** pass.
- **Group A (8 cases, `BrowserPlayer.test.tsx`)**: popup rendered inside `.browser-player-frame`/`media-controller` with the FR-010 title and `aria-modal`; focus moves inside and Tab/Shift+Tab stay contained; close-button, Escape and outside-pointer dismissal each return focus to **Find more subtitles** with `media.calls` empty and `paused`/`currentTime` unchanged; page Escape never calls `exitFullscreen` and the CC panel stays open and rendered; the backdrop's `pointerdown` returns `false` (default prevented) and never reaches the document-level panel dismissal; a `fullscreenchange` exit with the popup open dismisses once (focus spy called exactly once), keeps the panel open and leaves playback unchanged; the `data-find-dialog-size` hook is `standard` above ~36rem and `narrow` below it. Structural hooks only — no measured pixel or rem assertion.
- **Group B (1 case, `BrowserPlayer.test.tsx`)**: with the popup open and focus on the already-required panel close button, Space runs no action (`media.calls` empty, video still playing) and ArrowRight/ArrowLeft do not seek. The real search-checkbox Space assertion stays for T010.
- **Entry-point cases (2, `subtitlesTab.test.tsx`, `-t "DEV-593 US2"`)**: **Find more subtitles** opens the popup with the CC panel still open and rendered; Escape closes it, returns focus to the button, starts no search (`searchQueries` empty) and never pauses.
- **Whole-suite counts**: `npx vitest run src/features/playback/BrowserPlayer.test.tsx` → **150 of 150** pass (the 141 pre-existing cases plus the 9 US2 cases). `npx vitest run src/features/playback/subtitlesTab.test.tsx` → **13 passed / 62 failed**: the 62 acquisition cases pinned at T002 whose entry point moved out of the tab are red by design pending T010–T016, unchanged in count from Phase 3. Applicable T002 cases still green: the track-switch case in `subtitlesTab.test.tsx` and the caption-visibility case in `BrowserPlayer.test.tsx`.
- **Gates**: `npx tsc --noEmit` clean; `npm run lint` (vocabulary, api, eslint `--max-warnings 0`, prettier) clean; `pwsh -NoProfile -File scripts/run-web-gates.ps1` → **exit 1**, `Tests 64 failed | 1419 passed (1483)`. The 64 are the 62 by-design acquisition reds above plus **2 pre-existing reds in `web/src/features/playback/subtitleSelector.test.tsx`** ("shows honest empty copy for a successful empty result", "groups by the wire language in first-appearance order and keeps incoming order inside each group") that reproduce with every Phase 4 change stashed at `c5e7fcde`; they follow from the Phase 3 tab rewrite and sit outside this ticket's named test envelope, so they are reported, not edited here.
- **Open item for a ruling (FR-010)**: `Find subtitles · <title> (<year>)` needs a release year, and `BrowserPlayer.tsx` receives only `title`/`movieId` today. `FindSubtitlesDialog.tsx` and `BrowserPlayer.tsx` therefore take an optional `year` prop and render the year when it is supplied, with no fetch and no new field per `design.md:179-180`. The single wiring line sits in `web/src/features/movie-details/MovieDetailsView.tsx`, which is outside the approved Q3 envelope (`brief.md` File envelope), so it waits for a cited Patron ruling.
- **Deliberately not here**: search, results, download, the search-generation guard and the real checkbox Space/arrow witnesses are T010–T013; the dialog-only search detachment witness arrives with search in that slice, since Phase 4 ships no search to detach.

---

## Phase 5: User Story 3 — search, grouped results, provider line and Details (Priority: P1)

**Goal**: Opening the popup runs one scoped search across preferred languages and every enabled provider, streams grouped results with counts and states, supports Add language and per-language Retry, renders the five columns with row-click ticking and visible ineligible rows, and shows the footer provider line with **Details** (FR-014–FR-021).
**Independent Test**: Web tests assert search on open, streamed headings with counts and answering progress, group order, ranking, the five columns, row-click toggling with labelled checkboxes, "On this movie" and out-of-quota rows untickable, read-only library behaviour, no-results and failed-search Retry, Add language, the footer provider line and Details contents, no quota or provider text above the first group, and no cross-movie results.
**Order**: After Phase 4.

### Tests

- [ ] T010 [US3] **Build lane**. After T009: Author failing tests in `web/src/features/playback/subtitlesTab.test.tsx` and `web/src/features/playback/BrowserPlayer.test.tsx` for: **the real search-checkbox Space assertion rebound from T007 Group B** — Space on a real labelled result-row checkbox toggles that checkbox instead of pausing the video, and arrow keys still do not seek; **the cross-surface language-name assertion rebound from T004 Group A** — the tab's language headings use the same names as the popup's group headings; **the T002 search, group, provider-line, quota and read-only cases rebound to the popup entry point**; opening the popup starting one search for every preferred language across every enabled provider with results filling in as each provider answers; one heading per group carrying its count, and the heading saying how many providers have answered while providers are still answering; groups in preferred-language configured order then added languages; match percent then download count inside a group; the tick / Release / Match / Downloads / Provider columns with the full wrapping release name, the percent plus "Exact file" for a hash match, the compact download count and the provider name; a click anywhere on a row toggling its labelled checkbox and no per-row Get button; "On this movie" rows visible and untickable; out-of-quota rows visible and untickable with the reset time where known; a read-only library with one reason line above the table, all ticks disabled and results still shown; a language with no results saying so; a failed language search offering Retry in its heading; **+ Add language** adding a group; the footer provider line and **Details** with name, state, failure reason, downloads left and known reset; no quota or provider text above the first result group; and results from a previous movie not appearing for the newly shown movie. **Search isolation (plan challenge decision 2)**: a unique generation per opening guards every provider result, error and settle write by the active generation and the movie, and is invalidated on dismissal or navigation — with witnesses that a late provider result populates neither a reopened dialog for the same movie nor a dialog for a newly shown movie. **Row behavior (plan challenge decision 4)**: provider- and release-supplied strings, reasons and reset text render as literal text, including batch reasons where a batch reason is shown, with a markup-shaped witness proving markup-shaped content never enters the HTML tree; row body, native checkbox, checkbox label and Space each produce exactly one native toggle per action; rows stack below about 36rem keeping their table/header associations and accessible checkbox names.

### Implementation

- [ ] T011 [US3] **Build lane**. After T010: Move search, streamed groups, language additions, retry, results and provider controls into `web/src/features/playback/FindSubtitlesDialog.tsx`, reusing `web/src/features/playback/useSubtitleAcquisition.ts` and `web/src/features/playback/subtitleAcquisition.ts` and consuming generated types only. Scope the search session to the movie and the dialog, and detach or cancel dialog-only search work on explicit dismiss. Assign a unique generation to each opening, guard every provider result, error and settle write by the active generation **and** the movie, and invalidate the generation on dismissal or navigation so late results cannot populate a reopened dialog for the same movie or a newly shown movie. Render provider- and release-supplied strings, reasons and reset text as literal text only. Give row body, native checkbox, checkbox label and Space activation a single native toggle per action (design §2c, §6). Stack rows below about 36rem while keeping table/header associations and accessible checkbox names. Wire the shrinkable Release cell for arbitrary unbroken tokens with `overflow-wrap: anywhere` and `min-width: 0` on the relevant item, styled from `web/src/features/playback/SubtitlesTab.css` and existing theme tokens with no new token.
- [ ] T012 [US3] **Build lane**. After T011: Update `web/src/features/playback/SubtitlesTab.tsx` / `SubtitlesTab.css` and `web/src/features/playback/SubtitlePanel.tsx` as needed so no acquisition control, provider summary or quota text remains in the side panel, and confirm the popup renders no quota or provider text above the first result group. `SubtitlesTab.css` is also the authorized stylesheet for the dialog (existing theme tokens only, no new token).
- [ ] T013 [US3] **Build lane**. After T012: Make T010 pass — including the real search-checkbox Space assertion and the language-name assertion rebound from T007 Group B and T004 Group A, the generation-guard late-result witnesses for the same movie after reopen and for a newly shown movie, the literal-text markup-shaped witness, the single-toggle-per-action witnesses and the narrow stacked-row table/header and checkbox-name witnesses — and confirm that every T002 case rebound to the popup entry point in this slice (search, groups, provider line, quota, read-only) is green again. The batch-side T002 cases stay rebound for T014–T016.

**Checkpoint**: The popup searches, streams grouped results and reports providers. No download yet.

---

## Phase 6: User Story 4 — viewer-submitted serial batch and activation (Priority: P1)

**Goal**: The download bar appears with selected rows, the batch runs serially from a display-order snapshot with per-row states and failure isolation, the track list refreshes once, the first successful row in display order becomes active with captions, all-success closes the popup, and failures keep it open (FR-022–FR-027).
**Independent Test**: Web tests assert one-row and n-row button labels, count and metered spend, the display-order snapshot, serial processing, per-row waiting / done / failure and expiry, batch progress, failure isolation, a single refresh, first-success activation, all-success close, partial-failure and expiry retention with "On this movie" on successes, dismiss / reopen without duplicate submission, and no cross-movie mutation.
**Order**: After Phase 5.
**Q4 lifecycle this phase must implement** (`brief.md` Q4; `CONCLUSIONS.md` Q4): dialog-only search closes independently — an explicit dismiss always closes the popup, restores focus to **Find more subtitles**, and detaches or cancels dialog-only search work. A submitted batch is movie-scoped: its state and progress **outlive dialog dismissal** and are reusable on reopen, which shows that progress and prevents duplicate submission. The **existing player / acquisition-hook boundary** (`BrowserPlayer.tsx` with `useSubtitleAcquisition.ts` / `subtitleAcquisition.ts`) is the lifetime boundary that owns a submitted batch; `FindSubtitlesDialog.tsx` renders that state and owns none of it. All batch and results UI stays inside the new dialog. A batch from a previous movie must not update the newly shown movie.

### Tests

- [ ] T014 [US4] **Build lane**. After T013: Author failing tests in `web/src/features/playback/subtitlesTab.test.tsx` and `web/src/features/playback/BrowserPlayer.test.tsx` for: the download bar appearing only with at least one ticked row, showing "n selected", the metered spend when the selection spends metered quota, and **Download and play** for one row and **Download n** for more; the ticked rows snapshotted in popup display order at submission and processed one after another through the existing route; per-row waiting, done and failed-with-reason states; an expired candidate saying so on its row; one failure not stopping the rest; the bar reporting batch progress; the track list reloading exactly once; the first successful row in popup display order becoming the active track with its captions showing; the popup closing when every row succeeded with the side panel showing the new tracks and the active one checked; the popup staying open on failed or expired rows with successful rows showing "On this movie"; a submitted batch continuing for the same movie after a dismiss, with the reopened popup showing progress and no duplicate submission; a batch from a previous movie not updating the newly shown movie; and downloads never starting automatically. **Single flight (plan challenge decision 3)**: the movie-scoped running-batch claim is taken synchronously before any async work begins, submit is disabled while a batch is running, reopening renders that batch's progress, tracks refresh once after the entire display-order snapshot settles terminally, and the first successful displayed row in that snapshot is activated — with witnesses that a rapid double submit and a dismiss/reopen each produce exactly one batch and exactly one refresh. The same task also asserts the lifetime boundary: dismissing the dialog while a submitted batch is running does not cancel or reset it, the movie-scoped batch state and progress survive dismissal and are reused on reopen rather than recreated, dialog-only search still detaches on dismiss, and no batch UI moves out of the new dialog.

### Implementation

- [ ] T015 [US4] **Build lane**. After T014: Implement the download bar and the batch UI in `web/src/features/playback/FindSubtitlesDialog.tsx`, reusing the existing acquisition hook and helpers and the existing download route: display-order snapshot at submission, serial processing, per-row states, batch progress, failure isolation, a single track refresh, activation of the first successful row in the snapshot with captions, all-success close, partial-failure and expiry retention with "On this movie" on successes, completion for the same movie after a dismiss, progress on reopen with duplicate submission prevented, and no cross-movie mutation. **Only the batch UI is implemented in the dialog.** The already-approved lifetime and operation of a submitted batch belong to the existing movie-scoped player / acquisition-hook boundary (`BrowserPlayer.tsx` with `useSubtitleAcquisition.ts` / `subtitleAcquisition.ts`), so the submitted state and progress outlive dialog dismissal and are reused on reopen; the dialog renders that state and owns none of it, and dialog-only search still detaches on dismiss. Targeted edits to `web/src/features/playback/useSubtitleAcquisition.ts`, `web/src/features/playback/subtitleAcquisition.ts` and `web/src/features/playback/BrowserPlayer.tsx` only where ticket behaviour requires them. All batch and results UI stays inside the new dialog. The single-flight claim is taken **synchronously** at the existing movie-scoped player / acquisition-hook boundary before any async work, submit stays disabled while a batch is running, reopening renders the running batch's progress, and the single track refresh plus first-success activation happen once after the entire display-order snapshot settles terminally.
- [ ] T016 [US4] **Build lane**. After T015: Make T014 pass and confirm that every T002 case rebound in this slice is green again — three downloads publishing three tracks, continuation after failure, expiry, known quota and named provider failures. **Every T002 case rebound in T010–T013 and T014–T016 must be green by the end of this task**; nothing stays red into Phase 7.
- [ ] T017 [US4] **Build lane**. After T016: Confirm no tracked edit was made outside the authorized envelope in `plan.md`. If any is needed, **STOP** and return to Patron for a fresh §2.3 item 6 ruling rather than making it.

**Checkpoint**: The full viewer flow works end to end in the web suites.

---

## Phase 7: User Story 5 — keyboard-only and screen-reader proof, then the two-provider e2e (Priority: P2)

**Goal**: Prove the keyboard-only flow and the screen-reader announcements, then rebind the three authorized e2e specs and add the deterministic two-provider e2e after integration (FR-030; ticket Must keep working `recon-DEV-593:102`, Acceptance e2e `:136–139`). The Escape proof is taken in the windowed player against a still-open dialog, such as a partial-failure batch, alongside the separate all-success auto-close proof.
**Independent Test**: Web tests drive the flow with keyboard events only and assert accessible names, the announced count and the dialog announcement, including Escape closing a still-open dialog after a partial failure, page-Escape precedence and focus return with playback unchanged for every dismissal control; the rebound e2e specs keep every existing behavioural assertion, and the new e2e opens CC and Find more, ticks two rows from two providers, presses **Download 2**, and observes the closed popup, two new tracks in the side panel and the first one active with captions.
**Order**: After Phase 6.

- [ ] T018 [US5] **Build lane**. After T017: Author failing tests in `web/src/features/playback/subtitlesTab.test.tsx` and `web/src/features/playback/BrowserPlayer.test.tsx` for the keyboard-only flow — open CC, choose a track, open the popup, tick rows, download, close with Escape — and for the screen-reader contract: every tick has a label, the download button announces the selected count, and the popup is announced as a dialog. **Retain the windowed Escape proof against a still-open dialog** — a partial-failure batch keeps the popup open, Escape is the dismissal method exercised in that proof, focus returns to **Find more subtitles** and playback is unchanged — and keep the all-success auto-close proof as a separate, distinct case rather than a substitute for it. Also assert page-Escape precedence (Escape closes only the dialog, no fullscreen exit requested) and that every dismissal control returns focus to Find more with playback unchanged, including backdrop pointer isolation. Keep the narrow (below about 36rem) witnesses for accessible checkbox names, row/header associations and the selected-count announcement. The close button and the outside click remain covered by T007. Then make them pass with targeted edits inside the envelope.
- [ ] T019 [US5] **Build lane**. After T018: Rebind the three e2e specs authorized by the supplemental Q3 ruling — `web/e2e/dev525-subtitle-search.e2e.ts`, `web/e2e/dev552-subtitle-batch.e2e.ts`, `web/e2e/dev567-api-failure-toast.e2e.ts` — with targeted selector and navigation changes only, so each opens CC and then **Find more subtitles** to reach the Find subtitles dialog instead of the removed in-tab subtitle search region, **preserving every existing behavioural assertion**. Then add `web/e2e/dev593-find-subtitles-dialog.e2e.ts` as a separate deterministic test in the existing web test conventions: open CC, then Find more; tick two rows from two providers and press **Download 2**; observe the popup close, two new tracks in the side panel, and the first one active with captions showing. Do not edit the web e2e runner configuration — it stays outside the approved envelope.
- [ ] T020 [US5] **Build lane**. After T019: Run `npm run test`, `npx tsc --noEmit`, `npm run lint` (which includes `check:vocabulary`) and `npm run e2e` from `web/`, and report each result as it stands. The full web suite must be green here, including every T002 case rebound in T010–T013 and T014–T016, the three rebound e2e specs from T019 and the new `web/e2e/dev593-find-subtitles-dialog.e2e.ts`. Check that the existing e2e TypeScript project still typechecks with the rebound and new specs. Report exit 2 / `SKIPPED (scope-empty)` as the gate reports it — never as a pass. Do not lower any threshold to make a gate pass.

**Checkpoint**: Local Build complete after T020. Gate-only verification, the fifteen Chromium receipts, review and rebase are downstream.

---

## Downstream checkpoints (Conductor-sequenced; not Build)

These are not local Build tasks. They keep read-only verification and gate execution on the owning seats.

1. **Diff-scoped web gates** on the implementation head: `pwsh -NoProfile -File ./scripts/run-web-gates.ps1`, plus lint, typecheck, tests and `check:vocabulary`. Exit 1 or `Could not run` blocks; exit 2 is reported as the gate reports it and is never a PASS. A scope-empty result does not prove the web changes were checked.
2. **Fifteen Chromium receipts** on a real library movie with at least two enabled providers through the connected Test URLs portal: three screenshots at each of 1920×1080, 1366×768, 1024×768, 480×800 and 1920×1080 fullscreen; the 1366×768 first-screen checks for the panel and for at least six popup rows; `scrollWidth <= clientWidth` and no ellipsis for every popup Release cell, including a long unbroken release token; no acquisition provider or quota summary in the side panel or above the first popup group; the narrow (480×800) checkbox-name and selected-count screen-reader witnesses; and the keyboard-only flow with dialog, checkbox and count announcements. **Plus one real Chromium interaction receipt** for native fullscreen exit with the popup open: open the popup in native Chromium fullscreen, then press the **real Escape key** while the dialog is open (a fullscreen-control click or a synthetic keydown does not exercise the finding); record the browser leaving fullscreen, the popup dismissed through the common dismiss path, the CC panel retained, **Find more subtitles** focused, and playback uninterrupted. The separate page-keydown test still covers modal precedence. All fifteen layout screenshots stay. Kept separate from the automated two-provider e2e.
3. **Size L review** on all three L-tier axes with explicit dispositions, under the Q6 closing contract: block actionable Critical, High and Medium findings with a concrete in-scope user-facing failure or a ticket acceptance breach, block any explicit acceptance, required gate or evidence miss regardless of severity, record dispositions for other Medium and Low findings, two review rounds with up to two fix commits per round, re-review of the fix diff only, and unresolved above-bar items at the cap routed to the owner through the PR without declaring closure.
4. **Rebase and rebased-head gates**: repeat the applicable gate set on the rebased delivery head with the same result semantics.
5. **Follow-ups**: a follow-up ticket requires Critical or High severity, broken behaviour, or an owner request; otherwise it is recorded as `noted, no ticket` in `specs/DEV-593/CONCLUSIONS.md`. Patron decides and Rigger alone files.

---

## Dependencies & Execution Order

### Phase Dependencies

- **Phase 0**: Blocks all Build work; Gate 1 completes at the T000 user merge before T001+.
- **Phase 1**: Depends on Gate 1; blocks production edits; read-only on Wisp and Keel.
- **Phase 2**: Depends on Phase 1 — must-keep coverage pinned green before any layout change.
- **Phase 3**: Depends on Phase 2 — installed-only side panel.
- **Phase 4**: Depends on Phase 3 — popup shell opened from the panel's Find more button.
- **Phase 5**: Depends on Phase 4 — search and results inside the shell.
- **Phase 6**: Depends on Phase 5 — batch downloads from ticked result rows.
- **Phase 7**: Depends on Phase 6 — keyboard / screen-reader proof and the e2e after integration.
- **Downstream**: Depends on Phase 7 — gates, receipts, review, rebase.

### User Story Dependencies

- **US1 (P1)**: Phase 3 — MVP; the panel is usable on its own.
- **US2 (P1)**: Phase 4 — needs US1's Find more button; independently demonstrable as a shell.
- **US3 (P1)**: Phase 5 — needs the US2 shell.
- **US4 (P1)**: Phase 6 — needs US3's ticked rows and the existing acquisition hook.
- **US5 (P2)**: Phase 7 — needs the whole flow.

### Parallel Opportunities

- None inside the envelope: the two web test suites and the production files are shared across phases, so same-file edits are never `[P]`. Parallelism is available only to tasks the Conductor assigns to different seats (for example the Palette design artifact and the Keel ADR during Phase 2 of the pipeline).

### MVP scope

Phase 3 alone delivers the ticket's headline layout change — the side panel lists this movie's tracks and starts no search. Phases 4–6 deliver the popup and the full acquisition flow. Phase 7 closes the keyboard / screen-reader proof and the e2e.

---

## Notes

- The authorized envelope is fixed by the Q3 §2.3 item 6 ruling; any tracked edit, deletion or rewrite outside it returns to Patron for a fresh ruling (T017 enforces this).
- No API shape, generated artifact, database, dependency, configuration, `Features:LocalPlay`, secret, `Process.Start` or backend test change is in scope.
- Downloads stay viewer-selected and never automatic; the popup never pauses the video; the track list refreshes exactly once per batch.
- `subtitleSelector.test.tsx` and other playback files outside the envelope are not touched.
- Palette `design.md` and Keel's ADR `docs/adr/0058-in-player-find-subtitles-dialog.md` are assigned artifacts owned by those seats; this list neither creates nor edits them.
- The three rebound e2e specs are authorized by the supplemental Q3 ruling for targeted selector and navigation rebinding only; the web e2e runner configuration stays outside the envelope.
- Standing gate semantics apply throughout: `SKIPPED (scope-empty)` is non-blocking only where the gate truly has no applicable diff, `Could not run` blocks, and a scope-empty result does not prove the web changes were checked.
