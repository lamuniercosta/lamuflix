# Feature Specification: Stabilize the BrowserPlayer recovery test for an ineligible bound source (diagnosis first)

**Feature Branch**: `feature/584-spec`

**Created**: 2026-12-09

**Status**: gate1: provisional

**Input**: Ticket DEV-584 (size M, `ui: none`, type bug); grill-closed `brief.md` (Q1–Q3); `CONCLUSIONS.md` (Q1 `7d6831e7`, Q2 `05d63e82`, Q3 `1e764954`); Maestri notes `DEV-584` and `recon-DEV-584`; `specs/PRODUCT.md` §§3–5; the live ticket description fetched with `scripts/get-task.ps1 DEV-584`. Quill invents no decision beyond the brief.

**Citation convention**: `recon-DEV-584` citations use the note's own line numbers: `:4–5` for the recorded pickup head and baseline, `:9` for the target case, `:10` for the test helpers, and `:12` for the hook. Ticket text is cited by paragraph of the live DEV-584 description, fetched at the drafting base. Owner rulings are cited as `brief.md` Q*n* and `CONCLUSIONS.md` Q*n*. Every code fact here comes from `recon-DEV-584` and carries that note's line: the target `it` `web/src/features/playback/BrowserPlayer.test.tsx:3116–3146` (`recon-DEV-584:9`); `waitForFreshElement` `:2770–2774` and `expectPlaybackContinuity` `:2776–2781` (`recon-DEV-584:10`); in `web/src/features/playback/useBrowserPlayer.ts`, `useBrowserPlayer` `:218`, `recoverElement` `:306–314`, and `onMetadata` `:394–439` with the metadata listener attached at `:434` and the `requestPlay(video)` call made from that block when continuity was not paused (`recon-DEV-584:12`). No other file detail is pinned; where Build needs one, it establishes it from the code at build time.

## Owner question — Gate 1

None. The ticket asks for a diagnosis and a stabilization inside the named test file while keeping resumed-playback coverage; Q1–Q3 add no delivery beyond that text and record no constitution departure. The conditional `useBrowserPlayer.ts` edit is a Charter §2.3 item 6 file-scope ruling already given by Patron (`CONCLUSIONS.md` Q1), not an owner checkbox. Ordinary owner Gate 1 remains **pending** until the user merges the Spec Kit PR.

## Clarifications

### Session 2026-12-09

- Q: Any remaining critical ambiguity for drafting? → A: None. Diagnosis-first scope and the conditional hook authorization (Q1), the ordered evidence sequence, the red–green sensitivity proof and the 20-run plus full-gate budget (Q2), and the closing bar, gate matrix and round cap (Q3) are settled in `brief.md` and `CONCLUSIONS.md`. No `[NEEDS CLARIFICATION]` marker appears in this spec. Any gap Quill cannot close from `brief.md` / `CONCLUSIONS.md` goes to `DRAFTING_RECEIPT.md` as `needs decision:`.

## What the User Will See *(mandatory)*

Nothing visible: this ticket stabilizes one existing frontend regression test and, only under the Q1 condition, corrects playback restoration inside an existing hook. No screen, control, label, route or data changes.

## Scope

**In scope** (`brief.md` Frozen scope and Build order; `CONCLUSIONS.md` Q1–Q3; ticket description paragraphs 1–4):

1. **Required delivery file**: `web/src/features/playback/BrowserPlayer.test.tsx`, target case `BrowserPlayer Phase 2 volume boost > recovers on a fresh native element when a bound source becomes ineligible` (`:3116–3146`). Full continuity coverage stays on the replacement element: current time, resumed playback (`paused === false`), volume, muted state and playback rate (`expectPlaybackContinuity` `:2776–2781`).
2. **Conditional delivery file**: `web/src/features/playback/useBrowserPlayer.ts`. A minimal restoration fix is authorized **only** after deterministic evidence proves restoration fails with its prerequisites satisfied (`CONCLUSIONS.md` Q1).
3. **Diagnosis**: determine whether the test samples the replacement element before playback restoration finishes, or whether playback restoration itself races (ticket paragraph 4; `brief.md` Q1). Both diagnoses stay open in this spec; neither is recorded as established.
4. **Evidence and receipts**: the ordered Q2 sequence — focused baseline with old-versus-replacement element event order, confirmed replacement identity and metadata-listener readiness, `loadedmetadata` dispatched on the replacement, any actual asynchronous restoration prerequisite driven explicitly, the observed continuity and its timing relative to the original assertion; red–green sensitivity against the resume effect; 20 fresh focused runs with zero failures; one complete `scripts/run-web-gates.ps1` run with exit 0.

**Out of scope**:

- `web/src/features/playback/BrowserPlayer.tsx`, unrelated tests and unrelated playback paths (`brief.md` Frozen scope).
- Test retries as remediation, fixed wall-clock sleeps, weaker assertions, deletions, broad rewrites (`brief.md` Frozen scope; `CONCLUSIONS.md` Q2).
- Any new NuGet or npm dependency, project, top-level folder, architectural layer, database schema change, public API shape, `Features:LocalPlay`, secret or `Process.Start` change (`brief.md` Frozen scope; `specs/PRODUCT.md` §5 items 1–5; `recon-DEV-584:16–17`).
- Anything else is a follow-up issue, not a finding in this round. Patron routes Critical/High findings, broken behavior or user-requested follow-ups to Rigger for ticketing; other out-of-scope observations are recorded as "noted, no ticket" (`brief.md` Frozen scope; `CONCLUSIONS.md` Q3).

**Precedence**: the ticket text is approved authority (`specs/PRODUCT.md` §3); `brief.md` Q1–Q3 and `CONCLUSIONS.md` govern plan boundaries. The Spec Kit PR remains `specs/**` only. Quill invents no decisions.

**Dependencies**: none beyond the existing web test tooling. The initial diagnostic baseline is taken at the recorded pickup head `060f926f`, the head the recon records (`recon-DEV-584:4–5`). `1e764954` is the drafting base, three grill-ruling commits above the pickup head, and is not the baseline. Before delivery edits, compare the target case and restoration path at pickup with the pre-edit Build head after the main drift check. If that path or its behavior differs, repeat the baseline and ordered observation on the pre-edit Build head, record both SHAs, and base the diagnosis on the refreshed evidence.

## Domain vocabulary *(spec-local restatement of ticket, brief and observed code meanings only)*

**Bound source becomes ineligible**
The change to an unverified stream that makes the bound source ineligible, so the player swaps in a fresh native video element (`recon-DEV-584:9`).
_Avoid_: treating it as a new playback path; editing `BrowserPlayer.tsx`

**Replacement element**
The fresh `HTMLVideoElement` the player renders after the swap, obtained after `waitForFreshElement` has confirmed the element identity changed and effects have flushed (`BrowserPlayer.test.tsx:2770–2774`; `recon-DEV-584:10`).
_Avoid_: asserting on the stale element; dispatching `loadedmetadata` on the old element

**Playback continuity**
The five values carried from the old element to the replacement: `currentTime`, `paused`, `volume`, `muted`, `playbackRate`, seeded on the old element and asserted on the replacement by the test's continuity helpers (`expectPlaybackContinuity` `:2776–2781`; `recon-DEV-584:10`).
_Avoid_: dropping or weakening any of the five; asserting a subset and calling it continuity

**Restoration prerequisite**
Whatever the production path actually requires before continuity is observable on the replacement element. `recon-DEV-584:12` records only that `onMetadata` processes a pending seek, reapplies volume, mute and rate, and calls `requestPlay(video)` when the captured continuity was not paused, with the metadata listener attached at `:434`. Which prerequisite is actually in play is for Build to establish from the ordered observation (`brief.md` Build order 1).
_Avoid_: assuming which prerequisite is missing; driving a prerequisite the production path does not use; treating a re-listed helper detail as a substantiated fact

**Early sampling**
The diagnosis in which restoration completes but the original assertion reads the element before the resume is observable (ticket paragraph 4).
_Avoid_: recording it as established before the ordered evidence exists

**Restoration race**
The diagnosis in which the replacement element still fails to resume after its real prerequisites are satisfied (ticket paragraph 4).
_Avoid_: recording it as established before a deterministic failing reproduction exists

## User Scenarios & Testing *(mandatory)*

### User Story 1 - The flaky recovery case is diagnosed and stabilized (Priority: P1) 🎯 MVP

The web CI case `recovers on a fresh native element when a bound source becomes ineligible` stops failing intermittently, and the recorded evidence says which of the two ticket diagnoses is true.

**Why this priority**: The ticket's whole ask is to determine which diagnosis holds and to stop the intermittent failure while keeping resumed-playback coverage (ticket paragraphs 1–4).

**Independent Test**: the focused Vitest case in `web/src/features/playback/BrowserPlayer.test.tsx:3116–3146`, run on its own, with the recorded event order and the recorded diagnosis.

**Acceptance Scenarios**:

1. **Given** the focused case at the applicable pre-edit baseline and no delivery edit yet committed to either approved file, **When** it is run with the ordered Q2 observation in place, **Then** the events on the old element and on the replacement element are distinguished and recorded, the replacement identity is confirmed, and the metadata listener is confirmed attached in the same synchronous turn immediately before `loadedmetadata` is dispatched. The ordered observation precedes every delivery edit.
2. **Given** a replacement element with its real restoration prerequisites driven explicitly, **When** continuity is observed on that same element, **Then** the observation records all five values — current time, `paused === false`, volume, muted, playback rate — and records when they became observable relative to the original assertion.
3. **Given** restoration completes and only the original assertion sampled early, **When** the target case is changed, **Then** it is synchronized with the observable resume condition using existing test facilities, with no fixed wall-clock sleep, no retry and no weakened assertion.
4. **Given** playback remains paused after the prerequisites are met, **When** the diagnosis is recorded, **Then** a deterministic failing regression exists before any `useBrowserPlayer.ts` edit, and the edit is the minimal Q1-authorized restoration fix.
5. **Given** the final state of the case, **When** test-side control suppresses only the replacement element’s play/resume effect, **Then** the case fails at the resumed-playback check while the other four restored values are recorded. After removing that control, the same case passes with all five checks.

---

### User Story 2 - Nothing that already works regresses (Priority: P2)

The rest of the BrowserPlayer suite and the whole web gate stay green on the delivery head.

**Why this priority**: The ticket requires the full web suite to be verified (ticket paragraph 4), and Q2 requires one complete `scripts/run-web-gates.ps1` run with exit 0.

**Independent Test**: the full web suite through `scripts/run-web-gates.ps1`.

**Acceptance Scenarios**:

1. **Given** the delivery head, **When** `scripts/run-web-gates.ps1` runs, **Then** it exits 0 and its subcheck results are reported as observed.
2. **Given** the final fix, **When** the focused case is executed 20 fresh times, **Then** zero executions fail.
3. **Given** the diff, **When** it is reviewed, **Then** no file outside the required and the Q1-conditional file is edited, and no dependency, layer, schema, API, `Features:LocalPlay`, secret or `Process.Start` change appears.

### Edge Cases

- **A green baseline alone**: it establishes neither diagnosis; the ordered observation and the red–green sensitivity proof are still required (`CONCLUSIONS.md` Q2).
- **Intermittent pass/fail on main**: the ticket documents both outcomes on main; a single passing run is not evidence of a fix (ticket paragraph 3; `recon-DEV-584:6`).
- **Restoration completes later than the original assertion**: the case is synchronized to the observable resume condition, not to a sleep.
- **Restoration never completes with prerequisites satisfied**: a deterministic failing regression is captured first; only then is the Q1-authorized hook fix applied.
- **The pending-seek path**: `onMetadata` processes a pending seek (`recon-DEV-584:12`), so the evidence must state which prerequisite was actually in play rather than assume one.
- **When resumption becomes observable**: the hook requests play from `onMetadata` when continuity was not paused (`recon-DEV-584:12`); the evidence records when resumption became observable instead of assuming a timing.
- **A change that would be needed outside the two files**: work stops and returns to Patron for a fresh ruling (`CONCLUSIONS.md` Q1 scope boundary).

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: The target case in `web/src/features/playback/BrowserPlayer.test.tsx:3116–3146` MUST keep full continuity coverage on the replacement element: current time, resumed playback (`paused === false`), volume, muted state and playback rate.
- **FR-002**: Build MUST record which of the two ticket diagnoses holds — early sampling or a restoration race — and MUST NOT record either as established before the ordered Q2 evidence exists.
- **FR-003**: Build MUST capture the focused baseline and distinguish events on the old element from events on the replacement element, confirm replacement identity and metadata-listener readiness, dispatch `loadedmetadata` on the confirmed replacement, and explicitly drive any actual asynchronous restoration prerequisite (`brief.md` Build order 1). Reconfirm the replacement identity and listener readiness immediately before dispatch, in the same synchronous turn with no intervening await. Apply the baseline refresh rule in Dependencies if the path or behavior differs.
- **FR-004**: Build MUST record whether complete continuity is observed and when, relative to the original assertion (`brief.md` Build order 2). Record the play request outcome alongside paused state, including settlement, rejection, or that no promise outcome was observable. Observe any rejection in the probe so its outcome is distinguishable from a timing failure.
- **FR-005**: If restoration succeeds and sampling was early, the target case MUST be synchronized with the observed resumption using existing test facilities. Wait for `paused === false` on the confirmed replacement with the existing async test facility. Record the condition and effective timeout. The identity wait only establishes replacement and effect flushing.
- **FR-006**: If playback remains paused after the prerequisites are met, Build MUST capture a deterministic failing regression BEFORE any `useBrowserPlayer.ts` change, and that change MUST be the minimal restoration fix authorized by Q1.
- **FR-007**: Build MUST prove resume sensitivity in the target case (`brief.md` Build order 3). In the target test, temporarily suppress only the replacement element’s play/resume effect using test-side control. Keep metadata handling and restoration of current time, volume, muted state and playback rate active. Record a red specifically at the `paused === false` check or its wait, and record the other four observed values against their expectations. Remove the temporary suppression and record the same case green with all five checks. Repeat the branch-specific diff check after cleanup.
- **FR-008**: Build MUST pass 20 focused runs in separate Vitest processes on the final fix, then run `scripts/run-web-gates.ps1` once with exit 0 (`brief.md` Build order 4). Return to diagnosis if a focused run fails.
- **FR-009**: Build MUST record the diagnosis, the event order, the red and green results, the focused count and the full-gate receipt (`brief.md` Build order 4). Include the effective worker and seed configuration, each focused invocation and exit code, and the test-side suppression and cleanup.
- **FR-010**: Only green checkpoints may be committed during the web TDD loop (`brief.md` Build order 3; `CONCLUSIONS.md` Q2).
- **FR-011**: The stabilization MUST NOT use fixed wall-clock sleeps, test retries as remediation, weaker assertions, deletions or broad rewrites.
- **FR-012**: `web/src/features/playback/BrowserPlayer.tsx`, unrelated tests and unrelated playback paths MUST NOT be edited.
- **FR-013**: No new NuGet or npm dependency, project, top-level folder, architectural layer, database schema change, public API shape, `Features:LocalPlay` change, secret handling or `Process.Start` use MAY be introduced (`specs/PRODUCT.md` §5 items 1–5).
- **FR-014**: An out-of-scope observation MUST NOT become an in-round finding. Critical/High findings, broken behavior and user-requested follow-ups go to Patron for ticketing through Rigger; anything else is recorded as "noted, no ticket" (`CONCLUSIONS.md` Q3).
- **FR-015**: The closing bar MUST require the diagnosis and all Q2 receipts, passing applicable gates, all three Size M axes (Risk, Standards, Spec), and zero open in-scope Critical, High, Medium or Low findings, each closed with fix evidence or an explicit allowed disposition and rationale.
- **FR-016**: Review and remediation MUST be capped at two rounds with at most two fix commits per round; if the closing bar is unmet at round two, the round is reported blocked; genuinely new third-round findings go to the user's PR review (`CONCLUSIONS.md` Q3).
- **FR-017**: The Phase 3 step 5 gate matrix MUST be applied, including Roslyn, complexity, InspectCode, mutation applicability, property tests, vulnerable packages, format, .NET tests and the required web gates. A tool-emitted scope-empty exit 2 MUST be recorded as non-blocking `SKIPPED (scope-empty)` and never as a pass; a property-test exit 2 requires `propertyTests: opt-out — <reason>` in the task note.
- **FR-018**: Gates MUST be re-verified at the exact rebased Phase 5 PR head.
- **FR-019**: If the work needs any change outside the required file and the Q1-conditional file, or any item on the `specs/PRODUCT.md` §5 care list, work MUST stop and return to Patron for a fresh ruling.
- **FR-020**: Production or test work MUST NOT begin before Gate 1.

### Key Entities *(include if feature involves data)*

- **Target case**: the single `it` at `BrowserPlayer.test.tsx:3116–3146`.
- **Playback continuity**: the five values asserted by `expectPlaybackContinuity`.
- **Replacement element**: the fresh native video element after the source swap.
- **Diagnosis**: one of early sampling or restoration race, recorded from the ordered evidence.
- **Receipt**: the recorded diagnosis, event order, red/green results, focused count and full-gate result.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: 20 of 20 fresh focused executions of the target case pass on the final fix.
- **SC-002**: `scripts/run-web-gates.ps1` exits 0 on the delivery head, with subcheck results reported as observed.
- **SC-003**: The recorded evidence names exactly one diagnosis, with the event order on the old and replacement elements and the timing of observable continuity relative to the original assertion.
- **SC-004**: The sensitivity receipt shows the resume check failing under test-side play suppression, the other four restored values observed against their expectations, all five checks passing after cleanup, and the final diff within the selected branch’s boundary.
- **SC-005**: If `useBrowserPlayer.ts` is edited, a deterministic failing regression was captured before that edit and the edit is minimal and confined to restoration.
- **SC-006**: The diff touches no file other than `BrowserPlayer.test.tsx` and, under the Q1 condition, `useBrowserPlayer.ts`; no dependency, layer, schema, API, `Features:LocalPlay`, secret or `Process.Start` change appears.
- **SC-007**: The target case still asserts current time, `paused === false`, volume, muted and playback rate on the replacement element, with no sleep, no retry and no weakened assertion.
- **SC-008**: At the closing bar there are zero open in-scope Critical, High, Medium or Low findings, each closed with evidence or an explicit allowed disposition with rationale, across all three Size M axes.
- **SC-009**: Every applicable gate result is recorded with its command and exit code; a scope-empty exit is recorded as `SKIPPED (scope-empty)` and never as a pass, and a gate that could not run is reported as `Could not run`.

## Assumptions

- No Patron taste ruling was needed and `brief.md` records no assumption; `specs/DEV-584/ASSUMPTIONS.md` is therefore not written. The three grill questions were used (`brief.md` Review and gate closing bar; `DEV-584` note line 4).
- Code facts are taken from `recon-DEV-584` alone and carried as given, not assumed: the target case and the two continuity/wait helpers sit at the lines that note records (`recon-DEV-584:9–10`); `onMetadata` processes a pending seek, reapplies volume, mute and rate, and calls `requestPlay(video)` when continuity was not paused, with the listener attached at `:434` (`recon-DEV-584:12`). No further line pin, helper detail or promise behaviour is asserted.
- Standing gate semantics are preserved: a scope-empty exit is reported with the pipeline's skip vocabulary and never as a pass, and a gate that could not run has not passed.
