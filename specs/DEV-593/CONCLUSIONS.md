# DEV-593 grill conclusions

---

## Q1 UI classification and design artifact

### Keel

[from Keel] /grill-with-docs DEV-593. Worktree F:/Dev/LamuFlix.worktrees/feature-593-spec, branch feature/593-spec, HEAD 187f0beadd129bd1a326795272eebfa099495a9c. Read DEV-593, recon-DEV-593 (verbatim ticket at lines 28-151), and specs/PRODUCT.md. One question at a time, max 12; from Q13 onward recommendations go into ASSUMPTIONS.md as [assumed], with deliberate cited Patron rulings for any section 2.3 item in specs/DEV-593/CONCLUSIONS.md. Keel appends the full exchange there after each answer. Q1: Should DEV-593 enter Phase 2 as UI-design work, with the ui: tag and a Palette design.md? I recommend yes because ticket Scope introduces a fullscreen-safe player modal, responsive layout and keyboard/focus states, and Acceptance requires five Chromium layouts. This adds a Palette artifact before plan challenge and leaves ticket scope intact. Please give a cited ruling and determine the tag recording with Rigger under the charter. Reply directly with Q1 ruling. Facts come from recon-DEV-593. If you need one that is not there, reply needs recon: <question> and stop there.

### Patron

DEV-593 Q1 ACCEPT: Yes - enter Phase 2 as UI-design work with ui: tag and Palette specs/DEV-593/design.md before plan challenge. Basis: (1) Ticket Scope requires fullscreen-safe in-player modal, responsive panel/popup sizing, and keyboard/focus/hotkey states - recon-DEV-593 lines 36, 39-42, 52-59, 109 - and Acceptance requires four sizes plus fullscreen Chromium receipts, lines 117-126; specs/PRODUCT.md lines 27-28 makes that ticket text authoritative. (2) task-pipeline line 16 assigns Palette design.md on ui: tickets at size L (DEV-593 is size-L, DEV-593 note line 4) and line 84 places Palette design.md at Phase 2 step 4, before plan challenge at step 6. (3) No section 2.3 care item is triggered and ticket scope is unchanged - recon-DEV-593 lines 19-21 finds no dependency, project/layer, schema, API shape, LocalPlay, secret or Process.Start change; specs/PRODUCT.md lines 45-52. Tag recording determined: Patron decides the ui: classification; Rigger alone records it on DEV-593 via Edit-YouTrackIssue.ps1 and reports the verified line per task-pipeline lines 53 and 57 - Patron and Keel do not write YouTrack. No owner checkbox and no blocked structural.


---

## Q2 Numbered ADR

### Keel

[from Keel] /grill-with-docs DEV-593, Q2. Worktree F:/Dev/LamuFlix.worktrees/feature-593-spec, notes DEV-593 and recon-DEV-593. Does DEV-593 require a numbered ADR at Phase 2 step 5? I recommend yes under task-pipeline lines 16 and 85 and Keel role, since size-L is confirmed. Keep the ADR narrow: fullscreen ownership requires the modal under the player, which couples focus and hotkey arbitration to the player boundary and rules out a document-root overlay. Record the trade-off without changing architecture or scope. Draft waits for the Conductor-assigned number in the step 5 ask. Please send the reply back to Keel via maestri ask Keel so it survives terminal clipping. Please reply with your cited ruling. Facts come from recon-DEV-593. If you need one that is not there, reply needs recon: <question> and stop there.

### Patron

DEV-593 Q2 ACCEPT: Yes - a narrow numbered ADR is required at Phase 2 step 5, drafted by Keel once the Conductor assigns its number. Basis: (1) DEV-593 is size-L (DEV-593 note line 4), and task-pipeline line 16 assigns Keel ADR on the L tier while line 85 states on L tickets Keel drafts ADR in docs/adr/. (2) The ticket itself fixes the decision the ADR records: the popup is rendered inside the player so it shows in fullscreen and focus returns and hotkeys are suppressed while it is open - recon-DEV-593 lines 52-59 and 109 - so the ADR records fullscreen ownership under the player boundary with focus and hotkey arbitration coupled to it, and a document-root overlay ruled out. (3) This records a ticket-mandated trade-off only: no architecture, scope, dependency, schema or API change, and no section 2.3 care item per recon-DEV-593 lines 19-21 and specs/PRODUCT.md lines 45-52; ticket text is authoritative per specs/PRODUCT.md lines 27-28. No owner checkbox and no blocked structural.


---

## Q3 Web file boundary and §2.3 item 6

### Keel

[from Keel] /grill-with-docs DEV-593, Q3. Worktree F:/Dev/LamuFlix.worktrees/feature-593-spec, notes DEV-593 and recon-DEV-593. Which file and architecture boundary should Quill plan from? I recommend keep BrowserPlayer and SubtitlePanel as player/CC integration, use SubtitlesTab for installed tracks and the new in-player FindSubtitlesDialog.tsx in the existing playback folder for search controls/results, reuse useSubtitleAcquisition and subtitleAcquisition for existing behavior, and keep CSS local to that feature. Bound existing source edits to the six recon lines 24 files, with targeted edits only where ticket behavior requires them. Update the two recon line 25 web tests and add the ticket-required e2e in the existing web test conventions. Keep generated API, endpoint, DB, dependencies, LocalPlay and configuration outside this scope. Please confirm a deliberate section 2.3 file-scope ruling for any tracked edits in this envelope, and reply via maestri ask Keel. Please reply with your cited ruling. Facts come from recon-DEV-593. If you need one that is not there, reply needs recon: <question> and stop there.

### Patron

DEV-593 Q3 ACCEPT with section 2.3 file-scope ruling: Quill plans from BrowserPlayer and SubtitlePanel as player/CC integration, SubtitlesTab for installed tracks only, a new in-player FindSubtitlesDialog.tsx in the existing web/src/features/playback folder for search controls and results, reuse of useSubtitleAcquisition and subtitleAcquisition, and CSS local to that feature. Basis: (1) This is the deliberate section 2.3 item 6 ruling per specs/PRODUCT.md lines 45-52: existing tracked source edits are bounded to the six files at recon-DEV-593 line 24 - SubtitlesTab.tsx, SubtitlesTab.css, SubtitlePanel.tsx, BrowserPlayer.tsx, useSubtitleAcquisition.ts, subtitleAcquisition.ts - with targeted edits only where ticket behaviour requires them; any tracked edit, deletion or rewrite outside that envelope returns to Patron for a fresh ruling. (2) The envelope is ticket-forced, not added scope: the ticket moves search, language, provider, quota and download controls from the Subtitles tab to an in-player popup while the tab keeps only installed tracks - recon-DEV-593 lines 43-60 - and ticket text is authoritative per specs/PRODUCT.md lines 27-28; the new dialog file in the existing playback folder is not a new project, folder or layer, and no new dependency, generated API, endpoint, DB, LocalPlay or configuration work is in scope per recon-DEV-593 lines 17-21. (3) Tests are bounded to updating the two web tests at recon-DEV-593 line 25 - subtitlesTab.test.tsx and BrowserPlayer.test.tsx - plus the ticket-required e2e in existing web test conventions per recon-DEV-593 lines 143-147, with no backend test or contract change implied. No owner checkbox and no blocked structural.


---

## Q4 Dialog and batch lifecycle

### Keel

[from Keel] /grill-with-docs DEV-593, Q4. Worktree F:/Dev/LamuFlix.worktrees/feature-593-spec, notes DEV-593 and recon-DEV-593. Which lifecycle should govern dialog search and a viewer-submitted batch if the user closes the dialog mid-flight? I recommend opening alone starts one scoped search session (plus explicitly added languages/retries), closing can detach/cancel dialog-only search work, but an already submitted download batch runs to completion for the same movie. Snapshot ticked rows in display order at submit, process serially, refresh once, and activate the first successful row in that snapshot. Explicit dismiss always works and restores focus. Reopen during the same batch shows its progress and avoids duplicate submission, and an old movie cannot mutate the new movie after navigation. This reconciles Escape/backdrop, streaming results, sequential downloads and selection order in recon lines 57-64 and 88-96 without changing the API. Reply via maestri ask Keel. Please reply with your cited ruling. Facts come from recon-DEV-593. If you need one that is not there, reply needs recon: <question> and stop there.

### Patron

DEV-593 Q4 ACCEPT: Adopt that lifecycle - opening alone starts one scoped search session, explicit dismiss always closes and restores focus, dialog-only search is detached or cancelled on close, and a viewer-submitted batch for the same movie runs to completion from a display-order snapshot of ticked rows, processed serially with one refresh and activation of the first successful row in that snapshot; reopening during the same batch shows its progress with no duplicate submission, and a batch from a previous movie must not mutate the newly shown movie. Basis: (1) Ticket fixes open, close and focus behaviour - opening starts the search across preferred languages and providers, and the popup closes by close button, Escape or outside click with focus returning to Find more - recon-DEV-593 lines 53-60 and Acceptance lines 135-136. (2) Ticket fixes batch semantics - rows show waiting, done or failed without one failure stopping the rest, the track list reloads once, and the first successful row in popup display order becomes active - recon-DEV-593 lines 84-96; snapshot-in-display-order plus serial processing is the reading that preserves that order without changing the existing sequential download route at lines 99-107. (3) No API or scope change follows: downloads stay viewer-selected and never automatic per recon-DEV-593 line 111, and recon-DEV-593 lines 17-21 identifies no new endpoint, dependency or section 2.3 touch. No owner checkbox and no blocked structural.


---

## Q5 Implementation order, evidence and gates

### Keel

[from Keel] /grill-with-docs DEV-593, Q5. Worktree F:/Dev/LamuFlix.worktrees/feature-593-spec, notes DEV-593 and recon-DEV-593. What implementation and evidence order should the plan require? I recommend first establish the two targeted React/Vitest regressions then extract installed tracks and the in-player modal with responsive/focus/hotkey behavior; next move search/results/provider controls; then implement viewer-submitted batch, single refresh, activation and failure handling with regression tests per slice. Add deterministic two-provider e2e using existing web conventions after integration, separate from 15 real-movie Chromium receipts (four sizes plus fullscreen) through the connected Test URLs portal and the ticket's six-row and no-clipping checks. Prove web lint/typecheck/tests/check:vocabulary and diff-scoped run-web-gates exit 0 on the implementation head, with no C# feature scope and standing gate semantics for any scope-empty scripts. Start production work only after Gate 1. Basis recon lines 98-147 and DEV-593 lines 16-19. Reply via maestri ask Keel. Please reply with your cited ruling. Facts come from recon-DEV-593. If you need one that is not there, reply needs recon: <question> and stop there.

### Patron

DEV-593 Q5 ACCEPT: Require that implementation and evidence order - targeted React and Vitest regressions first, then installed-tracks extraction and the in-player modal with responsive, focus and hotkey behaviour, then search, results and provider controls, then viewer-submitted batch with single refresh, activation and failure handling with regression tests per slice, then the deterministic two-provider e2e, with the 15 real-movie Chromium receipts kept separate. Basis: (1) Ticket Acceptance fixes the evidence set: receipts at 1920x1080, 1366x768, 1024x768, 480x800 plus fullscreen with three screenshots each, the 1366x768 first-screen checks for the panel and at least six popup rows, the no-clipping scrollWidth check, and no quota or provider text in the panel or above the first popup group - recon-DEV-593 lines 117-131 - plus web tests at lines 132-142, the two-provider e2e at lines 143-146, and lint, typecheck, tests and check:vocabulary at line 147. (2) Must-keep behaviour from DEV-552, DEV-553, DEV-501 and DEV-507 at recon-DEV-593 lines 98-111 is regression-first work, and the recorded baseline at DEV-593 lines 16-19 (195 of 195 Vitest passed, tsc and eslint clean) is the comparison point. (3) Gates run diff-scoped on the implementation head with standing scope-empty semantics, no C-sharp feature scope follows from recon-DEV-593 lines 17-21, and production work starts only after Gate 1 per the Phase 2 step 7 boundary in task-pipeline. No section 2.3 item, no owner checkbox and no blocked structural.


---

## Q6 Closing bar, frozen scope and caps

### Keel

[from Keel] /grill-with-docs DEV-593, Q6. Worktree F:/Dev/LamuFlix.worktrees/feature-593-spec, notes DEV-593 and recon-DEV-593. What closing bar and caps should govern the frozen DEV-593 review? I recommend actionable Critical/High and Medium findings with a concrete in-scope user-facing failure or ticket acceptance breach block, and any explicit acceptance or required gate/evidence miss blocks regardless of attached severity. Log explicit dispositions for other Medium and Low findings. Close with two review rounds max, two fix commits per round max, re-review the fix diff only, and route unresolved above-bar items at cap to the owner via the PR without declaring closure. Freeze to ticket Scope and Acceptance in recon lines 32-147 and the Q3 web file boundary. Anything else is a follow-up issue, not a finding in this round. Basis task-pipeline lines 25-29, 112 and 118-125 and the agent-pipeline Loop Discipline. Is that the closing contract, with the grill complete and no open or assumed decisions? Reply via maestri ask Keel. Please reply with your cited ruling. Facts come from recon-DEV-593. If you need one that is not there, reply needs recon: <question> and stop there.

### Patron

DEV-593 Q6 ACCEPT as amended: That is the closing contract and the grill is complete at Q6 with no open or assumed decisions - Q1 to Q6 are deliberate cited rulings, the ADR number and Palette design.md are assigned artifacts not open decisions, and the Rigger tag recording is an execution step not an open decision. Basis: (1) Blocking bar as stated: actionable Critical, High and Medium findings with a concrete in-scope user-facing failure or ticket acceptance breach block, and any explicit acceptance, required gate or required evidence miss blocks regardless of attached severity, with explicit dispositions logged for other Medium and Low findings; caps are two review rounds and two fix commits per round with re-review of the fix diff only, and unresolved above-bar items at cap go to the owner via the PR without declaring closure - task-pipeline lines 25-29 and Phase 4 adjudication at lines 118-125. (2) Frozen scope is the ticket Scope and Acceptance at recon-DEV-593 lines 32-147 within the Q3 web file boundary, and ticket text is authoritative per specs/PRODUCT.md lines 27-28. (3) Amendment on follow-ups only: out-of-round items are not findings in this round, and a follow-up ticket is filed only where the charter threshold is met - Critical or High severity, broken behaviour, or owner request - otherwise it is recorded as noted, no ticket in specs/DEV-593/CONCLUSIONS.md; Patron decides and Rigger alone files. Standing gate semantics at task-pipeline line 112 remain in force. No owner checkbox and no blocked structural.


## Phase 2 step 6 plan challenge

Reviewed `feature/593-spec` at `187f0beadd129bd1a326795272eebfa099495a9c` against the brief closing contract, Q1–Q6 and the ticket text in `recon-DEV-593`. All three size-L axes are present. Finding IDs and severities below use the source notes. Accepted fixes are specified in the brief before routing. Verification is pending.

### Sentry (0 Critical, 3 High, 4 Medium, 2 Low)

| ID | Severity | Disposition and basis |
| --- | --- | --- |
| F1 | High | **Accept, blocking.** `plan.md` Q4 and `tasks.md` T010/T011 need the movie and generation guards and the late-resolve witness for the same movie after reopen. FR-014 and Q4 make stale results an in-scope failure. |
| F2 | High | **Accept, blocking.** `design.md` §6 assumes page Escape precedes native fullscreen exit. `recon-DEV-593` lines 155–162 and 174 show the current exit listener closes the panel, and native delivery cannot be relied on. Keep Escape dismissal, preserve the CC panel and restore Find more focus via the common `fullscreenchange` exit path. Verify with real Chromium and keep all layout receipts. Q2/Q4, FR-011. |
| F3 | High | **Accept, blocking.** T014/T015 need a synchronous movie-scoped single-flight claim, progress on reopen, disabled submit and one refresh at terminal settlement. The rapid-submit witness protects against duplicate quota spend. Q4, FR-023–026. |
| F4 | Medium | **Accept, blocking.** Provider/release strings and reasons in FR-017/019/021 and Design §§2b/5 must display as literal text. Pin the rendering rule and a markup-shaped witness to prevent data entering the HTML tree. |
| F5 | Medium | **Accept, blocking.** FR-018 and T010 require one toggle. Cover separate row body, checkbox, label and native Space activation and require one activation path per action. |
| F6 | Medium | **Accept, blocking.** T011 must implement shrinkable Release wrapping for unbroken tokens. Exercise such a token in the existing per-cell Chromium check. FR-017 and SC-003. |
| F7 | Medium | **Accept, blocking.** T007/T008 must isolate the backdrop interaction from video and player controls, prove playback state/position remain unaffected, and keep all three focus-return paths. FR-011/012. |
| F8 | Low | **Accept, blocking acceptance evidence.** Design §2c must preserve row/header associations and checkbox accessibility in the stacked layout. Retain narrow-size checkbox name and count witnesses for FR-030. |
| F9 | Low | **Covered, noted, no ticket.** T004/T007 intentionally check structure and require the full downstream Chromium evidence for physical dimensions. Q5 and SC-001/002/005 already prohibit substituting jsdom witnesses for the browser proof. |

### Ledger (0 Critical, 0 High, 3 Medium, 4 Low)

| ID | Severity | Disposition and basis |
| --- | --- | --- |
| M1 | Medium | **Accept, non-blocking clarification.** `plan.md` Status, Approach and artifact tree still describe design and ADR as pending. Cite the existing Palette design and ADR 0058 and maintain pending owner Gate 1. Q1/Q2. |
| M2 | Medium | **Accept, blocking.** The removed tab entry point is driven by the three e2e cases and the already-authorized tab suite in `recon-DEV-593` lines 164–175. The final full-suite gate and the must-keep regressions require rebinding. Name the new two-provider e2e separately. Any addition of the three tracked e2e files to Q3 requires a cited Patron ruling. |
| M3 | Medium | **Accept, non-blocking clarification.** ADR 0058 records the rejected document-root portal, BrowserPlayer focus/hotkey coupling and the existing movie-owned submitted-batch boundary. Q2/Q4. |
| L1 | Low | **Noted, no ticket.** Repeated fifteen-screenshot counts agree with the five-by-three ticket acceptance matrix. |
| L2 | Low | **Noted, no ticket.** Plan and tasks already distinguish current note anchors from historical ticket numbering and spell out the evidence, so retaining current note citations presents no in-scope acceptance gap. |
| L3 | Low | **Accept, non-blocking clarification.** Use existing `SubtitlesTab.css` and theme tokens for the dialog under Q3. |
| L4 | Low | **Noted, no ticket.** ADR 0058 records the accepted Q2 architectural decision. Owner Gate 1 remains pending in the spec and T000. |

### Compass (0 Critical, 0 High, 2 Medium, 2 Low)

| ID | Severity | Disposition and basis |
| --- | --- | --- |
| M1 | Medium | **Accept, non-blocking clarification.** Design §3 children are internal to `FindSubtitlesDialog.tsx` per Q3 and FR-032. |
| M2 | Medium | **Accept in part, blocking with Sentry F2.** Preserve the still-open CC panel and Find more focus for page Escape and native fullscreen exit. The application initiates no fullscreen exit for page Escape. The proposed assertion that native fullscreen must remain active conflicts with `recon-DEV-593` lines 155–162 and 174 and has no ticket basis. Prove both paths separately. |
| L1 | Low | **Accept, non-blocking copy alignment.** Design §4 matches §2a and ticket no-tracks wording at `recon-DEV-593` line 40. FR-006. |
| L2 | Low | **Accept, blocking evidence alignment.** Reference Design §2c from T011 and retain the 480×800 receipt, with the Sentry F8 table/label witness. Q1/Q5 and FR-017/030. |

---

## Supplemental Q3 ruling — Ledger M2 e2e rebinding

DEV-593 Q3 SUPPLEMENTAL ACCEPT: Targeted selector and navigation rebinding is authorized in exactly `web/e2e/dev525-subtitle-search.e2e.ts`, `web/e2e/dev552-subtitle-batch.e2e.ts`, and `web/e2e/dev567-api-failure-toast.e2e.ts` so each drives Find more subtitles into the Find subtitles dialog instead of the removed in-tab Subtitle search region, preserving every existing regression assertion; the separate `web/e2e/dev593-find-subtitles-dialog.e2e.ts` is added under the existing Q3 approval for the ticket-required e2e. Basis: (1) `recon-DEV-593` lines 164-175 names the complete affected set and supporting paths/lines — the three e2e specs above plus `subtitlesTab.test.tsx`, already authorized under Q3. (2) This is the deliberate §2.3 item 6 ruling for tracked test files outside the original Q3 envelope; it preserves ticket behaviour, with Must keep working at ticket lines 91-104 and the e2e acceptance at lines 136-140 requiring DEV-552/DEV-553 regressions and the two-provider dialog flow to keep passing. (3) Q5 preservation and the green full suite require the rebinding with no assertion dropped, and no production file, dependency, API shape, schema, or LocalPlay change follows. No owner checkbox and no blocked structural.

### Fix closure and Spec Kit read-back

- Fix round 1 updated the spec, plan, tasks, subtitle UI checklist, Palette design and ADR 0058. Fix round 2 made the native fullscreen interaction start with a real Escape press in the plan, tasks and quickstart and added the Structure Decision citation. The ADR records the exact trigger. The browser interaction receipt is additional to all fifteen layout screenshots. The page-keydown and windowed partial-failure Escape witnesses remain distinct.
- Ledger M2 is resolved in FR-032, the plan envelope and T001/T019/T020 under the supplemental Q3 ruling. Patron recorded the ruling in `5f19d296b30b5b081035c1e5f7570c41449e97f1`. The three existing e2e specs keep their assertions and get targeted entry-point rebinding. The new deterministic two-provider e2e stands separately.
- Read-only `/speckit-analyze` completed after the final fixes. `check-prerequisites.ps1 -Json -RequireTasks -IncludeTasks` resolved the feature and private paths with `PYTHONUTF8=1`. There are 33 FRs, 10 SCs and 21 ordered tasks, with full requirement coverage, no unmapped tasks, no open ambiguity or duplication findings, and no constitution conflicts. The browser evidence remains assigned downstream of integration. The tracked diff and pending files are confined to the planning package and ADR.
- Canonical and private `plan.md` match at SHA-256 `AF68E36DD5EA0BCDDD17703CEA458EBB6E7C725E1B0ABE2B702903CBAAF0AE33`. Canonical and private `tasks.md` match at `B496E3F5242FBEDA8823C2430BB9619600CC55475C40C25FBEF4A24AA5C1A080`.

| Coverage | Task or evidence |
| --- | --- |
| FR-001–008 | T004–T006 |
| FR-009–013 | T007–T009 and Chromium downstream |
| FR-014–021 | T010–T013 |
| FR-022–027 | T014–T016 |
| FR-028–029 | T002–T003, T013 and T016 |
| FR-030 | T010, T018 and Chromium downstream |
| FR-031–033 | T000, T001, T011, T017 and T019 |
| SC-001–005, SC-007 | Chromium downstream receipts and layout measurements |
| SC-006, SC-008 | T018 and T019 |
| SC-009–010 | T002–T003, T013, T016, T020 and downstream web gates |

**PLAN FROZEN.** All 20 findings dispositioned and above-bar fixes verified in the planning package. Fifteen accepted, one accepted in part, four noted with no ticket. Ready for Patron `gate1: provisional`. Owner Gate 1 remains pending at T000.

---

## Phase 2 step 7 — gate1: provisional (Patron)

DEV-593 gate1: provisional — recorded 2026-12-08.

- Basis: `/speckit-analyze` clean after plan-challenge fixes (33 FRs, 10 SCs, 21 tasks, full coverage, no constitution conflicts) and all 20 plan-challenge findings dispositioned (15 accepted, 1 accepted in part, 4 noted, no ticket) with above-bar fixes verified in the frozen package, per the Fix closure and Spec Kit read-back above.
- Basis: `specs/DEV-593/checklists/requirements.md` User-Visible Outcome items are ticked, and `spec.md` names no owner question — no ticket contradiction and no constitution departure in Q1–Q6 or the supplemental Q3 ruling, so no `blocked: structural` escalation applies.
- Effect: `spec.md` Status line is `gate1: provisional`; owner Gate 1 remains pending at T000 until the user merges the DEV-593 spec PR. Rigger may open the DEV-593: spec PR and set YouTrack State to Gate 1.

---

## T000 owner Gate 1 merge receipt

[Spec PR #588](https://github.com/lamuniercosta/LamuFlix/pull/588) (`DEV-593: spec`) was verified as `MERGED` into `main` from `feature/593-spec` by Lamunier Costa (`lamuniercosta`) at `2026-12-08T10:47:26Z`. The merge commit is `d3360cf4ab0cc1d3f99ba9f5b7c4f8612afb9de2`, also the Build pickup HEAD. Source: `recon-DEV-593:28–33`. The owner merge completes Gate 1.

## T001 pickup receipt

Read-only comparison of the brief, spec, plan and tasks with the pickup evidence at `d3360cf4ab0cc1d3f99ba9f5b7c4f8612afb9de2` found no drift that changes the approved scope or task order.

- The six playback files are present: `BrowserPlayer.tsx`, `SubtitlePanel.tsx`, `SubtitlesTab.tsx`, `SubtitlesTab.css`, `useSubtitleAcquisition.ts` and `subtitleAcquisition.ts`. The existing acquisition hook and helpers remain the implementation seams. The existing language, search, track content, download and sidecar routes are available through the generated contract in `web/src/api/types.ts`. Source: `recon-DEV-593:37–39`.
- The existing `subtitlesTab.test.tsx` and `BrowserPlayer.test.tsx` suites are present. Under `web/e2e/`, `dev525-subtitle-search.e2e.ts`, `dev552-subtitle-batch.e2e.ts` and `dev567-api-failure-toast.e2e.ts` drive the current in-tab `Subtitle search` region. Their locator and test patterns support the T019 rebinding and the separate new e2e spec. Runner configuration, API shape, generated artifacts, database, dependencies, `Features:LocalPlay` and backend tests are outside the approved edit scope. Source: `recon-DEV-593:14–23,35–43`.

T002+ is ready to begin.

---

## Supplemental Q3 ruling — FR-010 release year wiring (MovieDetailsView.tsx)

DEV-593 Q3 SUPPLEMENTAL ACCEPT (option 1): The Q3 envelope is amended to add exactly one wiring line in `web/src/features/movie-details/MovieDetailsView.tsx` — pass the release year already in scope to the existing `BrowserPlayer` call (e.g. `year={metadata?.releaseYear ?? null}` at the `BrowserPlayer` JSX, currently lines 394–400). No other edit to that file is authorized; any further change there returns to Patron.

- Basis: `spec.md:216` FR-010 MUST render `Find subtitles — <title> (<year>)`; keeping the envelope strict and omitting the year (option 2) would breach FR-010, so it is rejected.
- Basis: This is the deliberate §2.3 item 6 ruling for one tracked file outside the Q3 envelope (`CONCLUSIONS.md:39`, `brief.md:29`); verified at HEAD `7d81631c` that `BrowserPlayer` already accepts/forwards optional `year` in-envelope (`BrowserPlayer.tsx:81,674`) and `metadata.releaseYear` is in scope in `MovieDetailsView.tsx:157,61`.
- Basis: No new dependency, API shape, schema, `Features:LocalPlay`, secret, or `Process.Start` change follows. No owner checkbox and no blocked structural.

---

## Supplemental Q3 ruling — third selectable subtitle candidate (dev552 batch)

DEV-593 Q3 SUPPLEMENTAL ACCEPT (option 1): The Q3 envelope is extended to add exactly one third selectable `Movie` candidate to `SUBTITLE_PROVIDER_FIXTURE.additionalCandidates` in `web/e2e/fixtures.mjs` (unique fileId, release, cue text and SRT distinct from 910525/910527, same movie and language), plus the minimal fixture-derived selection update in `web/e2e/dev552-subtitle-batch.e2e.ts` to tick the two selectable additional candidates instead of the installed primary candidate and to reflect the resulting English group count. Option 2 (relaxing the two-row assertion) is rejected. No other file or change is authorized by this ruling; any further change returns to Patron.

- Basis: In the full `npm run e2e` stack `dev525` installs `Big Buck Bunny 2008 1080p DEV525-FIXTURE` (910525) on Big Buck Bunny, so FR-019 (`spec.md:225`) renders that row `On this movie` with a disabled tick; `fixtures.mjs:266-284` offers only that candidate plus one additional candidate (910527), leaving one tickable row for `dev552` (`tasks.md:236`), while `stub.mjs:852-866` maps every additional candidate to the same movie/language as a `Movie` row.
- Basis: `tasks.md:226` (T019) and the supplemental Q3 ruling above (`CONCLUSIONS.md:124`) require preserving every existing behavioural assertion; relaxing `dev552` to one row would breach both, whereas option 1 keeps its two ticked rows, `Download 2`, two 201 downloads, two distinct new tracks and first-success behaviour (`dev552-subtitle-batch.e2e.ts:158-221`) intact.
- Basis: This is the deliberate §2.3 item 6 ruling for tracked test/fixture files outside the original Q3 envelope (`CONCLUSIONS.md:39`, `brief.md:29`); no production file, dependency, API shape, schema, `Features:LocalPlay`, secret or `Process.Start` change follows. No owner checkbox and no blocked structural.

---

## Owner rulings — stale DEV-553 assertions and DEV-590 property flake (Cog, HEAD f7941033)

Recorded from the `DEV-593` note line 44 (unparked owner rulings) for the Gauge Phase 3 step 5 rerun.

### Ruling 1 — the 2 subtitleSelector.test.tsx reds are stale, not pre-existing

The 2 reds in `web/src/features/playback/subtitleSelector.test.tsx` are NOT pre-existing (d3360cf4 passes 34/34); they are stale DEV-553 assertions broken on purpose by DEV-593. `data-model.md:17` and `spec.md:54` (FR-004) call for full language names on the installed-track group headings — the same names the popup's groups use — and `spec.md:26` / FR-006 calls for the no-tracks state to say the movie has no subtitles yet with the same **Find more subtitles** button. The owner extends the Q3 envelope to `web/src/features/playback/subtitleSelector.test.tsx`: Cog updates only those 2 tests (`shows honest empty copy for a successful empty result` now expects `SUBTITLE_NO_TRACKS_COPY` plus the Find more button with no radiogroup; `groups by the wire language in first-appearance order and keeps incoming order inside each group` now expects `['Portuguese (BR)', 'English']` headings with unchanged DEV-553 order and ids). No production code change and no other test edits. No owner checkbox and no blocked structural.

### Ruling 2 — the property-tests red is a pre-existing DEV-590 flake, waived for DEV-593

The `OutsideLibraryRankingPropertyTests.Partition_MixedCollectionsAndDeferrals_PreserveInvariants` property-tests failure is a pre-existing DEV-590 flake on main (about 1 in 10, e.g. falsifiable after 90 tests, replay `(10801991518706842884,61442809510242809,90)`); DEV-593 changes no `.cs` files. The owner waives it for DEV-593 gates; it is tracked as a separate follow-up ticket. No owner checkbox and no blocked structural.

---

## Owner rulings — Escape root cause, real-Escape receipt, CSS envelope, portal fullscreen rule (Cog, HEAD 5d3dec2d)

Recorded from the `DEV-593` note line 101 (unparked, 2026-12-09, HEAD 5d3dec2d) for the Gauge Phase 5 rerun.

### Ruling 1 — Escape root cause and owner-authorized fix 9b1d812e

The root cause of the 3 Escape blocks is the `fullscreenchange` listener in `BrowserPlayer.tsx` re-subscribing on every render, so it was removed mid-dispatch and never ran; `3050ca87` did not fix it. The owner authorizes fix `9b1d812e`, which subscribes once and calls the handler through a ref, plus a new FR-011 e2e test in `web/e2e/dev593-find-subtitles-dialog.e2e.ts` (exits fullscreen with the popup open, not yet run by a gate). No owner checkbox and no blocked structural.

### Ruling 2 — owner real-Escape receipt for tasks.md:248 and the Q6 Escape bar

The owner ran the `tasks.md:248` check by hand in a real browser on `9b1d812e`: ONE real Escape exited native fullscreen AND dismissed `FindSubtitlesDialog`, the CC panel retained, focus on Find more subtitles, playback uninterrupted. That is the owner's real-Escape receipt for `tasks.md:248` and the Q6 Escape bar: `DEV-593-23-owner-escape-before.png` and `DEV-593-24-owner-escape-after.png` in `C:/Users/lamun/AppData/Local/Temp/screens-DEV-593/`. No seat recaptures it. No owner checkbox and no blocked structural.

### Ruling 3 — extended Q3 envelope for web/src/features/playback/BrowserPlayer.css

The owner extends the Q3 envelope to `web/src/features/playback/BrowserPlayer.css` for two owner-found DEV-592 menu bugs: `86426ae0` (`line-height: normal`, rows collapsed under media-controller) and `5d3dec2d` (menu focus ring clipped by the global focus rule); receipt `DEV-593-25-owner-settings-menu.png`. This is the deliberate §2.3 item 6 ruling for that tracked file outside the original Q3 envelope (`CONCLUSIONS.md:39`); no other file is authorized by this ruling. No owner checkbox and no blocked structural.

### Ruling 4 — Test URLs portal fullscreen rule

Never press a player's fullscreen button inside the Test URLs portal: it puts the whole Maestri window in fullscreen and portal Escape cannot exit it. Fullscreen proof comes from Playwright e2e only. Resume Phase 5 at step 1 (push the 3 local commits), then step 2 gates on the new HEAD, then step 3 signoff. No owner checkbox and no blocked structural.

---

## Phase 5 step 3 Patron rulings — Q6 layout cap and SC-007 evidence (HEAD 7e910a8c)

### Ruling 1 — Q6 layout cap owner PR checkbox recommendation

DEV-593 PHASE 5 Q6 CAP RULING: Escalate the four unresolved layout findings at the Q6 two-round cap (`DEV-593-26..40`, `DEV-593-41..55`) to the owner on the delivery PR without declaring closure, with **Patron recommendation: authorize one targeted Cog + Gauge layout remediation round** (reject accepting the current layout).

- Basis: `receipt-q6.json` at `7e910a8c` verifies four concrete acceptance and usability breaches — `1366x768` renders 4 full rows settled / 3 ticked (`receipt-q6.json:394-395,543-544`) vs `SC-002` / `brief.md:48` (>= 6 rows); `1024x768` ticked scrolls title and Close above the dialog (`title.top 296 < dlg.top 427`, `close.top 286 < dlg.top 427`, `fullyVisibleRows: 0`, `receipt-q6.json:760-846`) vs `FR-010`/`FR-011`; `480x800` ticked leaves 0 visible stacked rows (`dlg.h 220`, `bar` + `footer` covering `673..779`, `fullyVisibleRows: 0`, `receipt-q6.json:1062-1150`) vs `FR-009`/`FR-018`; and `1920x1080` fullscreen ticked clips partial rows at the Download bar/footer (`rowsOverlappingBar: 2`, `rowsOverlappingFooter: 3`, `receipt-q6.json:1451-1452`).
- Basis: `CONCLUSIONS.md:78` and `brief.md:54` (Q6) require unresolved above-bar findings at the two-round cap to go to the owner on the PR without declaring closure, and charter §2.3(a) forbids Patron from waiving ticket Acceptance criteria (`SC-002`, `FR-009`–`FR-011`, `FR-018`).
- Basis: Hiding the dialog header/Close control and leaving 0 visible rows at `1024x768` and `480x800` is broken narrow/tablet selection UX fixable inside the existing Q3 CSS/dialog envelope (`SubtitlesTab.css` / `FindSubtitlesDialog.tsx`) without contract or architectural risk.

### Ruling 2 — SC-007 live-library evidence (`blocked: structural`)

DEV-593 PHASE 5 SC-007 RULING (`blocked: structural` on the delivery PR): **Do not require a real-library recapture on the current local stack; recommend an evidence-substitution owner PR checkbox** accepting the combined live-stack, deterministic e2e/seeded, and owner Escape receipts.

- Basis: On `http://localhost:3000`, `import/library` provides only 1 real movie (`id 1 Big Buck Bunny`, `DEV-593:136,142`); both enabled providers answered (`2 providers answered`, `receipt-q6.json:144`), but live upstream `SubDL` returns 0 candidates for `Big Buck Bunny` (`DEV-593:142-143`), live search returns `null` quota so `FR-022` / `1baf4871` (`DEV-593:60`) omits unknown spend, and `Big Buck Bunny` has no active dialogue cue at `t ≈ 10.7–14.9s` (`receipt-q6.json:315-318,617-620,919-922,1221-1224,1523-1526`) — demanding another capture on the same stack cannot satisfy literal `SC-007` and would re-park the ticket.
- Basis: Every underlying behavior is proven at `7e910a8c` by `web/e2e/dev593-find-subtitles-dialog.e2e.ts` (`49/49 PASS`, `DEV-593:141`) and attached seeded receipts `DEV-593-2..16` (`DEV-593:86,88`) (two providers with rows from both, visible metered quota spend, `Download 2`, active track with on-screen captions), combined with real-stack `DEV-593-41..55` (live two-provider query, `en` + `pt-BR` groups, live `Download 2` activation across 5 modes) and the retained owner native-Escape receipt `DEV-593-23..24` (`CONCLUSIONS.md:219`).
- Basis: Under charter §2.3(a), substituting combined live-stack + deterministic e2e/seeded evidence for `SC-007` (`spec.md:260`, `brief.md:42-46`, ticket Acceptance `CONCLUSIONS.md:65`) modifies ticket Acceptance criteria and requires owner sign-off on the PR before merge.

### Recommended owner PR checkboxes (for delivery PR body)

- [ ] **Owner decision — Q6 layout cap (`SC-002`, `FR-009`–`FR-011`, `FR-018`) — Patron recommends Option A**:
  - [ ] **Option A (Recommended by Patron)**: Authorize one targeted Cog + Gauge layout remediation round in `SubtitlesTab.css` / `FindSubtitlesDialog.tsx` to fix the 4 remaining layout defects in `receipt-q6.json` (`1366x768` >= 6 full first-screen rows vs 4; `1024x768` ticked keep title/Close and rows visible; `480x800` narrow fill with visible stacked rows vs 0; `1920x1080` fullscreen ticked stop partial row clipping at Download bar) and recapture the 15 layout PNGs.
  - [ ] **Option B**: Waive the 4 remaining Q6 layout defects at HEAD `7e910a8c` (`DEV-593-41..55`) and accept the current layout as-is.
- [ ] **Owner decision — `blocked: structural` — SC-007 real-library evidence substitution (§2.3(a), `SC-007`) — Patron recommends Option A**:
  - [ ] **Option A (Recommended by Patron)**: Accept combined SC-007 evidence in place of single-movie live SubDL rows, live search quota spend, and `0:11` cue — live real-stack 15-shot receipts (`DEV-593-41..55` on Big Buck Bunny, or post-fix recaptures if Checkbox 1 Option A is chosen, where both OpenSubtitles and SubDL answered) + deterministic two-provider/quota-spend/on-screen-caption proof in `web/e2e/dev593-find-subtitles-dialog.e2e.ts` (`49/49 PASS`) and attached seeded Chromium receipts (`DEV-593-2..16`) + owner native-Escape receipt (`DEV-593-23..24`).
  - [ ] **Option B**: Require strict real-library SC-007 recapture after importing a real library movie on `http://localhost:3000` with live candidates from >= 2 providers, non-null metered search quota, and timed dialogue captions.

---

## Phase 5 step 3 Patron rulings — Q6 r2 post-round viewport cap and `run-e2e-smoke.ps1` gate (HEAD 926dec8b)

### Ruling 1 — Q6 r2 remaining viewport defects (`blocked: structural` / Q6 cap on PR #594)

DEV-593 PHASE 5 Q6 R2 CAP RULING (`blocked: structural` / Q6 cap on PR #594): Escalate the 3 remaining non-fullscreen viewport defects at implementation HEAD `926dec8b` (`DEV-593-59..60`, `DEV-593-63`, `DEV-593-66`) to the owner via an unticked PR #594 checkbox without declaring closure; **Patron recommends Option A — accept the `926dec8b` layout and waive the 3 remaining inline short-player viewport shortfalls for DEV-593** (`SC-007` remains closed by the owner's prior PR #594 Option A approval, `DEV-593:148,162`).

- Basis: `receipt-q6-r2.json` (`926dec8b`, `DEV-593-56..70`) resolves fullscreen clipping (`1920x1080` fullscreen ticked: `14` full rows, `results.bottom 903 = bar.top 903`, `:1499,:1509`), retains `1024x768` ticked title/Close (`title.top 439 >= dlg.top 416`, `:807,:827`), passes Release wrap and single-line `OpenSubtitles` (`releaseBadCount: 0`, `osWrappedCount: 0`), and completes `Download 2` + track activation across all 5 modes (`DEV-593:160`), leaving 3 inline non-fullscreen defects: `1366x768` shows `5` full + `1` partial row settled (`28/41px`, 13px short) and `4` full + `1` partial ticked (`:410-427,:569-586`, PNGs 59–60) vs `SC-002` (`>= 6`, `spec.md:255`); `1024x768` ticked (`dlg.h 287`) leaves `14px` between `results.top` (`570`) and `bar.top` (`584`) while `.find-subtitles-results` `min-height: 8rem` (`128px`, `570..698`) obscures rows behind `bar`/`footer` (`584..690`, `:806,:848-870`, PNG 63); and `480x800` ticked (`dlg.h 220`) has `273px` of chrome (`header 41 + controls 100 + bar 53 + footer 53 + padding 26`), leaving `0` readable stacked rows (`fullyVisibleRows: 0`) and clipping `footer` (`735..788` vs `dlg.bottom 748`, `:1126-1215`, PNG 66).
- Basis: Under `CONCLUSIONS.md:78` (Q6 closing contract) and charter §2.3(a), the owner-authorized 1-round Q6 extension (`DEV-593:148-150`) is exhausted at `926dec8b`, and Patron cannot unilaterally waive ticket Acceptance criteria (`SC-002`, `FR-009`, `FR-018`) or close an owner gate; unresolved above-bar items return to the owner on PR #594.
- Basis: ADR 0058 and `FR-009` (`spec.md:215`) constrain `FindSubtitlesDialog` inside the inline `16:9` `.browser-player` box (`max-height: 85%–92%` of player height) for fullscreen ownership, so primary movie-watching modes (`1920x1080` desktop `11–12` full rows; `1920x1080` fullscreen `14–15` full rows) are clean while non-fullscreen `480x800` (`~240px` tall 16:9 box) and `1024x768` (`~312px` tall inline box) physically cannot fit fixed header, Add-language controls, visible rows, Download bar, and Provider footer simultaneously without departing from `FR-009`'s inline height model.

### Ruling 2 — `scripts/run-e2e-smoke.ps1` exit 1 at `926dec8b`

DEV-593 PHASE 5 E2E-SMOKE GATE RULING: Do not waive `scripts/run-e2e-smoke.ps1` exit 1 and authorize no Cog code edit for `DEV-454`; require one clean Gauge rerun of `scripts/run-e2e-smoke.ps1` (with local Compose/port contention stopped) to record `exit 0 PASS` before Phase 5 step 6 merge-bar signoff (`DEV-454` transient timeout: `noted, no ticket`).

- Basis: `task-pipeline:149` and `AGENTS.md` bar waiving or folding a gate script `exit 1` into PASS (`Exit 1 and Could not run never meet the bar`); `scripts/run-e2e-smoke.ps1` must record `exit 0` (alongside green PR #594 CI checks, `task-pipeline:152`) before Keel posts merge-bar signoff.
- Basis: `scripts/run-e2e-smoke.ps1:54` runs `npm run e2e` in `web/`; on the same implementation HEAD `926dec8b` (a 15-line `SubtitlesTab.css`-only diff from `7e910a8c`, where `run-e2e-smoke.ps1` exited `0` `49/49`, `DEV-593:141,152`), `npm run e2e` exited `0 PASS (49/49)` and `DEV-593` `SMOKE-003` + `FR-011` passed in both runs (`DEV-593:156`), establishing that the `DEV-454` `SMOKE-001`/`SMOKE-003` `startPlayback isPaused` 120s timeout (`47/49`) is a transient parallel-load timeout (`DEV-593:150`), not a `DEV-593` regression.
- Basis: Under Q6 (`CONCLUSIONS.md:78`) and charter follow-up rules, an isolated 1-of-2 parallel-load timeout in `DEV-454` that passed `49/49` on the same HEAD is neither confirmed broken behaviour nor a Critical/High finding (`noted, no ticket`), and `DEV-454` playback-startup tests lie outside the frozen Q3 envelope (`CONCLUSIONS.md:39,124`).

### Recommended unticked owner PR #594 checkbox

- [ ] **Owner decision — `blocked: structural` / Q6 r2 post-round viewport cap (`SC-002`, `FR-009`, `FR-018` at `926dec8b`) — Patron recommends Option A**:
  - [ ] **Option A (Recommended by Patron)**: Accept the `926dec8b` layout (`DEV-593-56..70`, where `1920x1080` desktop and `1920x1080` fullscreen pass cleanly, `1024x768` retains title/Close, and `Download 2` + track activation work across all 5 modes) and waive the 3 remaining non-fullscreen inline-player viewport shortfalls for DEV-593 (`1366x768` showing 5 full + 1 partial row settled / 4 full + 1 partial ticked in PNGs 59–60 vs `SC-002` >= 6; `1024x768` ticked obscuring rows behind the Download bar/footer in PNG 63 inside the 287px-tall inline 16:9 dialog; `480x800` ticked showing 0 readable stacked rows and a 40px-clipped footer in PNG 66 inside the 220px-tall portrait inline 16:9 dialog), then finish merge-bar verification via a clean `run-e2e-smoke.ps1` exit-0 rerun and green PR #594 CI checks.
  - [ ] **Option B**: Authorize one additional Cog + Gauge layout round (`SubtitlesTab.css` / `FindSubtitlesDialog.tsx`) explicitly permitting compact/short non-fullscreen inline players (`1366x768`, `1024x768`, `480x800`) to use full-dialog scrolling, compact chrome, or viewport-safe height beyond `FR-009`'s inline 85% player-height cap so `1366x768` renders >= 6 full rows and `1024x768` / `480x800` ticked render unclipped rows and footer, followed by 15-shot recapture and full web/e2e gates.


