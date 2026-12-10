# Implementation Plan: Stabilize the BrowserPlayer recovery test for an ineligible bound source (diagnosis first)

**Branch**: `feature/584-spec` | **Date**: 2026-12-09 | **Spec**: `F:/Dev/LamuFlix.worktrees/feature-584-spec/specs/DEV-584/spec.md`

**Input**: Feature specification at `F:/Dev/LamuFlix.worktrees/feature-584-spec/specs/DEV-584/spec.md`, grounded in `brief.md` and `CONCLUSIONS.md` (Q1–Q3), the `DEV-584` and `recon-DEV-584` notes, `specs/PRODUCT.md` §§3–5, and the live DEV-584 ticket description.

## Summary

Diagnose first, then stabilize. Build starts in the ticket-named `web/src/features/playback/BrowserPlayer.test.tsx` target case (`:3116–3146`) and captures the ordered Q2 evidence: the focused baseline, events distinguished between the old element and the replacement element, confirmed replacement identity and metadata-listener readiness, `loadedmetadata` dispatched on the confirmed replacement, any actual asynchronous restoration prerequisite driven explicitly, and the observed continuity with its timing relative to the original assertion. Two branches follow from that evidence, and neither is pre-judged. If restoration completes and only the original assertion sampled early, the case is synchronized with the observable resume condition using existing test facilities and `useBrowserPlayer.ts` stays untouched. If playback remains paused after the prerequisites are met, a deterministic failing regression is captured first, and only then the minimal Q1-authorized restoration fix lands in `web/src/features/playback/useBrowserPlayer.ts`. In both branches the resume effect is withheld to prove the regression fails, normal behavior is restored, 20 fresh focused runs pass with zero failures, and one complete `scripts/run-web-gates.ps1` run exits 0. No fixed wall-clock sleep, no retry as remediation, no weakened assertion, no deletion, no broad rewrite, and no change outside the two approved files.

## Technical Context

**Language/Version**: TypeScript with React and Vite for `web/`; .NET 10 backend untouched by this ticket. No exact package versions are asserted here; `web/package.json` is the authority.

**Primary Dependencies**: none added. The Vitest and React Testing Library facilities already present in `BrowserPlayer.test.tsx` are used as they are, without counting or naming new helpers (`brief.md` Q1; `specs/PRODUCT.md` §5 item 1).

**Storage**: no schema, migration or persistence change.

**Testing**: the existing web suite only — `web/src/features/playback/BrowserPlayer.test.tsx` and the rest of the web tests run by `scripts/run-web-gates.ps1`. No second assertion or mocking library is introduced.

**Target Platform**: the existing React SPA test environment; no new host, worker or surface.

**Performance Goals**: none stated by the ticket. No timing constant is added; fixed wall-clock sleeps are excluded (`brief.md` Frozen scope).

**Constraints**: required file `BrowserPlayer.test.tsx`; conditional file `useBrowserPlayer.ts` only under the Q1 condition; `BrowserPlayer.tsx` and unrelated tests untouched; no retries as remediation, no sleeps, no weaker assertions, no deletions, no broad rewrites; no new dependency, project, folder, layer, schema, API shape, `Features:LocalPlay`, secret or `Process.Start` change; only green checkpoints committed during the web TDD loop; the sequence stays inside the standing stage clock box.

**Scale/Scope**: one target test case, one conditional minimal hook fix, the ordered evidence record, 20 fresh focused runs, one full web gate run, and the Size M review and gate closing bar.

## Constitution Check

- **Principle I (ports and adapters, feature-organised core)**: no backend change, no new port, project, folder or layer. The change is confined to the existing frontend test file and, conditionally, the existing hook.
- **Principle II (explicit handlers and decorators)**: not touched; no mediator or handler is added.
- **Principle V (validated inputs, consistent error responses)**: no route, request shape, DTO field or status code change.
- **Principle VI (observability)**: no telemetry signal is added or removed.
- **Principle VII (configuration isolation, deterministic time)**: no options record, no secret, no `Features:LocalPlay`, no `Process.Start`. The stabilization is explicitly forbidden from introducing a fixed wall-clock sleep; the test synchronizes on an observable condition instead.
- **Principle VIII (ubiquitous language in English)**: no new domain term enters the code. `CONTEXT.md` needs no edit.
- **Principle IX (test pyramid with real infrastructure)**: the existing web test suite is extended in place; no mocked driver replaces behaviour that depends on real translation or serialisation.
- **API and contract rules**: no endpoint, DTO, `web/src/api/openapi.json` or `web/src/api/types.ts` change; the contract chain is untouched.
- **Coding conventions (comments)**: the comment policy applies — no explanatory comments, only the three exemptions (AAA test headers, intentional empty-block justifications, narrowly scoped warning suppressions).
- **Documentation rules**: no architectural choice changes, so no ADR is drafted by this plan; the README is not touched.
- **Static-analysis and PR gates**: the Size M matrix applies — Roslyn, cyclomatic complexity, JetBrains InspectCode, mutation applicability, property tests, vulnerable packages, format, .NET tests, and the required web gates. Tool-emitted scope-empty exit 2 is reported verbatim as non-blocking `SKIPPED (scope-empty)` and never as a pass; a property-test exit 2 requires `propertyTests: opt-out — <reason>` in the task note; no threshold is lowered.
- No constitution departure is identified in the brief or in Q1–Q3. No owner checkbox arose from the grill.

## Project Structure

### Documentation

```text
F:/Dev/LamuFlix.worktrees/feature-584-spec/specs/DEV-584/
├── spec.md
├── plan.md
├── tasks.md
├── brief.md
├── CONCLUSIONS.md
└── DRAFTING_RECEIPT.md
```

### Source Code (approved scope)

```text
web/src/features/playback/
├── BrowserPlayer.test.tsx   # required: target case :3116-3146
└── useBrowserPlayer.ts      # conditional (Q1): minimal restoration fix only after a deterministic failing reproduction
```

Read-only surfaces (read, never edited):

```text
web/src/features/playback/BrowserPlayer.tsx        # out of scope (brief.md Frozen scope)
web/src/api/openapi.json                           # generated, unchanged
web/src/api/types.ts                               # generated, unchanged
```

**Structure Decision**: extend the existing target case in place. The sequence builds only on the code facts `recon-DEV-584:9–12` records: `waitForFreshElement` (`:2770–2774`) waits for element identity to change and flushes effects; `expectPlaybackContinuity` (`:2776–2781`) asserts the five continuity values; in the hook, `recoverElement` (`:306–314`) captures continuity and increments the element key, and `onMetadata` (`:394–439`) processes a pending seek, reapplies volume, mute and rate, calls `requestPlay(video)` when the captured continuity was not paused, and carries the metadata listener attached at `:434`. Which prerequisite the replacement element actually needs is not settled here; Build establishes it from the ordered observation. No new file, type, layer or test project is required.

## Implementation Sequence

Nothing starts before Gate 1. Steps 1–5 below are one numbered web-implement phase (task-pipeline Phase 3 step 2), in this order: diagnosis, branch edit, sensitivity proof, the 20 fresh focused runs, and the Q2 web checkpoint. A separate diagnostic phase would have no delivery code to commit, and a separate repeat/gate phase would have no code task to dispatch; the ordering is preserved inside the one phase instead. The sequence is evidence first: no committed delivery change to either file is made before the ordered observation is recorded. The observation itself may be taken with a temporary test-only diagnostic probe in `BrowserPlayer.test.tsx`; that probe is reverted at the close of step 1, before the step 3 or step 4 branch delivery edits, and no `useBrowserPlayer.ts` edit precedes the Q1 evidence.

1. **Focused baseline and ordered observation.** Run the target case focused at the recorded pickup head `060f926f` and record the baseline result. Take the ordered observation with a temporary test-only diagnostic probe, reverted at the close of this step, before the branch delivery edits of step 3 or step 4: distinguish events on the old element from events on the replacement element, confirm replacement identity and that the metadata listener is attached on the replacement, dispatch `loadedmetadata` on the confirmed replacement, and explicitly drive whatever asynchronous restoration prerequisite the production path actually requires — establishing which one that is rather than assuming it. Record whether complete continuity becomes observable on that same element and when, relative to the original assertion. A green baseline alone closes nothing, and the probe is not a delivery change. Before delivery edits, compare the target case and restoration path at pickup with the pre-edit Build head after the main drift check. If that path or its behavior differs, repeat the baseline and ordered observation on the pre-edit Build head, record both SHAs, and base the diagnosis on the refreshed evidence. Reconfirm the replacement identity and listener readiness immediately before dispatch, in the same synchronous turn with no intervening await. Record the play request outcome alongside paused state, including settlement, rejection, or that no promise outcome was observable. Observe any rejection in the probe so its outcome is distinguishable from a timing failure.
2. **Branch decision, recorded as evidence.** If restoration completes and only the original assertion sampled early, go to step 3. If playback remains paused after the prerequisites are met, go to step 4. The recorded observation selects the branch; neither diagnosis is written as established beforehand.
3. **Early-sampling branch.** Stabilize the target case with all five continuity checks. Wait for `paused === false` on the confirmed replacement with the existing async test facility. Record the condition and effective timeout. The identity wait only establishes replacement and effect flushing. Complete the common proof below in this web-implement phase, then go to step 5.
4. **Restoration-race branch.** Record the deterministic failing regression in the named target case before editing the hook. Apply the minimal Q1-authorized restoration fix in `useBrowserPlayer.ts` and record the green result. Complete the common proof below in this web-implement phase, then go to step 5.
5. **Repeat budget and the Q2 full-gate receipt.** Run the target case in 20 separate Vitest processes on the final fix. Record each invocation and exit code, the effective worker and seed configuration (including defaults), and the failure count. Return to diagnosis if any run fails. The 20/20 result is bounded evidence, and the single full gate separately checks the web suite. Run `scripts/run-web-gates.ps1` once after the 20 runs and record exit 0 on the delivery head.

**Common sensitivity proof for steps 3 and 4.** In the target test, temporarily suppress only the replacement element’s play/resume effect using test-side control. Keep metadata handling and restoration of current time, volume, muted state and playback rate active. Record a red specifically at the `paused === false` check or its wait, and record the other four observed values against their expectations. Remove the temporary suppression and record the same case green with all five checks. Repeat the branch-specific diff check after cleanup. Commit only green checkpoints.

## After the Build phases: gates, review and closing bar *(not Build phase asks)*

These steps run outside the numbered Build phase sections of `tasks.md`, so no `tasks.md` phase ask to Anvil or Cog carries them.

1. **Gauge Phase 3 step 5 gate matrix (T012), before Phase 4.** Gauge applies the `task-pipeline` Phase 3 step 5 matrix on the delivery head. It is not the Q2 receipt of Build step 5, and it is run independently of it. T012 completes before the Phase 4 review begins.
2. **Phase 4 review and closing bar.** The Size M Risk, Standards and Spec axes are reviewed with the Q3 closing bar, and remediation is capped at two rounds of up to two fix commits each. Closure depends on both the Q2 receipt and the applicable gate matrix.
3. **Phase 5 exact rebased-head rerun (T016).** Only T016 runs after Phase 4 review closure and the Phase 5 rebase, when Gauge re-runs the applicable gates at the exact rebased PR head.

## Verification

- Focused case: the target `it` at `BrowserPlayer.test.tsx:3116–3146`, run on its own; 20 fresh executions with zero failures on the final fix.
- Ordered evidence record: baseline result; old-versus-replacement event order; replacement identity and metadata-listener readiness; `loadedmetadata` dispatched on the confirmed replacement; the prerequisite actually driven and how it was established; whether complete continuity was observed and when relative to the original assertion; confirmation that any diagnostic probe was reverted.
- Red–green sensitivity: the case fails with the resume effect withheld and passes with it restored, with all five continuity checks.
- Continuity coverage: current time, `paused === false`, volume, muted and playback rate are still asserted on the replacement element; no sleep, no retry, no weakened assertion.
- Web gates: `scripts/run-web-gates.ps1` with exit 0, subcheck results reported as observed. The run on the full delivery head after the 20 fresh focused runs is the Q2 full-gate receipt; it is a web-implement checkpoint verification, distinct from Gauge's Phase 3 step 5 matrix below.
- Size M gate matrix, run by Gauge at `task-pipeline` Phase 3 step 5 (not by Build): `./scripts/run-roslyn-analyzers.ps1`, `./scripts/run-cyclomatic-complexity.ps1`, `./scripts/run-jetbrains-inspectcode.ps1`, mutation applicability (`pwsh -NoProfile -File ./scripts/run-mutation.ps1` when production C# under `src/` changed), `./scripts/run-property-tests.ps1`, `./scripts/run-vulnerable-packages.ps1`, `dotnet format --verify-no-changes`, `dotnet test`, and `scripts/run-web-gates.ps1`. Record each command and its exit code; a scope-empty exit 2 is recorded as non-blocking `SKIPPED (scope-empty)` and never as a pass; a property-test exit 2 requires `propertyTests: opt-out — <reason>` in the task note; a gate that could not run is reported as `Could not run`. No threshold is lowered.
- Diff boundary: only `BrowserPlayer.test.tsx` and, under the Q1 condition, `useBrowserPlayer.ts` are edited; no dependency, layer, schema, API, `Features:LocalPlay`, secret or `Process.Start` change appears.
- Closing bar: the diagnosis and all Q2 receipts recorded; the applicable gates pass — `./scripts/run-roslyn-analyzers.ps1`, `./scripts/run-cyclomatic-complexity.ps1`, `./scripts/run-jetbrains-inspectcode.ps1`, mutation applicability, `./scripts/run-property-tests.ps1`, `./scripts/run-vulnerable-packages.ps1`, `dotnet format --verify-no-changes`, `dotnet test` and `scripts/run-web-gates.ps1`, each reported with its exit code and a scope-empty exit 2 recorded as non-blocking `SKIPPED (scope-empty)`; all three Size M axes present; zero open in-scope Critical, High, Medium or Low findings, each closed with fix evidence or an explicit allowed disposition and rationale; gates re-verified at the exact rebased Phase 5 PR head.

## Complexity Tracking

No constitution violations and no justified complexity exceptions.
