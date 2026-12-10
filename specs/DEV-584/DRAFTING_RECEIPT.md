# DEV-584 drafting receipt

Sources used: `specs/DEV-584/brief.md`, `specs/DEV-584/CONCLUSIONS.md` (Q1 `7d6831e7`, Q2 `05d63e82`, Q3 `1e764954`), the `DEV-584` task note, the `recon-DEV-584` note, `specs/PRODUCT.md`, the live ticket description fetched with `pwsh -NoProfile -File F:/Dev/LamuFlix/scripts/get-task.ps1 DEV-584`, `.specify/memory/constitution.md`, and the `.specify/templates/` templates. Code facts were taken from the `recon-DEV-584` note; no repository file was re-surveyed for the artifacts. No decision was taken from any other source.

Files written: `specs/DEV-584/spec.md`, `specs/DEV-584/plan.md`, `specs/DEV-584/tasks.md`, `specs/DEV-584/DRAFTING_RECEIPT.md`. `specs/DEV-584/ASSUMPTIONS.md` is not written: `brief.md` records that three grill questions were used and no assumptions were needed, and no Patron taste ruling exists for this ticket.

Spec Kit prerequisites: `PYTHONUTF8=1` was set and `.specify/scripts/powershell/check-prerequisites.ps1 -Json -RequireTasks -IncludeTasks` was run at the drafting base `1e764954`; it resolved `FEATURE_DIR` to `F:\Dev\LamuFlix.worktrees\feature-584-spec\specs\DEV-584` with `TICKET_ID` `DEV-584`. `.specify/feature.json` already resolves to `specs/DEV-584`. The `before_specify` hook (`grill-with-docs`) is already satisfied: the grill closed with Patron at Q3 (`DEV-584` note line 4).

## Analyze fix round (Keel, at `ad04c2fd`)

Keel's four-item fix list was applied to `spec.md`, `plan.md`, `tasks.md` and this receipt: the diagnosis phase now permits only a temporary test-only probe that is reverted before handoff, with no hook edit before the Q1 evidence; the red regression is part of the named target case on both delivery paths; the red–green proof sits inside the web TDD loop, the 20-run budget precedes the full web gate, the gate matrix belongs to Gauge at Phase 3 step 5, and the exact-rebased-head rerun follows review closure and the Phase 5 rebase; and every code fact is now cited from `recon-DEV-584` alone.

## Analyze fix round 2 (Keel, at `c646f67d`)

Keel's four-item round-2 fix list was applied to `spec.md`, `plan.md`, `tasks.md` and this receipt. `spec.md` now labels `1e764954` as the drafting base, takes the diagnostic baseline at the recorded pickup head `060f926f` (`recon-DEV-584:4–5`), and requires the ordered observation before any delivery edit in US1 scenario 1; T003 now records continuity timing relative to the original assertion. The resume-withheld red and restored green proof is now inside the same web-implement phase as the target-case edit on both branches (plan steps 3–4, tasks T008 in Phase 2), while the deterministic restoration-race red still precedes the hook edit and both paths change the named target case. `plan.md` and `tasks.md` now separate the web-implement checkpoint verification — T010's full `scripts/run-web-gates.ps1` run on the full delivery head after the 20 fresh runs — from Gauge's Phase 3 step 5 matrix, and Gauge, the Phase 4 review and the post-rebase Phase 5 rerun sit outside the numbered Build phase sections (T012, T015, T016, T014, T013). Review closure (T014) depends on both the Q2 receipts and the applicable gate matrix. The unsupported `passive` qualifier and the dispensable rerender detail were removed, and helper citations now point at `recon-DEV-584:10`. Task IDs are unchanged from round 1.

## Facts used, cited from `recon-DEV-584`

Code facts in `spec.md`, `plan.md` and `tasks.md` come from the recon note and carry its line numbers. Nothing else is pinned; where Build needs a detail the note does not record, Build establishes it from the code.

- `web/src/features/playback/BrowserPlayer.test.tsx`: target `it` at `:3116–3146` (`recon-DEV-584:9`); `waitForFreshElement` at `:2770–2774` and `expectPlaybackContinuity` at `:2776–2781` (`recon-DEV-584:10`).
- `web/src/features/playback/useBrowserPlayer.ts`: `useBrowserPlayer` at `:218`, `recoverElement` at `:306–314` capturing continuity and incrementing the element key, `onMetadata` processing a pending seek, reapplying volume, mute and rate and calling `requestPlay(video)` when continuity was not paused, with the metadata listener attached at `:434` (`recon-DEV-584:10–12`).
- The ticket text fetched at the drafting base matches the brief: intermittent CI failure of the named case with `expected true to be false` at `expectPlaybackContinuity`, and the instruction to determine whether the test samples before restoration finishes or whether restoration itself races, while keeping resumed-playback coverage and verifying the focused test and the full web suite.
- `recon-DEV-584` was taken at `060f926f`, the recorded pickup head and the head the diagnostic baseline is taken at; `1e764954` is the drafting base (three grill-ruling commits on top of `060f926f`), and the analyze fix rounds were applied at `ad04c2fd` and `c646f67d`. `specs/DEV-584/brief.md` is present in the worktree and untracked at these bases; it was not modified or committed by the drafting round or either fix round.
- Two facts an earlier draft pinned were not substantiated by recon and conflicting pins existed (a `loadedmetadata` dispatch line against the recon record). Those pins, the helper-behaviour details, the `video.play()` promise behaviour, the `passive` qualifier and the rerender wording were dropped or corrected rather than carried, and the restoration prerequisite is now described as something Build must establish.

Derived readings, each entailed by a ruling rather than decided here:

- The spec keeps both ticket diagnoses open and routes them through one recorded branch decision (`spec.md` FR-002 and US1; `tasks.md` T004). Q1 requires Spec to keep both open rather than pre-judging either, so no artifact states which one holds.
- T005 and T006 are mutually exclusive. Both deliver in the required `BrowserPlayer.test.tsx` target case, because the ticket names that file as the delivery; only the early-sampling path rules out a hook edit, which is what Q1's scope boundary requires ("if reproduction shows early sampling in the test, `useBrowserPlayer.ts` stays untouched").
- `specs/PRODUCT.md` §5 item 6 is the file-scope care item Q1 ruled on; the conditional `useBrowserPlayer.ts` edit is therefore a recorded Patron ruling and not an owner checkbox, which is why `spec.md` records no owner question.

needs decision: none.
