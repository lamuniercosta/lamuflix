# DEV-590 grill conclusions

## Q1. Empty and invalid batch requests

**Keel.** What should anchor the response contract when there are no non-empty batches, including the existing TMDb-disabled or missing-key short circuit? I recommend serving {batch: 1, cards: []} for every valid request in that case and validating an explicitly invalid batch first, so 400 applies consistently. Keep the ticket-approved 1-based default, envelope and wrap for non-empty results (recon-DEV-590 lines 52 and 66). This makes served batch authoritative and preserves the empty row behavior through the body shape.

**Patron.**

[from Patron] DEV-590 Q1 ruling: CONFIRMED - anchor the empty case on {batch: 1, cards: []} for every valid request, and validate an explicitly invalid batch before any empty/short-circuit return so 400 applies consistently.
Basis:
- Ticket Scope item 2 (recon-DEV-590 line 52): batch is 1-based default 1, response is {batch, cards} where batch is the batch actually served, and a request past the last non-empty batch wraps to batch 1; with zero non-empty batches the only served batch consistent with that rule is 1.
- Ticket Done-when (recon-DEV-590 line 66): invalid batch (0, negative, non-number) returns 400, with no exception for TMDb-disabled or missing-key state, so validation precedes the short-circuit.
- Recon line 12: the existing TMDb-disabled/missing-key short-circuit returns empty today; mapping it to {batch: 1, cards: []} preserves the empty row behaviour through the ticket-approved envelope instead of inventing a distinct empty shape.

---

## Q2. Admission stopping rule and evidence budget

**Keel.** What is the stopping rule for admission under the existing evidence budget? I recommend walking the same deterministic ranking and checking only candidates that can affect batches through requested N, assigning each admitted title to the earliest eligible batch; stop when N is full (all earlier batches are then full) or the ranking is exhausted. Skip unresolved or otherwise inadmissible evidence and keep scanning where permitted by the unchanged DEV-571 per-request and shared daily limits. Return short N if non-empty; if N is empty after the scan, wrap using batch 1 built on the same pass and budget. Preserve the current batch-1 admission work and exact output, reuse the existing selection and evidence path, and avoid allocating from raw N. Add a focused test for deferral and one for a very deep out-of-range request. Basis: recon-DEV-590 lines 9-11, 46-53 and 64-66. Is this the plan for the backend?

**Patron.**

[from Patron] DEV-590 Q2 ruling: CONFIRMED - that is the backend admission plan.
Basis:
- Recon lines 9-11 and ticket Scope item 1 (recon lines 46-50): keep the existing deterministic ranking and selection/evidence path, partition by earliest eligible batch (fewer than 20, no same TMDb collection in that batch), one batch only per title, and batch 1 must equal todays row exactly (line 51).
- Ticket Scope item 3 (recon line 53): DEV-571 per-request ceiling and shared daily allowance apply per request unchanged and a deep batch may come back short; so skip unresolved/inadmissible titles and keep scanning only within that unchanged budget, never raise it or re-spend it on a second pass.
- Stopping and wrap: stop when requested batch N reaches 20 or the ranking/budget is exhausted; if N is empty after that single pass, serve batch 1 built on the same pass and budget per the wrap rule at recon line 52. Do not size any allocation from raw N, so a very deep out-of-range request costs no batch-proportional memory or extra evidence work. Add the two focused tests named: deferral does not break the partition and may leave N short (line 65), and a very deep out-of-range request wraps without raw-N allocation.

**Patron (Phase 2 plan challenge, Q2 parity clarification).**

[from Patron] DEV-590 Q2 clarification: APPROVED AS CLARIFIED - run the legacy batch-1 selection/evidence priority before any later-batch-only evidence spend, even on deep/wrap requests; the earlier parenthetical that all earlier batches must be full when N fills is removed and imposes no requirement.
Basis:
- Recon lines 46-53 and 51: ticket partition walks the ranking in order, batch 1 must equal today's row exactly, and the DEV-571 ceiling applies unchanged; recon lines 131-137 show the current one-pass budget (capped at 20, EfRecommendationCandidateSource.cs:143-157,174-202; OutsideLibraryEvidenceBudget.cs:7-53) would let later-batch-first spending change batch 1, so batch-1 priority is the parity-preserving order.
- One forward ranking traversal with a single budget: retain, in rank order before the suffix, ranked prefix candidates skipped only because their TMDb collection is already represented in batch 1, for later earliest-eligible placement; never re-resolve failed/inadmissible candidates. Once batch 1 is settled, continue earliest-eligible placement for later batches; cached/local evidence remains usable under exhaustion and there is no second pass (recon lines 9-11, 53, 64-66).
- A cold later batch may be short (ticket line 53 / recon line 53); add a cold-budget collision regression proving the same batch-1 cards on a deep wrap request.

---

## Q3. Page state and batch navigation

**Keel.** How should page state behave while fetching or wrapping? I recommend that a fresh page mount starts at batch 1, Show different picks requests the last successfully served batch plus one, and the response becomes the source for the indicator and next click. Key requests by batch, reconcile a wrapped response to the batch-1 key without an extra wrap request, and refetch the served batch after a choice. Disable advancing while a request is pending, keep prior cards and indicator on a failed advance so another click retries the same request, and keep the existing hidden-empty-section behavior. Show the button when the row is visible even if it turns out to have a single batch, since the response has no total. This keeps the button and indicator from getting ahead of the cards and keeps all state page-local. Basis: recon-DEV-590 lines 13 and 52-60. Do you confirm this web interaction model?

**Patron.**

[from Patron] DEV-590 Q3 ruling: CONFIRMED - adopt that web interaction model; log the non-ticket interaction details below as [assumed] taste rulings in ASSUMPTIONS.md.
Basis:
- Ticket Scope item 4 (recon lines 55-59): button next to the TMDB credit, indicator from batch 2 only, batch in page state only with every page load at batch 1, React Query key includes the batch, and a choice click refetches the batch being viewed; Scope item 5 and API wrap (lines 52, 60) make the served batch in the response authoritative for indicator and next request.
- Assumed details accepted: advance requests last successfully served batch plus one, a wrapped response is reconciled to the batch-1 key with no extra wrap request, advancing is disabled while pending, and a failed advance keeps prior cards and indicator so the next click retries the same batch.
- No total exists in the {batch, cards} envelope (line 52), so the button stays visible whenever the row itself is visible even for a single-batch result, and the existing hidden-empty-section behaviour is unchanged (recon line 13 baseline).

---

## Q4. Frozen scope, file envelope and build order

**Keel.** Do you approve the frozen implementation plan? Use only the ticket-named production files and regenerated OpenAPI/types (recon-DEV-590 lines 77-86), plus focused changes in the existing recommendation tests, web tests and row e2e. Keep the current architecture, dependencies, schema and playback boundaries. If a direct caller outside that envelope genuinely needs an edit, return for a cited ruling before changing it. Plan in this order: Gate 1 and DEV-589 merge before build; establish post-merge batch-1 baseline and add partition, evidence and invariant tests; implement selection and carry the result through query/handler, source and endpoint; prove real response JSON, then regenerate OpenAPI and TypeScript; wire page state and current-batch choice refetch with web tests; run both row e2e cases and gather home-library evidence for batches 1–3. Preserve ticket exclusions at lines 71-75 and keep quotas fixed. DEV-588 choice integration is an existing ticket requirement, and the no-ui tag means skip Palette. This places contract and ranking evidence ahead of consumers. Basis: recon-DEV-590 lines 42-69, 71-86 and 92-94, task-pipeline Phase 2 and Phase 3.

**Patron.**

[from Patron] DEV-590 Q4 ruling: APPROVED - the implementation plan is frozen as proposed.
Basis:
- Ticket Where it lands (recon lines 77-86) names the production files plus regenerated OpenAPI and generated web types, and recon lines 31-33 confirm no new dependency, schema, LocalPlay, secrets or Process.Start change; any genuinely needed edit outside that envelope returns to Patron for a cited ruling before it is made.
- Ticket sequencing (recon lines 92-94) requires DEV-589 merged first, and the Done-when list (lines 64-69) fixes the partition, API, web and e2e evidence in the stated order, with exclusions at lines 71-75 and unchanged quotas at line 53 preserved.
- Order confirmed: Gate 1 and DEV-589 merge before build, batch-1 baseline and partition/evidence/invariant tests first, then selection through query/handler, source and endpoint, real response JSON before regenerating OpenAPI/types, then page state and current-batch choice refetch, row e2e cases and batches 1-3 home-library evidence. No Palette pass for the no-ui tag.

**Patron (Phase 2 plan challenge, Q4 narrow file-envelope extension).**

[from Patron] DEV-590 Q4 extension: APPROVED - the narrow additions below are inside the frozen envelope; all other outside-envelope callers remain subject to the original Q4 return-for-ruling rule.
Basis:
- Recon lines 118-122 prove direct dependencies: src/LamuFlix.Api/HandlerRegistration.cs:82 registers the exact generic handler result (generic result DI wiring only); web/src/mocks/fixtures.ts:278,481 and web/src/mocks/handlers.ts:50 carry the card-array fixture/JSON, with affected current mock/page tests; web/e2e/zz-dev561-outside-library.e2e.ts:16,44-47,110 and zz-dev571-outside-library.e2e.ts:16,49-52,65 are direct envelope consumers/mocks - update those consumers/mocks and retain their row assertions.
- tests/LamuFlix.IntegrationTests/Snapshots/OpenApiContractTests.DriftMatchesCommittedBaseline.verified.json is approved only via the existing Verify refresh (recon lines 124-126, OpenApiContractTests.cs:34-36,1100,1115); ticket lines 52, 59, 68 and 77-86 require the new {batch, cards} contract, generated OpenAPI/types, current-batch choice refetch, and the existing row e2e to keep passing.
- No change to web/e2e/run.mjs: recon line 122 shows only seeding/invocation at :708,1259, so API response coupling is not established; any run.mjs change needs separate cited authorization. Keep the transport DTO in the ticket-named endpoint file (RecommendationEndpoints.cs), with the existing Core query/handler carrying a separate Core result - no new layer or file.

---

## Q5. Delivery closing bar and grill closure

**Keel.** Do you approve the delivery closing bar and close the grill? I recommend two review rounds with at most two fix commits each, and no unresolved verified in-scope finding through Low across Sentry, Ledger and Compass. Send any above-bar survivor at the cap to Patron for disposition. Require the size-M backend and web gates on the delivery head (including applicable mutation and partition property tests), regenerated API contract, both row e2e results, home-library batches 1–3 evidence, and hosted checks at the merge bar. Use the pipeline rules for gate verdicts and follow-ups. Basis: ticket Done when, task-pipeline Phases 3–5, and agent-pipeline Loop Discipline.

**Patron.**

[from Patron] DEV-590 Q5 ruling: APPROVED - the delivery closing bar is set as proposed and the grill is closed.
Basis:
- Ticket Done-when (recon lines 64-69) fixes the required partition, deferral, API, web and e2e evidence plus batches 1-3 on the home library, all of which the bar requires on the delivery head with the regenerated API contract.
- Bar: two review rounds, at most two fix commits each, no unresolved verified in-scope finding through Low across Sentry, Ledger and Compass; any above-bar survivor at the cap returns to Patron for disposition, and follow-ups and gate verdicts follow the pipeline rules (exit 2 is SKIPPED/SKIP or NOT APPLICABLE, never PASS).
- Size-M backend and web gates on the delivery head, including applicable mutation and partition property tests, plus hosted checks at the merge bar, are required before awaiting-merge is reported.


## Phase 2 plan challenge adjudication

Challenge baseline: `feature/590-spec` at `5eec4f0287f6902211244dad9f264b52c46cb6f4`. The plan and tasks are present in the named worktree. Source evidence is `recon-DEV-590`, including Wisp’s follow-up at lines 114–137. Patron recorded the Q2 and Q4 clarifications in `a14e50d5`. The dispositions below apply to the design and task commitments.

| Axis and finding | Disposition | Ruling and basis |
|---|---|---|
| Sentry F1 (High) | Accept, closure verified | The files were absent during the original Risk read. DEV-590 note line 32 records their restoration, and the current worktree contains readable plan and tasks. The checks for F2–F7 below use those artifacts. |
| Sentry F2 (Medium) | Accept | T009 will parse the raw optional query with the adjacent invariant integer conventions and reject malformed, repeated, blank, nonpositive or out-of-range values through the existing `BadHttpRequestException` mapping before any shortcut (recon 119, 128–129, Q1, Principle V). T010 already requires real JSON, `traceId` and the three configuration states. Add the parser edges and preserve separate decorator 422 validation. |
| Sentry F3 (Medium) | Accept | T004–T005 will exercise `int.MaxValue` on a fixed small pool with bounded realized-batch workspace or allocation evidence and an observed single evidence pass. Use a collection membership set per realized batch and return the retained first batch on wrap. Existing ordinary wrap and invalid-input tests cover the other boundaries. A second near-maximum value or an elapsed-time-only check adds little coverage. Q2 and recon 46–53, 64–66, 131–137 govern. |
| Sentry F4 (Medium) | Accept | Apply the existing atomic shared allowance and per-request budget to each request. On exhaustion, continue cached/local evaluation and serve 200 with the nonempty requested batch, possibly short, or serve retained batch 1 if empty. T004/T008 cover this path and T014–T015 cover duplicate pending advance and overlapping choice refetch. Recon 131–134 already establishes concurrent allowance enforcement and coverage. A new throttle or global source serialization would change behavior without a quota gap. |
| Sentry F5 (Medium) | Accept | T014–T015 already cover failure retry, wrap and next batch. Add a seeded batch-1 cache overwrite assertion and an explicit overlap test with controlled completion order. Commit served batch and cards from the same response. A refetch for an earlier view may update its own cache, while only the current view’s response can update displayed state. Keep the wrapped result authoritative even if an earlier request shares its cache key. Basis is Q3 and recon 52, 55–60, 121. |
| Sentry F6 (Low) | Accept | Use an exhaustible navigation fixture in T017 to show different picks, then wrap to batch 1, clear the indicator and request batch 2 again. Keep the single-batch case at component level in T015. This covers the smoke scenario and ticket lines 60, 67–68 without duplicating the single-batch setup in a browser. |
| Sentry F7 (Low) | Accept, record only | Array-to-object is a breaking endpoint contract (recon 52, 90, 118–126). Ship the API, generated contract, web and known fixtures as one delivery change. The ticket supplies the new envelope, and there is no compatibility-mode or legacy-shape rejection requirement. |
| Ledger L-1 (High) | Accept, closure verified | Plan and tasks were missing during the original Standards read. Both are present at the reviewed worktree path, as recorded in DEV-590 note line 32. Review of their task commitments is included in L-2–L-4. |
| Ledger L-2 (Medium) | Accept | T009–T012 will declare 200 with the API DTO and 400 ProblemDetails in generated OpenAPI. Reuse the existing exception-to-ProblemDetails mapping so runtime and metadata agree. Keep a Core result separate from the transport DTO in the named endpoint file, per Q4. Recon 118–120, 128–129 and Principle V support this, without requiring a particular typed-results union. |
| Ledger L-3 (Medium) | Accept | Task the approved DI, test and fixture consumers explicitly. Audit endpoint consumers in the affected diff and known paths before closing the contract work, then verify generated OpenAPI and TypeScript in order. Keep endpoint precheck at 400 and decorator validation at 422. Recon 118–129 and Q4 authorize this compatibility work. An additional automated grep gate is unnecessary. |
| Ledger L-4 (Low) | Accept | T003–T008 will prove partition invariants, bounded per-batch state and preserved batch-1 evidence priority. Use normal Core query validation for the positive invariant, with coverage, and reuse placement rules across existing paths as applicable. The plan need not mandate a new value type, duplicate constructor guard or an abstraction. The project’s mutation-safety and testing rules already govern. Q2 and recon 9–11, 131–137 support the cold-budget parity regression. |
| Compass 1 (High) | Accept | T007 must update the DI generic result in `src/LamuFlix.Api/HandlerRegistration.cs:82` with the Core handler signature (recon 118–120). Patron’s Q4 extension approves that targeted edit. |
| Compass 2 (High) | Accept | T017 must adapt the direct response helpers and mocks in both DEV-561 and DEV-571 e2e files to the generated envelope and retain and run their existing row assertions (recon 106–109, 122 and Q4). T018 still covers the separate For You e2e. |
| Compass 3 (Medium) | Accept | T011 must refresh the exact OpenAPI Verify baseline through its normal workflow. Phase 3 must adapt the identified MSW fixture/handler and affected page/mock tests, honoring generated contract ownership (recon 121, 124–126 and Q4). |
| Compass 4 (Low) | Accept | List the worktree’s concrete spec, plan and tasks paths in plan documentation. Keep resolved private plan/task copies synchronized for the harness. |

All 15 findings have dispositions. These rulings add no ticket-scope change or constitution departure under §2.3. Owner Gate 1 and the DEV-589 delivery merge remain prerequisites for implementation.

### Freeze verification

Read-only cross-artifact review found coverage for FR-001–FR-013 and SC-001–SC-006 across T001–T020. Verified the Q2 early stop and cold-budget parity regression, Q4 direct consumer and snapshot tasks, 400 ProblemDetails contract, overlapping choice refetch and wrap tests, and the delivery evidence order. The worktree plan and tasks match the resolved private copies byte for byte.

**Freeze-ready.** Owner Gate 1 and the DEV-589 delivery merge are pending. Implementation and delivery gates were outside this planning review.
