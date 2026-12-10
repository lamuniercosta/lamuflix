# DEV-584 drafting receipt

Sources used: `specs/DEV-584/brief.md`, `specs/DEV-584/CONCLUSIONS.md` (Q1 `7d6831e7`, Q2 `05d63e82`, Q3 `1e764954`), the `DEV-584` task note, the `recon-DEV-584` note, `specs/PRODUCT.md`, the live ticket description fetched with `pwsh -NoProfile -File F:/Dev/LamuFlix/scripts/get-task.ps1 DEV-584`, `.specify/memory/constitution.md`, and the `.specify/templates/` templates. Repository files were read for facts only. No decision was taken from any other source.

Files written: `specs/DEV-584/spec.md`, `specs/DEV-584/plan.md`, `specs/DEV-584/tasks.md`, `specs/DEV-584/DRAFTING_RECEIPT.md`. `specs/DEV-584/ASSUMPTIONS.md` is not written: `brief.md` records that three grill questions were used and no assumptions were needed, and no Patron taste ruling exists for this ticket.

Spec Kit prerequisites: `PYTHONUTF8=1` was set and `.specify/scripts/powershell/check-prerequisites.ps1 -Json -RequireTasks -IncludeTasks` was run at the drafting base `1e764954`; it resolved `FEATURE_DIR` to `F:\Dev\LamuFlix.worktrees\feature-584-spec\specs\DEV-584` with `TICKET_ID` `DEV-584`. `.specify/feature.json` already resolves to `specs/DEV-584`. The `before_specify` hook (`grill-with-docs`) is already satisfied: the grill closed with Patron at Q3 (`DEV-584` note line 4).

Facts observed at the drafting base `1e764954` and carried into the artifacts as facts, not decisions:

- `web/src/features/playback/BrowserPlayer.test.tsx`: `setPlaybackContinuity` at `:2762`, `waitForFreshElement` at `:2770–2774`, `expectPlaybackContinuity` at `:2776–2781`, target `it` at `:3116–3146` with the rerender at `:3134`, the fresh-element wait at `:3135`, `video()` at `:3136`, the `currentTime === 0` assertion at `:3143`, `media.setSeekable` at `:3144`, the `loadedmetadata` dispatch at `:3145` and the continuity assertion at `:3146`.
- `web/src/features/playback/useBrowserPlayer.ts`: `requestPlay` at `:283–304` calls `video.play()` and handles the returned promise, classifying autoplay denial and failure; `recoverElement` at `:306–314`; `onMetadata` at `:394–417` seeks only when a pending seek exists and the target time is inside a seekable range; `startDirectPlayback` at `:419–440` attaches the `loadedmetadata` listener at `:434` and calls `requestPlay(video)` at `:438` when the captured continuity was not paused.
- The ticket text fetched at the drafting base matches the brief: intermittent CI failure of the named case with `expected true to be false` at `expectPlaybackContinuity`, and the instruction to determine whether the test samples before restoration finishes or whether restoration itself races, while keeping resumed-playback coverage and verifying the focused test and the full web suite.
- `recon-DEV-584` was taken at `060f926f`; the branch head at drafting is `1e764954` (three grill-ruling commits on top of `060f926f`). `specs/DEV-584/brief.md` is present in the worktree and untracked at the drafting base; it was not modified or committed by this round.

Derived readings, each entailed by a ruling rather than decided here:

- The spec keeps both ticket diagnoses open and routes them through one recorded branch decision (`spec.md` FR-002 and US1; `tasks.md` T004). Q1 requires Spec to keep both open rather than pre-judging either, so no artifact states which one holds.
- T005 and T006 are mutually exclusive and the branch not taken confirms its file is unedited, which is what Q1's scope boundary requires ("if reproduction shows early sampling in the test, `useBrowserPlayer.ts` stays untouched").
- `specs/PRODUCT.md` §5 item 6 is the file-scope care item Q1 ruled on; the conditional `useBrowserPlayer.ts` edit is therefore a recorded Patron ruling and not an owner checkbox, which is why `spec.md` records no owner question.

needs decision: none.
