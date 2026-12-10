# Tasks: Stabilize the BrowserPlayer recovery test for an ineligible bound source (diagnosis first)

**Input**: `F:/Dev/LamuFlix.worktrees/feature-584-spec/specs/DEV-584/spec.md`, the plan at `F:/Dev/LamuFlix.worktrees/feature-584-spec/specs/DEV-584/plan.md`, and the DEV-584 brief, conclusions, task note and recon note.

**Prerequisites**: Owner Gate 1 is open (spec PR merged). No pickup prerequisite beyond the existing web test tooling; the diagnostic baseline is the recorded pickup head `060f926f` (`recon-DEV-584:4–5`), re-verified against main. `1e764954` is the drafting base and is not the baseline.

**Tests**: Test work is the delivery. The required file is `web/src/features/playback/BrowserPlayer.test.tsx`, target case `:3116–3146`. The conditional file `web/src/features/playback/useBrowserPlayer.ts` is edited only under the Q1 condition, and only after a deterministic failing reproduction. No delivery edit starts before the ordered evidence of T001–T003 is recorded; the temporary probe used to take that evidence is reverted before handoff. Only green checkpoints are committed during the web TDD loop (`brief.md` Build order 3; `CONCLUSIONS.md` Q2).

**Scope**: Edits are confined to `web/src/features/playback/BrowserPlayer.test.tsx` and, under the Q1 condition only, `web/src/features/playback/useBrowserPlayer.ts`. `web/src/features/playback/BrowserPlayer.tsx`, unrelated tests and unrelated playback paths are not edited. No new dependency, project, folder, layer, schema, API shape, `Features:LocalPlay`, secret or `Process.Start` change; no deletion, no broad rewrite, no retry as remediation, no fixed wall-clock sleep, no weakened assertion.

## Phase 1: Baseline and ordered evidence (User Story 1)

**Purpose**: Produce the evidence that selects one of the two ticket diagnoses. No delivery change is committed in this phase: the observation may be taken with a temporary test-only diagnostic probe in `BrowserPlayer.test.tsx`, which MUST be reverted before handoff, and no `useBrowserPlayer.ts` edit may precede the Q1 evidence.

**Independent Test**: the focused target case, run with the observation in place.

- [ ] T001 [US1] Capture the focused baseline: run the target case `recovers on a fresh native element when a bound source becomes ineligible` (`web/src/features/playback/BrowserPlayer.test.tsx:3116–3146`) on its own at the recorded pickup head `060f926f` and record the command, the exit code and the observed result. A green baseline closes nothing; the ticket documents intermittent pass and fail on main (ticket paragraph 3; `recon-DEV-584:6`). Record the head SHA the baseline was taken at.
- [ ] T002 [US1] Take the ordered observation inside the target case with a temporary test-only diagnostic probe and record what it shows, without committing a delivery change: distinguish events dispatched on the old element from events on the replacement element; confirm replacement identity (`waitForFreshElement` `:2770–2774`, `recon-DEV-584:10`) and that the metadata listener is attached on the replacement before any event is dispatched (`recon-DEV-584:12`); dispatch `loadedmetadata` on the confirmed replacement, not on the stale element. Record the observed event order. The probe is not part of the delivery and does not commit. This ordered observation precedes every delivery edit.
- [ ] T003 [US1] Using the same temporary probe, explicitly drive whatever asynchronous restoration prerequisite the production path actually requires, and record which prerequisite was driven and the evidence that makes it the real one; `recon-DEV-584:12` records only that `onMetadata` processes a pending seek, reapplies volume, mute and rate, and calls `requestPlay(video)` when continuity was not paused, so the prerequisite is established here rather than assumed. Then record whether complete continuity becomes observable on that same replacement element — current time, `paused === false`, volume, muted, playback rate — and record when that happened relative to the original assertion. Revert the probe before handoff so no diagnostic-only test change is committed.

**Checkpoint**: the ordered evidence exists and names which prerequisite was in play, with the continuity timing recorded relative to the original assertion. No diagnosis is written as established yet, no `useBrowserPlayer.ts` edit has been made, and any temporary diagnostic probe has been reverted so no diagnostic-only change is committed.

## Phase 2: Branch decision, stabilization and sensitivity (User Story 1)

**Goal**: the target case stops failing intermittently, with the branch chosen by the Phase 1 evidence, and the red–green proof is taken inside this same web-implement phase on either path.

**Independent Test**: the focused target case on the delivery head, then the same case with the resume effect withheld.

- [ ] T004 [US1] Record the branch decision from T003, as evidence and not as an assumption: **early sampling** when restoration completes and only the original assertion sampled before the resume was observable; **restoration race** when playback remains paused after the real prerequisites are satisfied. The recorded observation selects the branch; a green baseline alone may not select it (`CONCLUSIONS.md` Q2). If the observation does not separate the two, stop and return to Patron rather than choosing.
- [ ] T005 [US1] **Early-sampling branch only** (T004 recorded early sampling): in `web/src/features/playback/BrowserPlayer.test.tsx`, synchronize the target case with the observed resumption using existing test facilities. This path still delivers in the required test file — the target case itself is the change. All five continuity assertions stay on the replacement element (`expectPlaybackContinuity` `:2776–2781`); `paused === false` is not weakened or removed; no fixed wall-clock sleep and no retry is introduced. `useBrowserPlayer.ts` is NOT edited on this path — confirm it is unedited in the diff.
- [ ] T006 [US1] **Restoration-race branch only** (T004 recorded a restoration race): express the deterministic failing regression in the named target case `web/src/features/playback/BrowserPlayer.test.tsx:3116–3146`, not in a separate or throwaway test, and record the observed red result with the command and exit code BEFORE any hook edit. Only after that red observation, apply the minimal Q1-authorized restoration fix in `web/src/features/playback/useBrowserPlayer.ts` — the smallest change that makes the replacement element resume once its real prerequisites are satisfied. This path carries both deliveries: the required target-case change in `BrowserPlayer.test.tsx` plus the conditional hook fix, and only the early-sampling path rules out a hook edit. No change to `BrowserPlayer.tsx`, no new dependency, no broad rewrite, no deletion. Record the observed green result after the fix. If the fix would need anything outside that minimal restoration change, stop and return to Patron for a fresh ruling (`CONCLUSIONS.md` Q1 scope boundary; `specs/PRODUCT.md` §5).
- [ ] T007 [US1] Confirm the diff boundary for the branch actually taken: the required `BrowserPlayer.test.tsx` target case appears on both paths, with `useBrowserPlayer.ts` added only under the Q1 condition. `BrowserPlayer.tsx`, unrelated tests, unrelated playback paths, `web/src/api/openapi.json` and `web/src/api/types.ts` are unedited, no diagnostic probe change remains in the diff, and no dependency, project, folder, layer, schema, API shape, `Features:LocalPlay`, secret or `Process.Start` change appears. Any required edit outside the approved slice stops the task and returns for a fresh Patron ruling.
- [ ] T008 [US1] Red–green sensitivity inside the same web-implement phase as the target-case edit, on whichever branch T004 selected: withhold the resume effect and record that the named target case fails, with the command and the observed failure; restore normal behavior and record that the same case passes with all five continuity checks. On the restoration-race path this proof follows T006's pre-fix red and green; on the early-sampling path it is the only red. Commit only green checkpoints, never a red or skipped placeholder.

**Checkpoint**: the target case passes with all five continuity checks on the replacement element, the branch is recorded with its evidence, the resume-withheld red and the restored green are both recorded in this phase, and the diff stays inside the approved slice.

## Phase 3: Repeat budget and the Q2 full-gate receipt (User Story 2)

**Purpose**: earn the Q2 repeat budget and the Q2 full-gate receipt, and record the receipts the brief requires.

**Independent Test**: the focused target case 20 fresh times, then the full web suite through `scripts/run-web-gates.ps1`.

- [ ] T009 [US2] Repeat budget, before the full gate per Q2. Run 20 fresh focused executions of the target case on the final fix and record the count and the failures. The bar is 20 runs with zero failures (`CONCLUSIONS.md` Q2). A retry mechanism, a sleep or a weakened assertion may not be used to reach it; if a run fails, return to the diagnosis rather than masking it.
- [ ] T010 [US2] Q2 full web gate, after T009. Run `scripts/run-web-gates.ps1` once on the full delivery head and record the exit code (bar: exit 0) and its subcheck results as observed. This run, on the full delivery head after the 20 fresh focused runs, is the web-implement checkpoint verification that satisfies the Q2 full-gate receipt. It is not Gauge's Phase 3 step 5 matrix, which runs separately outside the Build phases.
- [ ] T011 [US2] Record the receipts required by the brief: the diagnosis, the event order, the red and green results, the focused count and the Q2 full-gate receipt (`brief.md` Build order 4). Record each command with its exit code.

**Checkpoint**: sensitivity, 20/20 focused runs and the full web gate at exit 0 on the full delivery head are recorded as the Q2 receipts.

## After the Build phases: gates, review and closing bar *(not Build phase asks)*

**Purpose**: run the gate matrix, the review and the post-rebase rerun outside the numbered Build phase sections, so no Build phase ask carries them.

- [ ] T012 [US2] Gauge runs the Size M Phase 3 step 5 gate matrix on the delivery head — separate from the Q2 receipt of T010 — and reports each command with its exit code: `./scripts/run-roslyn-analyzers.ps1`, `./scripts/run-cyclomatic-complexity.ps1`, `./scripts/run-jetbrains-inspectcode.ps1`, mutation applicability (`pwsh -NoProfile -File ./scripts/run-mutation.ps1` when production C# under `src/` changed), `./scripts/run-property-tests.ps1`, `./scripts/run-vulnerable-packages.ps1`, `dotnet format --verify-no-changes`, `dotnet test`, and `scripts/run-web-gates.ps1`. Gauge owns this matrix; the builder does not run it as a Build phase task. A tool-emitted scope-empty exit 2 is reported verbatim as non-blocking `SKIPPED (scope-empty)` and never as a pass; a property-test exit 2 requires `propertyTests: opt-out — <reason>` in the task note before it is accepted; a gate that could not run is reported as `Could not run`. No threshold is lowered.
- [ ] T015 [US2] Apply the cap during the review as it happens, not after it: at most two review/remediation rounds with at most two fix commits per round. If the bar is still unmet at round two, report blocked with the remaining findings. Genuinely new third-round findings go to the user's PR review rather than into a third round.
- [ ] T016 [US2] Route out-of-scope observations during the review as they arise, before closure: Critical/High findings, broken behavior and user-requested follow-ups go to Patron for ticketing through Rigger; every other out-of-scope observation is recorded as "noted, no ticket" and is never an in-round finding (`CONCLUSIONS.md` Q3).
- [ ] T014 [US2] Close the round on the delivery head, after T015 and T016 have governed the review as it happened and after both the Q2 receipts (T011) and Gauge's Phase 3 step 5 matrix (T012) are recorded: require the diagnosis and all Q2 receipts, passing applicable gates, and all three Size M axes — Risk, Standards and Spec — with zero open in-scope Critical, High, Medium or Low findings, each closed with fix evidence or an explicit allowed disposition and rationale.
- [ ] T013 [US2] Phase 5 exact-head rerun, performed only after T014's review closure and the Phase 5 rebase: Gauge re-runs the applicable gates at the exact rebased Phase 5 PR head and records that head SHA with the results.

**Checkpoint**: the gate matrix and the review have run outside the Build phases, the round closes only with both the Q2 receipts and the applicable gate matrix recorded, and T013 re-runs the gates at the exact rebased head after closure and the rebase.

## Dependencies & Execution Order

- Nothing starts before Gate 1.
- T001 precedes everything, taken at the recorded pickup head `060f926f`. T002 follows T001, and T003 follows T002: the ordered evidence must exist before any delivery edit, and any diagnostic probe used for T002–T003 is reverted before handoff. No `useBrowserPlayer.ts` edit precedes that evidence.
- T004 depends on T003 and selects exactly one of T005 and T006. T005 and T006 are mutually exclusive. Both paths deliver in the required `BrowserPlayer.test.tsx` target case; only the early-sampling path (T005) rules out a hook edit, while T006 keeps the target-case change and adds the conditional hook fix.
- T007 follows whichever of T005 or T006 ran, and T008 follows T007 in the same web-implement phase as the target-case edit — the TDD loop resets per phase, so the red–green proof is never deferred to a later phase. On the restoration-race path T006's pre-fix red precedes the hook edit and T008 adds the resume-withheld red and the restored green.
- T009 follows T008, and T010 follows T009 — the 20-run repeat budget precedes the Q2 full web gate (`CONCLUSIONS.md` Q2). T011 follows T010.
- Outside the Build phases: T012 (Gauge's Phase 3 step 5 matrix) follows T010; T015 and T016 govern the Phase 4 review as it happens; T014 closes the round after both T011's Q2 receipts and T012's gate matrix; T013 follows T014, review closure and the Phase 5 rebase — never before them.

## Notes

- Diagnosis first: neither ticket diagnosis may be written as established before T003 and T004. Any diagnostic probe used to obtain that evidence is temporary and reverted; the delivery change starts only after the branch decision.
- Both delivery paths touch the required `BrowserPlayer.test.tsx` target case; the hook is edited only on the restoration-race path.
- Gates are Gauge's: the Phase 3 step 5 matrix is T012 and the exact rebased Phase 5 head rerun is T013, both outside the numbered Build phase sections, after review closure and the rebase.
- The Q2 full-gate receipt is T010's run on the full delivery head after the 20 fresh runs; Gauge's matrix is a separate verification and neither substitutes for the other.
- No fixed wall-clock sleep, no test retry as remediation, no weakened `paused === false` assertion, no deletion, no broad rewrite.
- Only green checkpoints are committed; no red or skipped placeholder test is published.
- Any need to touch a file outside the approved slice, or any `specs/PRODUCT.md` §5 care-list item, stops the task and returns for a fresh Patron ruling.
