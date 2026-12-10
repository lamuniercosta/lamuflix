# Implementation Plan: Stabilize the BrowserPlayer recovery test for an ineligible bound source (diagnosis first)

**Branch**: `feature/584-spec` | **Date**: 2026-12-09 | **Spec**: `F:/Dev/LamuFlix.worktrees/feature-584-spec/specs/DEV-584/spec.md`

**Input**: Feature specification at `F:/Dev/LamuFlix.worktrees/feature-584-spec/specs/DEV-584/spec.md`, grounded in `brief.md` and `CONCLUSIONS.md` (Q1–Q3), the `DEV-584` and `recon-DEV-584` notes, `specs/PRODUCT.md` §§3–5, and the live DEV-584 ticket description.

## Summary

Diagnose first, then stabilize. Build starts in the ticket-named `web/src/features/playback/BrowserPlayer.test.tsx` target case (`:3116–3146`) and captures the ordered Q2 evidence: the focused baseline, events distinguished between the old element and the replacement element, confirmed replacement identity and metadata-listener readiness, `loadedmetadata` dispatched on the confirmed replacement, any actual asynchronous restoration prerequisite driven explicitly, and the observed continuity with its timing relative to the original assertion. Two branches follow from that evidence, and neither is pre-judged. If restoration completes and only the original assertion sampled early, the case is synchronized with the observable resume condition using existing test facilities and `useBrowserPlayer.ts` stays untouched. If playback remains paused after the prerequisites are met, a deterministic failing regression is captured first, and only then the minimal Q1-authorized restoration fix lands in `web/src/features/playback/useBrowserPlayer.ts`. In both branches the resume effect is withheld to prove the regression fails, normal behavior is restored, 20 fresh focused runs pass with zero failures, and one complete `scripts/run-web-gates.ps1` run exits 0. No fixed wall-clock sleep, no retry as remediation, no weakened assertion, no deletion, no broad rewrite, and no change outside the two approved files.

## Technical Context

**Language/Version**: TypeScript with React and Vite for `web/`; .NET 10 backend untouched by this ticket. No exact package versions are asserted here; `web/package.json` is the authority.

**Primary Dependencies**: none added. The existing Vitest, React Testing Library and test-media facilities already used by `BrowserPlayer.test.tsx` (`waitFor`, `act`, `fireEvent`, `media.setSeekable`, `installAudioStubs`) are used as they are (`brief.md` Q1; `specs/PRODUCT.md` §5 item 1).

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
├── BrowserPlayer.test.tsx   # required: target case :3116-3146, helpers :2762-2781
└── useBrowserPlayer.ts      # conditional (Q1): minimal restoration fix only after a deterministic failing reproduction
```

Read-only surfaces (read, never edited):

```text
web/src/features/playback/BrowserPlayer.tsx        # out of scope (brief.md Frozen scope)
web/src/api/openapi.json                           # generated, unchanged
web/src/api/types.ts                               # generated, unchanged
```

**Structure Decision**: extend the existing target case in place. Observed facts the sequence builds on: `setPlaybackContinuity` (`:2762`) sets seekable ranges and the five values on the old element; `waitForFreshElement` (`:2770–2774`) waits for element identity to change and flushes passive effects; `expectPlaybackContinuity` (`:2776–2781`) asserts the five values; the target case rerenders with an unverified stream (`:3134`), waits for the fresh element (`:3135`), asserts `currentTime` is still 0 (`:3143`), makes the element seekable (`:3144`), dispatches `loadedmetadata` (`:3145`) and asserts continuity (`:3146`). In the hook, `onMetadata` (`:394–417`) seeks only when a pending seek exists and the target time is inside a seekable range, the listener attaches at `:434`, and `startDirectPlayback` calls `requestPlay(video)` at `:438` when the captured continuity was not paused; `requestPlay` (`:283–304`) calls `video.play()` and handles the returned promise, classifying autoplay denial and failure. No new file, type, layer or test project is required.

## Implementation Sequence

Nothing starts before Gate 1. The sequence is evidence first: no edit to either file is made before the ordered observation is recorded.

1. **Focused baseline and ordered observation.** Run the target case focused and record the baseline result. Instrument the observation so events on the old element and on the replacement element are distinguished; confirm replacement identity and that the `loadedmetadata` listener is attached on the replacement; dispatch `loadedmetadata` on the confirmed replacement; explicitly drive any actual asynchronous restoration prerequisite. Record whether complete continuity becomes observable on that same element and when, relative to the original assertion at `:3146`. A green baseline alone closes nothing.
2. **Branch decision, recorded as evidence.** If restoration completes and only the original assertion sampled early, go to step 3. If playback remains paused after the prerequisites are met, go to step 4. The recorded observation selects the branch; neither diagnosis is written as established beforehand.
3. **Early-sampling branch — test-only stabilization.** Synchronize the target case with the observed resumption using existing test facilities, keeping all five continuity assertions on the replacement element. `useBrowserPlayer.ts` stays untouched. Go to step 5.
4. **Restoration-race branch — regression first, then the minimal hook fix.** Capture a deterministic failing regression for the unmet restoration before any hook edit. Apply only the minimal restoration fix in `useBrowserPlayer.ts` that Q1 authorizes, with no change to `BrowserPlayer.tsx`, no new dependency and no broad rewrite. Go to step 5.
5. **Red–green sensitivity.** Withhold the resume effect and record that the target case fails; restore normal behavior and record that the same case passes with all five continuity checks. Commit only green checkpoints.
6. **Repeat budget and full gate.** Run 20 fresh focused executions of the target case on the final fix with zero failures, then one complete `scripts/run-web-gates.ps1` run with exit 0. Record the diagnosis, the event order, the red and green results, the focused count and the full-gate receipt.
7. **Gates, review and closing bar.** Apply the Phase 3 step 5 matrix, the Size M Risk, Standards and Spec axes, and the Q3 closing bar with at most two remediation rounds of up to two fix commits each; re-verify gates at the exact rebased Phase 5 PR head.

## Verification

- Focused case: the target `it` at `BrowserPlayer.test.tsx:3116–3146`, run on its own; 20 fresh executions with zero failures on the final fix.
- Ordered evidence record: baseline result; old-versus-replacement event order; replacement identity and metadata-listener readiness; `loadedmetadata` dispatched on the confirmed replacement; the prerequisite actually driven; whether complete continuity was observed and when relative to the original assertion.
- Red–green sensitivity: the case fails with the resume effect withheld and passes with it restored, with all five continuity checks.
- Continuity coverage: current time, `paused === false`, volume, muted and playback rate are still asserted on the replacement element; no sleep, no retry, no weakened assertion.
- Web gates: `scripts/run-web-gates.ps1` with exit 0, subcheck results reported as observed.
- Size M gate matrix: `./scripts/run-roslyn-analyzers.ps1`, `./scripts/run-cyclomatic-complexity.ps1`, `./scripts/run-jetbrains-inspectcode.ps1`, mutation applicability (`pwsh -NoProfile -File ./scripts/run-mutation.ps1` when production C# under `src/` changed), `./scripts/run-property-tests.ps1`, `./scripts/run-vulnerable-packages.ps1`, `dotnet format --verify-no-changes`, `dotnet test`. Record each command and its exit code; a scope-empty exit 2 is recorded as non-blocking `SKIPPED (scope-empty)` and never as a pass; a property-test exit 2 requires `propertyTests: opt-out — <reason>` in the task note; a gate that could not run is reported as `Could not run`. No threshold is lowered.
- Diff boundary: only `BrowserPlayer.test.tsx` and, under the Q1 condition, `useBrowserPlayer.ts` are edited; no dependency, layer, schema, API, `Features:LocalPlay`, secret or `Process.Start` change appears.
- Closing bar: the diagnosis and all Q2 receipts recorded; all three Size M axes present; zero open in-scope Critical, High, Medium or Low findings, each closed with fix evidence or an explicit allowed disposition and rationale; gates re-verified at the exact rebased Phase 5 PR head.

## Complexity Tracking

No constitution violations and no justified complexity exceptions.
