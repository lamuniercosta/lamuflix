# DEV-590 — Not in your library yet batches and Show different picks

## Evidence and sequencing

Size M, no `ui:` tag. Plan against `feature/590-spec` at `5eec4f0287f6902211244dad9f264b52c46cb6f4` in `[historical-development-root]/LamuFlix.worktrees/feature-590-spec`. Authority for scope and acceptance is the ticket reproduced in `recon-DEV-590` lines 38–94. Code baseline and test inventory are in lines 8–29. Patron's complete rulings follow below and are recorded in [CONCLUSIONS.md](CONCLUSIONS.md). See [ASSUMPTIONS.md](ASSUMPTIONS.md) for the taste decisions.

Quill drafts the spec, plan and tasks from this brief. Keel analyzes them read-only, and size-M plan challenge precedes provisional Gate 1. Build begins after owner Gate 1 and the DEV-589 delivery merge. DEV-589's merge is a sequencing prerequisite because it changes the same ranking code. Establish current-row parity against that post-merge baseline. The no-`ui:` classification means no Palette design artifact is required.

## Frozen scope

- Partition the full deterministic post-floor, choice-excluded and library-excluded ranking into batches of up to 20. Admit each title at most once, to the earliest batch with room and without that TMDb collection. Titles with no collection use the earliest batch with room. Preserve exact batch-1 parity in order and content. Within each collection, titles appear across batches in ranking order.
- Serve `GET /api/recommendations/not-in-library` with optional 1-based `batch`, default 1. Return the actual served batch and cards as `{ "batch": n, "cards": [...] }`. Wrap a request past the last non-empty batch to batch 1. For zero non-empty batches, serve batch 1 with empty cards, including when TMDb is disabled or the key is missing. Validate invalid input first and return 400 for 0, negative or non-number input. The API shape is authorized in the ticket, including regeneration of the web contract.
- Keep the DEV-571 per-request OMDb ceiling and shared daily allowance. A cold deep request may defer unresolved titles and yield a short batch. Wrap using the batch 1 already built on the same pass.
- Add **Show different picks** next to the TMDB credit and display **Batch 2** and subsequent served batch numbers. Start at batch 1 on every page load, key React Query by batch and use the served batch for the indicator, subsequent advances and DEV-588 choice refetch. Refetch the viewed batch for backfill.
- Exclude automatic shuffle, randomness, remembered batch across visits, series-wide hide and TMDb page 2. Keep the current architecture, dependencies, schema, quota and playback boundaries.

## Implementation and task order

1. Establish post-DEV-589 batch-1 baseline and add focused selection, admission evidence and property tests. Walk the ranking once through the requested batch, reusing the admission path. Skip inadmissible or deferred evidence within the unchanged limits. Protect legacy batch-1 evidence priority before spending budget on later-batch-only candidates, even on a deep request. Retain the ranked prefix skipped only for a represented batch-1 collection, process that prefix before the suffix for later placement, and never revisit failed evidence. Continue cached/local evaluation on live-budget exhaustion. Stop when the requested batch is full or available ranking and admissible evidence are exhausted. Allocate only for batches reached by admitted titles. See the Q2 challenge ruling in CONCLUSIONS.md.
2. Thread requested batch and served result through the Core query/handler and the infrastructure candidate source. Bind and validate the input at the endpoint and prove the actual response JSON. Regenerate OpenAPI and then TypeScript from the C# response contract with the existing generation workflow.
3. Implement the page state and query-key changes using generated types. Apply the confirmed loading, retry and wrap behavior. Exercise choice mutation refetch against the current served batch.
4. Preserve the existing row e2e and add navigation e2e. Collect home-library evidence of batches 1–3 for the delivery PR. Use the connected Test URLs portal for browser-based testing and keep it within the authorized test-system URLs.

## File envelope

- `src/LamuFlix.Core/Features/Recommendations/OutsideLibraryCollectionSelection.cs` and `GetOutsideLibraryRecommendationsQuery*.cs` in the same directory.
- `src/LamuFlix.Infrastructure/Persistence/EfRecommendationCandidateSource.cs` and `src/LamuFlix.Api/Endpoints/RecommendationEndpoints.cs`.
- `web/src/features/for-you/OutsideLibrarySection.tsx`, `web/src/features/for-you/outsideLibraryApi.ts`, and regenerated `web/src/api/openapi.json` and `web/src/api/types.ts`.
- Targeted existing recommendation test suites, including `OutsideLibraryCollectionSelectionTests.cs`, `GetOutsideLibraryRecommendationsQueryHandlerTests.cs`, relevant evidence tests and `OutsideLibraryRecommendationEndpointTests.cs`, plus focused web and row e2e tests. See `recon-DEV-590` lines 16–29 for the inspected test inventory. Return for a cited ruling before changing a direct caller outside the approved envelope.

- Patron’s Q4 challenge ruling also approves `src/LamuFlix.Api/HandlerRegistration.cs` for generic result wiring, `web/src/mocks/fixtures.ts` and `web/src/mocks/handlers.ts` with their affected current mock/page tests, both `zz-dev561-outside-library.e2e.ts` and `zz-dev571-outside-library.e2e.ts` direct response consumers/mocks, and the existing Verify refresh of `tests/LamuFlix.IntegrationTests/Snapshots/OpenApiContractTests.DriftMatchesCommittedBaseline.verified.json`. Keep the transport DTO in `RecommendationEndpoints.cs` and the Core result with the existing query/handler. Other outside-envelope callers require a cited ruling. See recon lines 118–126 and the Q4 challenge ruling in CONCLUSIONS.md.

## Acceptance and regression tests

- Compare batch 1 against the post-DEV-589 row fixture. Assert exclusive title placement, capacity, collection uniqueness, rank-ordered spreads and earliest vacancy for uncollected titles. Cover a deferred title leaving a valid short batch and a very deep out-of-range request wrapping without batch-number-sized allocation. Exercise the invariants with property tests and the admission path with evidence-budget regressions.
- Assert actual JSON for omitted batch, batch 2, past-end wrap and empty results. Exercise 400 for zero, negative and nonnumeric input, including validation before the disabled/missing-key shortcut.
- Test that advance requests the next batch, the indicator follows the served batch, wrap clears it and the next advance requests batch 2, a remount starts at 1, and a choice refetches the viewed batch. Cover pending and failed advance behavior and the single-batch wrap.
- Run the existing DEV-561 and DEV-571 row e2e and the For You regression. Use an exhaustible pool in the navigation e2e to show different titles on advance, then wrap and advance again. Show batches 1–3 on the home library in the delivery PR.

## Closing bar and gate expectations

The grill closed after five questions against a cap of 12. No ticket contradiction or constitution departure was identified. The delivery review cap is two rounds with at most two fix commits per round. Record dispositions in the findings artifact for all three axes (Sentry, Ledger and Compass). Resolve every verified in-scope finding through Low. At the cap, return any above-bar survivor to Patron for disposition.

Require size-M gates on the delivery head. Run Roslyn, cyclomatic complexity, changed-scope InspectCode, applicable mutation, partition property tests, vulnerable-package checks, format verification, the .NET suite and web gates. Apply the pipeline's exit-2 rules for scope-empty, harness opt-out and mutation N/A. Report each using its distinct status. A failure or `Could not run` blocks. Require the actual JSON contract proof, regenerated contract, both row e2e results and home-library batches 1–3 evidence. Verify green hosted checks and repository mergeability at the delivery merge bar under the pipeline rules.

## Recorded grill exchanges

### Q1. Empty and invalid batch requests

**Keel.** What should anchor the response contract when there are no non-empty batches, including the existing TMDb-disabled or missing-key short circuit? I recommend serving {batch: 1, cards: []} for every valid request in that case and validating an explicitly invalid batch first, so 400 applies consistently. Keep the ticket-approved 1-based default, envelope and wrap for non-empty results (recon-DEV-590 lines 52 and 66). This makes served batch authoritative and preserves the empty row behavior through the body shape.

**Patron.**

[from Patron] DEV-590 Q1 ruling: CONFIRMED - anchor the empty case on {batch: 1, cards: []} for every valid request, and validate an explicitly invalid batch before any empty/short-circuit return so 400 applies consistently.
Basis:
- Ticket Scope item 2 (recon-DEV-590 line 52): batch is 1-based default 1, response is {batch, cards} where batch is the batch actually served, and a request past the last non-empty batch wraps to batch 1; with zero non-empty batches the only served batch consistent with that rule is 1.
- Ticket Done-when (recon-DEV-590 line 66): invalid batch (0, negative, non-number) returns 400, with no exception for TMDb-disabled or missing-key state, so validation precedes the short-circuit.
- Recon line 12: the existing TMDb-disabled/missing-key short-circuit returns empty today; mapping it to {batch: 1, cards: []} preserves the empty row behaviour through the ticket-approved envelope instead of inventing a distinct empty shape.

---

### Q2. Admission stopping rule and evidence budget

**Keel.** What is the stopping rule for admission under the existing evidence budget? I recommend walking the same deterministic ranking and checking only candidates that can affect batches through requested N, assigning each admitted title to the earliest eligible batch; stop when N is full or the ranking is exhausted. Skip unresolved or otherwise inadmissible evidence and keep scanning where permitted by the unchanged DEV-571 per-request and shared daily limits. Return short N if non-empty; if N is empty after the scan, wrap using batch 1 built on the same pass and budget. Preserve the current batch-1 admission work and exact output, reuse the existing selection and evidence path, and avoid allocating from raw N. Add a focused test for deferral and one for a very deep out-of-range request. Basis: recon-DEV-590 lines 9-11, 46-53 and 64-66. Is this the plan for the backend?

**Patron.**

[from Patron] DEV-590 Q2 ruling: CONFIRMED - that is the backend admission plan.
Basis:
- Recon lines 9-11 and ticket Scope item 1 (recon lines 46-50): keep the existing deterministic ranking and selection/evidence path, partition by earliest eligible batch (fewer than 20, no same TMDb collection in that batch), one batch only per title, and batch 1 must equal todays row exactly (line 51).
- Ticket Scope item 3 (recon line 53): DEV-571 per-request ceiling and shared daily allowance apply per request unchanged and a deep batch may come back short; so skip unresolved/inadmissible titles and keep scanning only within that unchanged budget, never raise it or re-spend it on a second pass.
- Stopping and wrap: stop when requested batch N reaches 20 or the ranking/budget is exhausted; if N is empty after that single pass, serve batch 1 built on the same pass and budget per the wrap rule at recon line 52. Do not size any allocation from raw N, so a very deep out-of-range request costs no batch-proportional memory or extra evidence work. Add the two focused tests named: deferral does not break the partition and may leave N short (line 65), and a very deep out-of-range request wraps without raw-N allocation.

---

### Q3. Page state and batch navigation

**Keel.** How should page state behave while fetching or wrapping? I recommend that a fresh page mount starts at batch 1, Show different picks requests the last successfully served batch plus one, and the response becomes the source for the indicator and next click. Key requests by batch, reconcile a wrapped response to the batch-1 key without an extra wrap request, and refetch the served batch after a choice. Disable advancing while a request is pending, keep prior cards and indicator on a failed advance so another click retries the same request, and keep the existing hidden-empty-section behavior. Show the button when the row is visible even if it turns out to have a single batch, since the response has no total. This keeps the button and indicator from getting ahead of the cards and keeps all state page-local. Basis: recon-DEV-590 lines 13 and 52-60. Do you confirm this web interaction model?

**Patron.**

[from Patron] DEV-590 Q3 ruling: CONFIRMED - adopt that web interaction model; log the non-ticket interaction details below as [assumed] taste rulings in ASSUMPTIONS.md.
Basis:
- Ticket Scope item 4 (recon lines 55-59): button next to the TMDB credit, indicator from batch 2 only, batch in page state only with every page load at batch 1, React Query key includes the batch, and a choice click refetches the batch being viewed; Scope item 5 and API wrap (lines 52, 60) make the served batch in the response authoritative for indicator and next request.
- Assumed details accepted: advance requests last successfully served batch plus one, a wrapped response is reconciled to the batch-1 key with no extra wrap request, advancing is disabled while pending, and a failed advance keeps prior cards and indicator so the next click retries the same batch.
- No total exists in the {batch, cards} envelope (line 52), so the button stays visible whenever the row itself is visible even for a single-batch result, and the existing hidden-empty-section behaviour is unchanged (recon line 13 baseline).

---

### Q4. Frozen scope, file envelope and build order

**Keel.** Do you approve the frozen implementation plan? Use only the ticket-named production files and regenerated OpenAPI/types (recon-DEV-590 lines 77-86), plus focused changes in the existing recommendation tests, web tests and row e2e. Keep the current architecture, dependencies, schema and playback boundaries. If a direct caller outside that envelope genuinely needs an edit, return for a cited ruling before changing it. Plan in this order: Gate 1 and DEV-589 merge before build; establish post-merge batch-1 baseline and add partition, evidence and invariant tests; implement selection and carry the result through query/handler, source and endpoint; prove real response JSON, then regenerate OpenAPI and TypeScript; wire page state and current-batch choice refetch with web tests; run both row e2e cases and gather home-library evidence for batches 1–3. Preserve ticket exclusions at lines 71-75 and keep quotas fixed. DEV-588 choice integration is an existing ticket requirement, and the no-ui tag means skip Palette. This places contract and ranking evidence ahead of consumers. Basis: recon-DEV-590 lines 42-69, 71-86 and 92-94, task-pipeline Phase 2 and Phase 3.

**Patron.**

[from Patron] DEV-590 Q4 ruling: APPROVED - the implementation plan is frozen as proposed.
Basis:
- Ticket Where it lands (recon lines 77-86) names the production files plus regenerated OpenAPI and generated web types, and recon lines 31-33 confirm no new dependency, schema, LocalPlay, secrets or Process.Start change; any genuinely needed edit outside that envelope returns to Patron for a cited ruling before it is made.
- Ticket sequencing (recon lines 92-94) requires DEV-589 merged first, and the Done-when list (lines 64-69) fixes the partition, API, web and e2e evidence in the stated order, with exclusions at lines 71-75 and unchanged quotas at line 53 preserved.
- Order confirmed: Gate 1 and DEV-589 merge before build, batch-1 baseline and partition/evidence/invariant tests first, then selection through query/handler, source and endpoint, real response JSON before regenerating OpenAPI/types, then page state and current-batch choice refetch, row e2e cases and batches 1-3 home-library evidence. No Palette pass for the no-ui tag.

---

### Q5. Delivery closing bar and grill closure

**Keel.** Do you approve the delivery closing bar and close the grill? I recommend two review rounds with at most two fix commits each, and no unresolved verified in-scope finding through Low across Sentry, Ledger and Compass. Send any above-bar survivor at the cap to Patron for disposition. Require the size-M backend and web gates on the delivery head (including applicable mutation and partition property tests), regenerated API contract, both row e2e results, home-library batches 1–3 evidence, and hosted checks at the merge bar. Use the pipeline rules for gate verdicts and follow-ups. Basis: ticket Done when, task-pipeline Phases 3–5, and agent-pipeline Loop Discipline.

**Patron.**

[from Patron] DEV-590 Q5 ruling: APPROVED - the delivery closing bar is set as proposed and the grill is closed.
Basis:
- Ticket Done-when (recon lines 64-69) fixes the required partition, deferral, API, web and e2e evidence plus batches 1-3 on the home library, all of which the bar requires on the delivery head with the regenerated API contract.
- Bar: two review rounds, at most two fix commits each, no unresolved verified in-scope finding through Low across Sentry, Ledger and Compass; any above-bar survivor at the cap returns to Patron for disposition, and follow-ups and gate verdicts follow the pipeline rules (exit 2 is SKIPPED/SKIP or NOT APPLICABLE, never PASS).
- Size-M backend and web gates on the delivery head, including applicable mutation and partition property tests, plus hosted checks at the merge bar, are required before awaiting-merge is reported.

## Phase 2 plan challenge clarifications

- Q2 protects batch-1 evidence priority, retains the collection-excluded prefix for later placement and uses one traversal and one evidence budget. The deep-wrap regression must show cold-budget parity and single-pass wrap even at `int.MaxValue`, with batch workspace bounded by realized placements and a retained prefix bounded by the ranking. Under exhaustion, cached/local evidence remains eligible. Serve the requested nonempty batch, even if short, or wrap to the retained batch 1. The existing shared allowance gate remains the quota authority.
- Q1 uses raw query precheck and the existing invalid-query ProblemDetails path for malformed batch values, before shortcuts. Tests cover parser boundaries, real JSON and trace ID. The 400 contract is included in OpenAPI. Decorator validation remains 422.
- Q3 treats displayed served batch and cards as a unit when choice refetch overlaps navigation. Cover stale refetch completions and replacement of an earlier batch-1 cache entry on wrap.
- Q4 approves the narrow file additions above. The ruling and all challenge dispositions are in [CONCLUSIONS.md](CONCLUSIONS.md).
