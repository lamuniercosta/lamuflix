# Tasks: Stabilize the BrowserPlayer recovery test for an ineligible bound source (diagnosis first)

**Input**: `F:/Dev/LamuFlix.worktrees/feature-584-spec/specs/DEV-584/spec.md`, the plan at `F:/Dev/LamuFlix.worktrees/feature-584-spec/specs/DEV-584/plan.md`, and the DEV-584 brief, conclusions, task note and recon note.

**Prerequisites**: Owner Gate 1 is open (spec PR merged). No pickup prerequisite beyond the existing web test tooling; the baseline is the branch head at pickup, re-verified against main.

**Tests**: Test work is the delivery. The required file is `web/src/features/playback/BrowserPlayer.test.tsx`, target case `:3116–3146`. The conditional file `web/src/features/playback/useBrowserPlayer.ts` is edited only under the Q1 condition, and only after a deterministic failing reproduction. No production or test edit starts before the ordered evidence of T001–T003 is recorded. Only green checkpoints are committed during the web TDD loop (`brief.md` Build order 3; `CONCLUSIONS.md` Q2).

**Scope**: Edits are confined to `web/src/features/playback/BrowserPlayer.test.tsx` and, under the Q1 condition only, `web/src/features/playback/useBrowserPlayer.ts`. `web/src/features/playback/BrowserPlayer.tsx`, unrelated tests and unrelated playback paths are not edited. No new dependency, project, folder, layer, schema, API shape, `Features:LocalPlay`, secret or `Process.Start` change; no deletion, no broad rewrite, no retry as remediation, no fixed wall-clock sleep, no weakened assertion.

## Phase 1: Baseline and ordered evidence (User Story 1)

**Purpose**: Produce the evidence that selects one of the two ticket diagnoses. No file is edited in this phase.

**Independent Test**: the focused target case, run with the observation in place.

- [ ] T001 [US1] Capture the focused baseline: run the target case `recovers on a fresh native element when a bound source becomes ineligible` (`web/src/features/playback/BrowserPlayer.test.tsx:3116–3146`) on its own at the pickup head and record the command, the exit code and the observed result. A green baseline closes nothing; the ticket documents intermittent pass and fail on main (ticket paragraph 3; `recon-DEV-584:6`). Record the head SHA the baseline was taken at.
- [ ] T002 [US1] Add the ordered observation to the target case and record what it shows: distinguish events dispatched on the old element from events on the replacement element; confirm replacement identity (`waitForFreshElement` `:2770–2774`, `video()` at `:3136`) and that the `loadedmetadata` listener is attached on the replacement before any event is dispatched (the hook attaches it at `useBrowserPlayer.ts:434` inside `startDirectPlayback`); dispatch `loadedmetadata` on the confirmed replacement, not on the stale element. Record the observed event order.
- [ ] T003 [US1] Explicitly drive whatever asynchronous restoration prerequisite the production path actually requires, and record which prerequisite was driven and why it is the real one. Observed candidates, to be confirmed by the observation and not assumed: `onMetadata` (`:394–417`) seeks only when a pending seek exists and the target time is inside a seekable range, and `requestPlay` (`:283–304`, called at `:438` when the captured continuity was not paused) calls `video.play()` and handles the returned promise. Then record whether complete continuity becomes observable on that same replacement element — current time, `paused === false`, volume, muted, playback rate — and when, relative to the original assertion at `:3146`.

**Checkpoint**: the ordered evidence exists and names which prerequisite was in play. No diagnosis is written as established yet, and no file has been edited.

## Phase 2: Branch decision and stabilization (User Story 1)

**Goal**: the target case stops failing intermittently, with the branch chosen by the Phase 1 evidence.

**Independent Test**: the focused target case on the delivery head.

- [ ] T004 [US1] Record the branch decision from T003, as evidence and not as an assumption: **early sampling** when restoration completes and only the original assertion sampled before the resume was observable; **restoration race** when playback remains paused after the real prerequisites are satisfied. The recorded observation selects the branch; a green baseline alone may not select it (`CONCLUSIONS.md` Q2). If the observation does not separate the two, stop and return to Patron rather than choosing.
- [ ] T005 [US1] **Early-sampling branch only** (T004 recorded early sampling): in `web/src/features/playback/BrowserPlayer.test.tsx`, synchronize the target case with the observed resumption using existing test facilities. All five continuity assertions stay on the replacement element (`expectPlaybackContinuity` `:2776–2781`); `paused === false` is not weakened or removed; no fixed wall-clock sleep and no retry is introduced. `useBrowserPlayer.ts` is NOT edited in this branch — confirm it is unedited in the diff.
- [ ] T006 [US1] **Restoration-race branch only** (T004 recorded a restoration race): capture a deterministic failing regression for the unmet restoration BEFORE any hook edit, and record the observed red result with the command and exit code. Only after that red observation, apply the minimal Q1-authorized restoration fix in `web/src/features/playback/useBrowserPlayer.ts` — the smallest change that makes the replacement element resume once its real prerequisites are satisfied. No change to `BrowserPlayer.tsx`, no new dependency, no broad rewrite, no deletion. Record the observed green result after the fix. If the fix would need anything outside that minimal restoration change, stop and return to Patron for a fresh ruling (`CONCLUSIONS.md` Q1 scope boundary; `specs/PRODUCT.md` §5).
- [ ] T007 [US1] Confirm the diff boundary for the branch actually taken: only `BrowserPlayer.test.tsx`, plus `useBrowserPlayer.ts` under the Q1 condition, appear in the diff. `BrowserPlayer.tsx`, unrelated tests, unrelated playback paths, `web/src/api/openapi.json` and `web/src/api/types.ts` are unedited, and no dependency, project, folder, layer, schema, API shape, `Features:LocalPlay`, secret or `Process.Start` change appears. Any required edit outside the approved slice stops the task and returns for a fresh Patron ruling.

**Checkpoint**: the target case passes with all five continuity checks on the replacement element, the branch is recorded with its evidence, and the diff stays inside the approved slice.

## Phase 3: Sensitivity, repeat budget and gates (User Story 2)

**Purpose**: prove the case is sensitive to the resume effect, earn the repeat budget and the full web gate, and record the receipts.

**Independent Test**: the focused target case, then the full web suite through `scripts/run-web-gates.ps1`.

- [ ] T008 [US2] Red–green sensitivity. Withhold the resume effect and record that the target case fails, with the command and the observed failure. Restore normal behavior and record that the same case passes with all five continuity checks. This proof is required in both branches; commit only green checkpoints, never a red or skipped placeholder.
- [ ] T009 [US2] Repeat budget. Run 20 fresh focused executions of the target case on the final fix and record the count and the failures. The bar is 20 runs with zero failures (`CONCLUSIONS.md` Q2). A retry mechanism, a sleep or a weakened assertion may not be used to reach it; if a run fails, return to the diagnosis rather than masking it.
- [ ] T010 [US2] Full web gate. Run `scripts/run-web-gates.ps1` once on the delivery head and record the exit code (bar: exit 0) and its subcheck results as observed.
- [ ] T011 [US2] Record the receipts required by the brief: the diagnosis, the event order, the red and green results, the focused count and the full-gate receipt (`brief.md` Build order 4). Record each command with its exit code.
- [ ] T012 [US2] Run the Size M Phase 3 step 5 gate matrix on the delivery head and report each command with its exit code: `./scripts/run-roslyn-analyzers.ps1`, `./scripts/run-cyclomatic-complexity.ps1`, `./scripts/run-jetbrains-inspectcode.ps1`, mutation applicability (`pwsh -NoProfile -File ./scripts/run-mutation.ps1` when production C# under `src/` changed), `./scripts/run-property-tests.ps1`, `./scripts/run-vulnerable-packages.ps1`, `dotnet format --verify-no-changes`, `dotnet test`, and the web gate from T010. A tool-emitted scope-empty exit 2 is reported verbatim as non-blocking `SKIPPED (scope-empty)` and never as a pass; a property-test exit 2 requires `propertyTests: opt-out — <reason>` in the task note before it is accepted; a gate that could not run is reported as `Could not run`. No threshold is lowered.
- [ ] T013 [US2] Re-verify the applicable gates at the exact rebased Phase 5 PR head and record that head SHA with the results.

**Checkpoint**: sensitivity, 20/20 focused runs, the full web gate at exit 0 and the gate matrix are all recorded.

## Phase 4: Review and closing bar

**Purpose**: apply the Q3 closing bar within its cap.

- [ ] T014 [US2] Apply the closing bar on the delivery head: require the diagnosis and all Q2 receipts, passing applicable gates, and all three Size M axes — Risk, Standards and Spec — with zero open in-scope Critical, High, Medium or Low findings, each closed with fix evidence or an explicit allowed disposition and rationale.
- [ ] T015 [US2] Apply the cap: at most two review/remediation rounds with at most two fix commits per round. If the bar is still unmet at round two, report blocked with the remaining findings. Genuinely new third-round findings go to the user's PR review rather than into a third round.
- [ ] T016 [US2] Route out-of-scope observations per policy: Critical/High findings, broken behavior and user-requested follow-ups go to Patron for ticketing through Rigger; every other out-of-scope observation is recorded as "noted, no ticket" and is never an in-round finding (`CONCLUSIONS.md` Q3).

**Checkpoint**: the round closes with the diagnosis, the receipts, the gates and the three review axes recorded, or it is reported blocked.

## Dependencies & Execution Order

- Nothing starts before Gate 1.
- T001 precedes everything. T002 follows T001, and T003 follows T002: the ordered evidence must exist before any edit.
- T004 depends on T003 and selects exactly one of T005 and T006. T005 and T006 are mutually exclusive; the branch not taken is not performed and its file is confirmed unedited.
- T007 follows whichever of T005 or T006 ran.
- T008 depends on T007. T009 and T010 follow T008; T009 and T010 are independent of each other. T011 follows both. T012 follows T010, and T013 follows T012.
- T014 follows T013; T015 and T016 follow T014.

## Notes

- Diagnosis first: neither ticket diagnosis may be written as established before T003 and T004.
- No fixed wall-clock sleep, no test retry as remediation, no weakened `paused === false` assertion, no deletion, no broad rewrite.
- Only green checkpoints are committed; no red or skipped placeholder test is published.
- Any need to touch a file outside the approved slice, or any `specs/PRODUCT.md` §5 care-list item, stops the task and returns for a fresh Patron ruling.
