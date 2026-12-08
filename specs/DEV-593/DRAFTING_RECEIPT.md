# DEV-593 drafting receipt (Quill)

**Date**: 2026-12-08
**Worktree**: `F:/Dev/LamuFlix.worktrees/feature-593-spec`
**Branch**: `feature/593-spec` (verified with `git branch --show-current`)
**HEAD**: `187f0beadd129bd1a326795272eebfa099495a9c` (verified with `git rev-parse HEAD`; no commits made)
**PYTHONUTF8**: 1

## Commands run

- `/speckit-specify` — wrote `specs/DEV-593/spec.md` and the quality checklist `specs/DEV-593/checklists/requirements.md`. `.specify/feature.json` already resolved to `specs/DEV-593`; no branch or feature-directory creation was performed.
- `/speckit-clarify` — non-interactive in one-ask Conductor run. Ambiguity scan found no question worth asking: Q1–Q6 in `brief.md` / `CONCLUSIONS.md` close UI classification, the ADR, the web file boundary with the deliberate §2.3 item 6 ruling, the search and batch lifecycle, the build and evidence order, and the closing contract. Recorded under `spec.md` → `## Clarifications` → `### Session 2026-12-08`. No `[NEEDS CLARIFICATION]` markers were written.
- `/speckit-plan` — wrote `specs/DEV-593/plan.md`, `research.md`, `data-model.md`, `quickstart.md`. `setup-plan.ps1 -Json` resolved `IMPL_PLAN` to the private ticket directory; the canonical worktree copy is authoritative and mirrored byte-identically.
- `/speckit-tasks` — wrote `specs/DEV-593/tasks.md` (mirrored byte-identically to the private ticket directory).
- `/speckit-checklist` — wrote `specs/DEV-593/checklists/subtitle-ui.md` (CHK001–CHK044, requirements-quality items only).
- Supporting: this receipt.
- **Not run**: `/speckit-analyze` (Keel-owned — Quill applies fix lists only); the `before_specify` hook `grill-with-docs` (already closed at the brief HEAD); `after_tasks` hook `speckit-analyze` (same ownership reason).

## Sources used (decisions vs facts)

- Decisions: `brief.md` Patron answers Q1–Q6 and Frozen scope / File envelope / Test and task order / Chromium receipts and gates / Review closing contract; `CONCLUSIONS.md` Q1–Q6.
- Facts: Maestri notes `DEV-593` (intake, recon, baseline at lines 1–19) and `recon-DEV-593` (existing UI flow and symbols `:19–21`, in-scope envelope `:22`, §2.3 check `:23`, verbatim ticket Scope `:28–104` and Acceptance `:109–140`, Web gates at `:140`); `specs/PRODUCT.md`; `.specify/memory/constitution.md` cited only in `plan.md`. Anchors are current note lines after the Wisp restore; the ticket-internal numbers printed in the note headings (`ticket lines 32-111`, `ticket lines 113-147`) are historical.
- Quill owns: `spec.md`, `plan.md`, `tasks.md`, `research.md`, `data-model.md`, `quickstart.md`, `checklists/requirements.md`, `checklists/subtitle-ui.md`, this receipt.
- Not edited (other owners): `brief.md`, `CONCLUSIONS.md` (Keel/Patron); `design.md` (Palette, Phase 2 step 4); the numbered ADR (Keel, Phase 2 step 5); the `ui:` tag on DEV-593 (Rigger).
- `ASSUMPTIONS.md` is not created: `brief.md` records zero assumptions and Q6 confirms the grill closed with no assumed decisions.

## Decisions not invented

- No `contracts/` directory: the feature exposes no new or changed interface (FR-031). Stated in `plan.md` rather than filled with a placeholder contract.
- No agent-context marker update in `AGENTS.md` / `CLAUDE.md`: both are tracked files outside the Q3 envelope, and `brief.md` requires a fresh Patron ruling for any tracked edit outside it.
- `README.md` and any CHANGELOG: not named by the ticket, not touched.
- E2e file name: left to the existing `web/e2e/` conventions at pickup (T001); no path is invented in the draft beyond the folder the conventions already use.
- Seat ownership for the fifteen Chromium receipts is left to the Conductor; no seat name is invented.

## needs decision

- none

## Fix round 1 (Keel, Phase 2 step 3.3) — applied

- Item 1: dangling `recon-DEV-593` citations repaired in `spec.md`, `plan.md`, `tasks.md`, `research.md`, `data-model.md`, `checklists/requirements.md`, `checklists/subtitle-ui.md` and this receipt, using current note anchors (playback evidence `:18–23`; Scope `:28–104`; Must keep working `:91–104`; Acceptance `:109–140`, Web gates `:140`) with the ticket-internal numbering labelled historical. `research.md`'s backend-route line no longer cites a note line the restored note does not carry; it cites the worktree file and is re-verified at pickup T001. `CONCLUSIONS.md` (historical grill transcript) and `brief.md` (Keel) were not edited.
- Item 2: `plan.md` and `tasks.md` make T004–T009 executable in Q5 order — T004 split into Group A (tab content, made pass by T005) and Group B (panel structure and player wiring, made pass by T006), so T005 no longer claims to make all of T004 pass; T007–T009 prove shell structure, dismissal, focus and hotkey arbitration at shell level and defer the real search-checkbox Space assertion to T010–T013; browser layout/visibility proofs are distinguished from DOM-level unit witnesses in both files, with the Chromium and integrated interaction coverage preserved in full.
- Item 3: Q4 lifecycle clarified in `plan.md` and in T014/T015 — dialog search closes independently, submitted movie-scoped batch state and progress outlive dismissal and are reusable on reopen, and the existing player / acquisition-hook boundary is named as the lifetime boundary; existing T014 cases preserved and no UI moved out of the new dialog. `checklists/subtitle-ui.md` CHK012, CHK021 and CHK022 updated. Phase 7 retains the Escape proof against a still-open dialog (partial failure) alongside the separate all-success auto-close proof.
- Item 4: routed to Palette, who owns `specs/DEV-593/design.md`. Quill did not edit `design.md`.

## Fix round 2 (Keel, Phase 2 step 3.3, after independent re-read) — applied

- Item 1: the staged test contradiction is resolved in `plan.md` and `tasks.md`. T002–T003 keep the pickup baseline green before extraction and now record, for each pinned case whose entry point moves out of the tab, its new entry point and the slice that rebinds it (search, groups, provider line, quota and read-only in T010–T013; download, batch, refresh, activation and failure in T014–T016). T006 and T009 now require only the applicable interaction tests to stay green, and all restored cases must be green by T016 with the full suite at T020; no case is dropped or weakened. T004 Group A is limited to installed-tab content and the close/tabs controls already present, with the cross-surface language-name assertion rebound to T010–T013. The artificial "Group B MUST remain failing" mandate and the requirement to write the deferral as a code comment are removed. Interim hotkey isolation now uses the shell's existing close button or another already-required control, and T008 no longer adds a test-only control. T018 no longer suggests Escape is the only dismissal method; Escape is the method exercised in that proof, with the close button and outside click still covered by T007.
- Item 2: `spec.md` US2 scenario 4 now states that Space toggles its focused checkbox and does not pause, and that arrow keys do not seek and toggle nothing. The results narrative, FR-019, FR-021 and `checklists/subtitle-ui.md` CHK021/CHK022 now distinguish installed track labels and per-result Provider cells from provider summaries, the required in-row quota reset from quota totals restricted to the footer line, Details and the spend line, and the read-only reason above the table from quota or provider summaries. SC-004 and the explicit row and track requirements are intact. T015 states that only the batch UI is implemented in the dialog and that the already-approved lifetime and operation belong to the existing movie-scoped player / acquisition-hook boundary.
- Item 3: `research.md` no longer carries the fine-grained source, route and generated-shape inventory that the restored note does not establish. It now records only what `recon-DEV-593:19–23` establishes, and states that the exact existing routes and generated contract shapes are checked at T001 against the existing code; no added API facts. `plan.md` Phase B pickup and `tasks.md` T001 were aligned to the same rule.

## Notes

- The `before_specify` hook (`grill-with-docs`) was already satisfied by the closed grill artifacts at the intake HEAD; it was not re-run.
- Private mirrors: `C:\Users\lamun\AppData\Local\LamuFlix\artifacts\LamuFlix\DEV-593\plan.md` and `...\tasks.md`. Canonical copies are `specs/DEV-593/plan.md` and `specs/DEV-593/tasks.md`.
- Palette `design.md` (Phase 2 step 4) and the Keel ADR (step 5) precede plan challenge at step 6; this draft is written before them and is subject to that challenge.
- Gate 1 remains pending until the owner merges the Spec Kit PR; the Spec Kit PR stays `specs/**` only.
- No structural owner checkbox.
- No commits, no production edits, no gate runs.

## Files written / updated

- `specs/DEV-593/spec.md`
- `specs/DEV-593/plan.md` (+ private mirror)
- `specs/DEV-593/tasks.md` (+ private mirror)
- `specs/DEV-593/research.md`
- `specs/DEV-593/data-model.md`
- `specs/DEV-593/quickstart.md`
- `specs/DEV-593/checklists/requirements.md`
- `specs/DEV-593/checklists/subtitle-ui.md`
- `specs/DEV-593/DRAFTING_RECEIPT.md`

## Final matching hashes (canonical = private)

- plan.md: `792BD4827569A4B460449D2C76DCAB0D2B3A56BF3B0B209DED709DD57512245B`
- tasks.md: `510A2D32F42A3EF641955CB0441011FA233A863BBBB9D376E0F7DC415E250AF0`

---

## Plan challenge fix round 1 (Phase 2 step 6)

Applied Keel's numbered fix list from the brief's "Plan challenge decisions" and `CONCLUSIONS.md` Phase 2 step 6 table. No `needs decision:` items arose. FR and SC IDs, task numbering and order, and the pending owner Gate 1 are unchanged. No production edits, commits or PR changes.

- Item 1 (Ledger M1): `plan.md` Status, Phase A, Artifacts, Documentation tree, Principle I row and documentation-rules row now cite the completed Palette `design.md` and `docs/adr/0058-in-player-find-subtitles-dialog.md`. The Spec Kit PR boundary stays `specs/**` only and Gate 1 stays pending.
- Item 2 (Sentry F2/F7, Compass M2): `spec.md` FR-011, US2 scenario 3 and SC-007; `plan.md` Constraints, Approach and Verification items 3 and 7; `tasks.md` T007, T008, T018 and downstream checkpoint 2; checklist CHK009/CHK009a/CHK009b/CHK040. Page Escape closes only the dialog and never requests a fullscreen exit; native Chromium exit with the popup open runs the same common dismiss path once with the CC panel retained, Find more focused after exit and uninterrupted playback; backdrop consumes its dismissing pointer interaction; all fifteen layout screenshots kept plus the real Chromium native-fullscreen-exit interaction receipt; the windowed T018 partial-failure Escape proof stays distinct from the all-success close.
- Item 3 (Sentry F1/F4/F5/F6/F8, Compass L2): `spec.md` FR-014, FR-017, FR-018, FR-019; `plan.md` Approach and Verification item 4; `tasks.md` T010, T011, T012, T013; checklist CHK015a/CHK019/CHK019a/CHK020/CHK020a. Movie plus per-opening generation guard with late same-movie and new-movie witnesses; provider and release text rendered as literal text with a markup-shaped witness including batch reasons; one native toggle per action for row body, checkbox, label and Space; narrow stacked rows with table/header associations; shrinkable Release wrapping via `overflow-wrap: anywhere` and `min-width: 0`; unbroken-token proof in T018 and the browser receipts; styling from `SubtitlesTab.css` and existing theme tokens (Ledger L3).
- Item 4 (Sentry F3): `spec.md` FR-023, FR-024, FR-026; `plan.md` Constraints, Approach and Verification item 5; `tasks.md` T014, T015; checklist CHK029/CHK029a. Synchronous movie-scoped single-flight claim before any async work, submit disabled while running, progress on reopen, one refresh after terminal settle of the snapshot with the first displayed success activated, and rapid double submit plus dismiss/reopen proven to send one batch with one refresh.
- Item 5 (Ledger M2): `spec.md` FR-032 and Out of scope; `plan.md` Constraints, Scale/Scope, Phase B pickup, Authorized project files, Source Code tree and Verification item 6; `tasks.md` Conventions, T001, T019, T020 and Notes; checklist CHK038. T001 reconfirms exactly the three old e2e paths at pickup; T019 rebinds them to CC then Find more while preserving every existing behavioural assertion and adds `web/e2e/dev593-find-subtitles-dialog.e2e.ts` as a separate deterministic test; T020 runs the rebound and new tests in the full web suite and checks the existing e2e TypeScript project; the runner configuration stays outside the envelope.

## Final matching hashes after fix round 1 (canonical = private)

- plan.md: `7F96BD96239046A1C4A5C08B8B628E8446ED7F5E63E1AFF65224A2D5BC72BC25`
- tasks.md: `B945FCF37B3FC012CCBB3497ACEDDB0A7A1D0E22FF19E40E9EEBB9D57C4481D2`

## Plan challenge fix round 2 (Phase 2 step 6, Keel final read-back)

Applied two items only; FR/SC IDs, existing proofs, status, task ordering, owner gate and boundary unchanged. No production edits, no commits.

- Item 1 (Sentry F2/Compass M2): `plan.md` Verification item 7 and `tasks.md` downstream checkpoint 2 now prescribe that the real Chromium native-fullscreen interaction receipt starts by pressing the **real Escape key** while the dialog is open in native fullscreen (a fullscreen-control click or a synthetic keydown does not exercise the finding), keeping the browser exit, popup dismissal, retained CC panel, focused **Find more subtitles** and uninterrupted playback assertions, and noting the separate page-keydown modal-precedence test. `quickstart.md` carries the same short prescribed step under the Chromium receipts.
- Item 2 (Ledger M1): `plan.md` Structure Decision now cites `docs/adr/0058-in-player-find-subtitles-dialog.md` for rendering under the player boundary with that boundary owning focus and hotkey arbitration (Q2).

## Final matching hashes after fix round 2 (canonical = private)

- plan.md: `AF68E36DD5EA0BCDDBD17703CEA458EBB6E7C725E1B0ABE2B702903CBAAF0AE33`
- tasks.md: `B496E3F5242FBEDA8823C2430BB9619600CC55475C40C25FBEF4A24AA5C1A080`
