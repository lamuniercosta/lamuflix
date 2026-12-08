# DEV-592 drafting receipt

Sources used: `specs/DEV-592/brief.md`, `specs/DEV-592/CONCLUSIONS.md`, `specs/DEV-592/ASSUMPTIONS.md`, the DEV-592 ticket, the `DEV-592` and `recon-DEV-592` notes, and `specs/PRODUCT.md`. No decision was taken from any other source.

Files written: `specs/DEV-592/spec.md`, `specs/DEV-592/plan.md`, `specs/DEV-592/tasks.md`.

SMOKE-001 to SMOKE-004 are therefore carried in `tasks.md` as the brief's real-library Chromium receipt work with no new or modified `web/e2e/*.e2e.ts` file: SMOKE-001 maps to T017, SMOKE-002 to T018, and SMOKE-003 and SMOKE-004 to T019, with the automated regressions in the existing `BrowserPlayer.test.tsx`.

Resolved (analyze round 1): the Patron Q5 SMOKE interpretation recorded in `brief.md` settles this. SMOKE-001 through SMOKE-004 are end-to-end acceptance checks on a real library movie in Chromium, the ticket Acceptance plus owner ruling 4 and Q5 govern the evidence path, each SMOKE item maps to its real-library receipt task with automated regressions in the existing test file, and new or modified files under `web/e2e` are outside Q5. `tasks.md` and `plan.md` state that mapping explicitly and keep the real-library Chromium checks unchanged.

needs decision: none.

Plan-challenge fix round 2 (Keel, independent read-only reanalysis): applied to `spec.md`, `plan.md` and `tasks.md` only. Item 1: FR-024 now states that an eligible same-movie same-element source change alone does not reset applied gain, a new movie starts at Off with unity gain, and explicit Off and the initial page load still reset per FR-010/FR-015; FR-020 makes the original-trigger focus return conditional on the trigger still being mounted, with the player fallback stated in Edge Cases. Item 2: T006 jsdom criteria are ownership, existing panel behaviour, dismissal and subtitle presence only, with CSS appearance and above-the-bar geometry removed; T017 and T019 prove the actual geometry of both settings menus and the CC panel inside the player and above the bar, subtitle position and the DEV-503 appearance; T005 expansion assertions are limited to observable state where available with actual CSS expansion and collapse in T017; T006a, T015a and T019 cover keeping focused controls available through auto-hide or synchronously re-showing them. Item 3: the conditional open reveal is stated in spec, plan and tasks as running when any part of the player is out of view, including wholly offscreen; T017 checks that case and verifies T013 at runtime, with T013 revisited only if real acceptance forces the permitted caller edit; the redundant T003 entry is removed from the Phase 3 checkpoint; the Build arbitration value is recorded `[assumed]` in spec, plan and T015. No code change, no commit, no freeze marker. 24 FRs, 10 SCs and 4 SMOKE checks preserved.

needs decision: none.

Plan-challenge fix round (Keel, Phase 2): applied to `spec.md`, `plan.md` and `tasks.md` only. Item 1 audio and storage (FR-012/014/015/016/024, plan, T001/T003/T007-T009); item 2 click and keyboard (spec Edge Cases, plan, T004/T006/T006a/T015/T015a); item 3 layout and trial boundaries (T005/T006/T011/T012/T013/T017/T019); item 4 red-green by behaviour (T001/T003 before T007-T009, T005/T006/T002/T006a/T004 immediately before their slices, new sequential subtask T006a, checkpoints and dependencies rewritten, SC-010 moved after SC-009 with wording and ID unchanged); item 5 receipts and gates (T017/T018/T019/T020/T021, plan Verification and comment/vocabulary policy). No code change and no commit. 24 FRs, 10 SCs and 4 SMOKE checks preserved. `brief.md`, `CONCLUSIONS.md` and `ASSUMPTIONS.md` untouched; the arbitration duration stays an ASSUMPTIONS entry to be recorded at Build.

needs decision: none.
