# Feature Specification: Not in your library yet batches and Show different picks

**Feature Branch**: `feature/590-spec`

**Created**: 2026-12-06

**Status**: gate1: provisional

**Input**: DEV-590 ticket and the settled rulings in `specs/DEV-590/brief.md`.

## What the User Will See

- **Where**: For You page, Not in your library yet section header.
- **What the user sees or does**: The first set of recommendations remains the same. A Show different picks button beside the TMDB credit loads the next set; a Batch 2 or later indicator identifies the set currently shown. After the last non-empty set, the next action returns to batch 1.
- **What it needs to show up**: The existing For You page, recommendation pool and TMDb configuration in the default application stack. The row remains hidden when it has no cards, as today.

### Smoke Test

- **SMOKE-001**: **Given** the For You page shows outside-library recommendations, **When** the user selects Show different picks, **Then** different titles appear and the indicator names the served batch; after the last batch, the first batch appears with no batch indicator.

## User Scenarios & Testing

### User Story 1 - Browse another recommendation batch (Priority: P1)

As a viewer browsing movies outside my library, I want to move through deterministic batches of recommendations so I can discover additional titles without changing my library or ranking preferences.

**Why this priority**: The ticket's primary value is access to later ranked picks while preserving today's first row.

**Independent Test**: With a ranked pool containing multiple batches, verify batch 1 matches the pre-change row, advancing displays the next served batch, and advancing past the last batch displays batch 1.

**Acceptance Scenarios**:

1. **Given** the existing deterministic ranking after floors, choice exclusions and library exclusions, **When** batch 1 is requested, **Then** its ordered cards exactly match today's row.
2. **Given** eligible titles span multiple batches, **When** a later batch is requested, **Then** every title appears in at most one batch, each batch has at most 20 titles and at most one title from any TMDb collection, titles from a collection are spread in ranking order, and titles without a collection fill the earliest batch with room.
3. **Given** the row is visible, **When** the viewer selects Show different picks, **Then** the next requested batch is shown, the indicator reflects the actual served batch, and a choice action refetches the batch being viewed.
4. **Given** the page is loaded or remounted, **When** recommendations load, **Then** batch 1 is requested and no batch state is restored from an earlier visit.
5. **Given** a requested later batch wraps, **When** its response is received, **Then** batch 1 is shown without an additional wrap request and the next advance requests batch 2.

### User Story 2 - Receive valid results at boundaries (Priority: P1)

As a viewer or API client, I want empty, deferred and invalid batch requests handled consistently so navigation remains predictable within the existing evidence allowance.

**Why this priority**: Correct wrap, validation and budget behavior prevents empty pools, deep requests or cold evidence from changing the request contract or existing quota limits.

**Independent Test**: Exercise omitted, valid, past-end, empty and invalid batch inputs, plus deferred evidence and a very deep out-of-range request.

**Acceptance Scenarios**:

1. **Given** the API request omits `batch`, **When** it succeeds, **Then** it returns batch 1 and its cards in the `{ "batch": n, "cards": [...] }` response.
2. **Given** a valid batch number beyond the last non-empty batch, **When** it is requested, **Then** the response says batch 1 and contains batch 1 cards.
3. **Given** there are no non-empty batches, including TMDb-disabled or missing-key state, **When** a valid request is made, **Then** the response is `{ "batch": 1, "cards": [] }`.
4. **Given** `batch` is zero, negative or not a number, **When** the endpoint receives the request, **Then** it returns 400, including when TMDb is disabled or the key is missing.
5. **Given** a cold deep request and unresolved IMDb evidence, **When** the request is served, **Then** unresolved titles may be skipped and the requested batch may be short while the per-request DEV-571 ceiling and shared daily allowance remain unchanged.
6. **Given** a cold deep or wrap request, **When** ranking is admitted, **Then** legacy batch-1 evidence priority is preserved in one forward traversal and one request budget; the ranked prefix skipped solely because its collection is represented in batch 1 is retained and processed before the suffix for later placement, without re-evaluating failed candidates. Cached/local evaluation continues after outbound allowance exhaustion; a nonempty requested batch is served even when short, otherwise retained batch 1 is served. Workspace is bounded by realized placements and retained-prefix storage by ranking input, never raw N.

### Edge Cases

- No eligible recommendation cards, including when TMDb is disabled or its key is missing.
- Invalid batch values are rejected before empty-pool or disabled/missing-key short-circuits.
- Unresolved evidence leaves a batch short without violating the partition invariants.
- A single-batch result still exposes the advance action; wrapping it returns batch 1.
- An advance is disabled while its request is pending. If it fails, the current cards and indicator stay visible and the next action retries the same requested batch.
- Batch state is local to the page; loading or remounting starts at batch 1.

## Requirements

### Functional Requirements

- **FR-001**: The recommendation ranking MUST be partitioned in its existing deterministic order after floors, choice exclusions and library exclusions into batches of up to 20.
- **FR-002**: Each admitted title MUST appear in at most one batch and MUST be placed in the earliest batch with room and no title from its TMDb collection. Titles without a collection MUST use the earliest batch with room.
- **FR-003**: Batch 1 MUST match today's recommendation row exactly in order and contents. Within each collection, titles MUST appear across batches in ranking order.
- **FR-004**: `GET /api/recommendations/not-in-library` MUST accept optional 1-based `batch`, defaulting to 1, and return `{ "batch": n, "cards": [...] }` where `batch` is the batch actually served.
- **FR-005**: A request past the last non-empty batch MUST serve batch 1. If no batch is non-empty, every valid request MUST serve batch 1 with empty cards.
- **FR-006**: At the endpoint binding/domain-precheck boundary, before disabled/missing-key or empty-result handling, the endpoint MUST return 400 for nonnumeric, repeated, blank, overflow, zero or negative `batch` input. This ticket-approved precheck is distinct from FluentValidation decorator failures, which remain 422 under Principle V; error responses use RFC 7807 `ProblemDetails` with `traceId`.
- **FR-007**: Each request MUST preserve the DEV-571 per-request OMDb ceiling and shared daily allowance. Unresolved evidence MAY be skipped and a deep requested batch MAY be short.
- **FR-008**: Admission MUST use one forward ranking traversal and one request budget, with legacy batch-1 evidence priority even for deep or wrap requests. Stop once requested N has 20 admitted titles, or when ranking/evaluable evidence is exhausted; exhausting outbound allowance alone does not stop cached/local evaluation. Candidates skipped solely because their collection is represented in batch 1 MUST be retained in ranked order and processed before the suffix for later placement; failed or otherwise inadmissible candidates MUST NOT be re-evaluated. Cached/local evaluation MUST continue after outbound allowance exhaustion. A nonempty requested batch MUST be served even when short; if it remains empty, the response MUST use retained batch 1 from the same pass. Batch workspace MUST be bounded by realized placements and retained-prefix storage by input ranking, never raw N; both existing quota limits and the atomic shared allowance gate remain unchanged.
- **FR-009**: The For You section MUST show a Show different picks button beside the TMDB credit and show a Batch N indicator only for served batches after batch 1.
- **FR-010**: Every page load MUST start at batch 1 without persisted batch state. Web recommendation requests MUST be keyed by batch; displayed state and the next advance MUST follow the served batch.
- **FR-011**: A choice action MUST refetch the batch currently being viewed. A wrapped response MUST reconcile to batch 1 without another request. While advancing, the button MUST be disabled; on failure, the current cards and indicator MUST remain and retry MUST request that same next batch.
- **FR-012**: The API contract MUST flow from the C# response DTO to OpenAPI (`web/src/api/openapi.json`) and then to generated TypeScript (`web/src/api/types.ts`); both generated contracts MUST reflect the response shape.
- **FR-013**: The existing row e2e MUST continue to pass and a navigation e2e MUST show different titles after advancing.

### Key Entities

- **Recommendation card**: An eligible movie outside the library, ranked from recommendation links and carrying the existing card information.
- **Recommendation batch response**: The number of the batch actually served and the cards in that batch; it introduces no persisted batch state.

## Success Criteria

### Measurable Outcomes

- **SC-001**: Batch 1 has exactly the same ordered titles as the post-DEV-589 pre-change row fixture.
- **SC-002**: Partition tests establish unique title placement, a maximum of 20 cards per batch, collection uniqueness within each batch, rank-ordered collection spreads and earliest-vacancy placement for titles without collections.
- **SC-003**: Automated API tests verify default batch 1, batch 2, past-end wrap, empty response shape and HTTP 400 for zero, negative and non-numeric inputs.
- **SC-004**: Web tests verify next-batch navigation, served-batch indication, page-remount reset and current-batch refetch after a choice.
- **SC-005**: The existing row e2e passes and the navigation e2e displays different titles on advance; delivery evidence shows batches 1–3 on the home library.
- **SC-006**: Evidence-budget regressions verify deferred titles may leave a requested batch short without breaking partitioning; a cold-budget collision deep wrap preserves batch-1 parity; and a fixed-small-pool `int.MaxValue` request wraps without raw-N-sized allocation, a second traversal, budget re-spend or candidate re-resolution.

## Assumptions

- The existing For You page, recommendation ranking, API contract generation workflow, React Query behavior, and OMDb allowance remain in use.
- DEV-589 must be merged before implementation because it changes the same ranking code; implementation also waits for owner Gate 1.
- The existing hidden-empty-section behavior is retained. Advance state is page-local and resets to batch 1 on each load. The button remains visible when the row is visible, including for a single-batch result. These approved interaction details are also recorded in `ASSUMPTIONS.md`.
- Automatic shuffle, randomness, persisted batches, series-wide hiding and TMDb page 2 remain out of scope.
