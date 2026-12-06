# Feature Specification: Marked-title recommendations in outside-library discovery

**Feature Branch**: `feature/589-spec`

**Created**: 2026-12-06

**Status**: gate1: provisional

**Input**: DEV-589 ticket and `specs/DEV-589/brief.md`

## What the User Will See

- **Where**: Existing **Not in your library yet** row on the home library.
- **What the user sees or does**: A title marked **Liked it** or **Watched it** can contribute recommendations to the row. A qualifying suggestion may appear on a later load; no new client action or response shape is introduced.
- **What it needs to show up**: DEV-588 choices, the existing background worker, TMDb recommendations page 1, and a qualifying candidate that meets existing discovery rules.

### Smoke Test

- **SMOKE-001**: **Given** a candidate absent when only one library seed contributes, **When** an outside title is marked **Liked it**, its page-1 recommendations are processed, and the home library is loaded later, **Then** the candidate appears because the marked title supplies the second distinct seed.

## User Scenarios & Testing

### User Story 1 - Marked titles contribute recommendations (Priority: P1)

As a viewer, I want titles I liked or watched outside my library to contribute suggestions, so the existing discovery row reflects those choices.

**Why this priority**: This is the ticket's primary outcome; without marked-title contributions the row does not gain new seeds.

**Independent Test**: Exercise the choice write, background fetch and persistence, then verify ranking includes a marked seed with the current choice's weight and title.

**Acceptance Scenarios**:

1. **Given** a DEV-588 PUT records **Liked it** or **Watched it**, **When** the choice is committed, **Then** a corresponding outbox message is staged in that same transaction.
2. **Given** a **Not interested** choice, **When** it is committed, **Then** no recommendation-fetch message is staged and it contributes no negative taste signal.
3. **Given** an eligible current choice and a successful page-1 response, **When** the worker handles the message, **Then** each result is stored with marked TMDb ID, recommended TMDb ID, title, release year and poster path.
4. **Given** results already stored for that marked title, **When** another successful page-1 response is handled, **Then** the stored rows are replaced, including replacement by an empty page.
5. **Given** the choice is absent, deleted, or **Not interested**, **When** the consumer checks it, **Then** the delivery is a no-op; a failed fetch leaves prior committed rows intact and follows enrichment retry behavior.
6. **Given** a fetch is in flight while Undo or carry-over removes the choice, **When** the fetch returns, **Then** the transaction rechecks eligibility and cannot restore rows after cleanup commits.

### User Story 2 - Combined ranking preserves discovery rules (Priority: P1)

As a viewer, I want library and marked-title recommendations ranked together under the existing rules, so useful suggestions can qualify through distinct seeds.

**Why this priority**: Persisted marked recommendations only deliver value when the existing row can rank them with library contributions.

**Independent Test**: Provide mixed library and marked contributions to the ranking path and verify weights, reasons, agreement and exclusions.

**Acceptance Scenarios**:

1. **Given** a current **Liked it** or **Watched it** choice, **When** contributions are ranked, **Then** its weight is respectively `DiscoveryWeightLiked` (2) or `DiscoveryWeightWatched` (1), and its stored choice title names the reason.
2. **Given** a marked seed whose TMDb ID belongs to any library movie, **When** contributions are assembled, **Then** that marked seed is dropped even if the library movie cannot seed.
3. **Given** one qualifying library seed and one distinct marked seed recommend the same outside candidate, **When** ranking runs, **Then** they count as two distinct seeds and can satisfy the existing agreement rule.
4. **Given** changed choice values or mixed sources, **When** ranking runs, **Then** current choices determine marked weight and title while agreement tiers, floors, collection behavior, cap, library exclusion and choice exclusion remain unchanged.

### User Story 3 - Undo and library enrichment consume choices safely (Priority: P1)

As a viewer, I want undo and library enrichment to remove obsolete marked recommendations while preserving existing library state, so choices cannot leak into discovery after they no longer apply.

**Why this priority**: Cleanup and carry-over must remain consistent with the durable choice and movie state.

**Independent Test**: Use real persistence to exercise undo, in-flight work coordination, carry-over, rollback and repeat enrichment.

**Acceptance Scenarios**:

1. **Given** a choice and stored recommendations, **When** DEV-588 DELETE undoes it, **Then** both are removed and suggestions that lose required agreement disappear on the next load.
2. **Given** enrichment assigns a matching TMDb ID, **When** the choice is **Liked it**, **Then** an empty review becomes Liked and watched becomes true only if false; an existing review is preserved while watched may still be filled.
3. **Given** enrichment assigns a matching TMDb ID and the choice is **Watched it**, **When** carry-over runs, **Then** watched becomes true only if false and existing library values are preserved.
4. **Given** enrichment assigns a matching TMDb ID and the choice is **Not interested**, **When** carry-over runs, **Then** no user state is changed.
5. **Given** any choice state matches the newly assigned library TMDb ID, **When** carry-over commits, **Then** the choice and its recommendation rows are deleted in the same transaction as movie metadata and user-state changes; failure rolls the unit back, and successful re-enrichment changes nothing.

### Edge Cases

- Eligible same-value PUT stages a refresh; prior rows remain available until refresh commits. Not interested retains stored rows but never contributes to ranking.
- Duplicate recommended IDs retain the first normalized occurrence; release year and poster path may be null.
- Null optional recommendation metadata persists as null.

- A Liked choice changes to Watched, or vice versa, after a message was queued: current choice controls eligibility and ranking weight.
- A fetch returns an empty page: replace previous rows with no rows.
- A message arrives after Undo or successful carry-over: no-op.
- A marked title matches a library TMDb ID, including an ineligible library seed: do not count the marked copy.
- An existing review or watched value is populated: preserve it; Liked fills watched independently when false.
- A transaction fails during replacement or carry-over: retain the prior committed state for retry.
- Retryable and nonretryable failures follow the existing bounded category classifier and settlement convention; exhausted retries retain the prior page without Movie or marked-title settlement state.

## Requirements

### Functional Requirements

- **FR-001**: When PUT records **Liked it** or **Watched it**, the system MUST stage a recommendation-fetch message in the same choice transaction; **Not interested** MUST stage none.
- **FR-002**: An eligible PUT MUST stage a refresh even when it records the same value; a previously stored page, if present, may contribute under the current choice and ranking rules until refresh commits. The worker MUST check for a current eligible choice before fetching, fetch TMDb movie recommendations page 1 outside the replacement transaction, then recheck the same marked TMDb ID inside the atomic replacement transaction.
- **FR-003**: An eligible choice MUST be **Liked it** or **Watched it**. The current choice row MUST be the shared coordination point for recheck/replacement and Undo/carry-over cleanup. Cleanup-first makes replacement a no-op; replacement-first leaves no rows once cleanup commits. Race tests MUST synchronize independent transactions with explicit barriers, including after authoritative recheck.
- **FR-004**: Successful replacement MUST store marked TMDb ID, recommended TMDb ID, title, release year and poster path for each result, with nullable year/poster, marked ID first in the composite key, and only the first normalized occurrence of each recommended ID retained, replacing prior rows for the marked title; a successful empty page MUST clear prior rows. Failed fetches MUST leave prior rows intact and follow bounded category-driven retry/settlement behavior; terminal failure retains prior rows and creates no Movie or marked-title settlement state.
- **FR-005**: Ranking MUST combine eligible library and marked-title contributions. Marked weights and reason titles MUST use the current choice (Liked 2, Watched 1); source identity MUST stay distinct across the two sources, and a marked TMDb ID belonging to any library movie MUST be dropped.
- **FR-006**: Existing agreement, floors, collection behavior, cap, library exclusion, choice exclusion and discovery response MUST remain unchanged for combined contributions.
- **FR-007**: DEV-588 DELETE MUST remove the choice's stored recommendation rows.
- **FR-008**: When enrichment assigns a library movie a TMDb ID matching a choice, the enrichment persistence flow MUST atomically persist movie metadata and applicable user-state changes with deletion of that choice and its recommendation rows.
- **FR-009**: For carry-over, **Liked it** MUST set review to Liked only when empty and independently set watched only when false; **Watched it** MUST set watched only when false; **Not interested** MUST change no user state. Existing values MUST be preserved. Successful repeat enrichment MUST make no further change.
- **FR-010**: The existing **Not in your library yet** seed glossary/row definition and seed wording in `CONTEXT.md` MUST describe marked titles as an additional seed source.
- **FR-011**: Tests MUST cover transactional PUT/outbox behavior including eligible same-value PUT, consumer storage/replacement/no-op/retry/race behavior including duplicate recommended IDs and null optional metadata, Not interested retaining but excluding prior rows, mixed-source ranking invariants, Undo cleanup, carry-over and idempotence, and real-database migration/persistence. The delivery PR MUST show the attributable home-library proof in SMOKE-001.
- **FR-012**: Exact internal message and table names MUST follow neighboring outbox and persistence naming conventions; no new public route, DTO field set or status code is introduced.

### Key Entities

- **Marked-title recommendation**: A persisted page-1 recommendation association keyed by marked TMDb ID first and recommended TMDb ID, containing title and nullable provider-optional release year and poster path; only the first normalized occurrence per recommended ID is stored.
- **Choice**: The existing DEV-588 choice for a TMDb title; current Liked/Watched value governs fetch eligibility, ranking weight and reason title, while Not interested carries no positive signal and retains any stored page until Undo or carry-over cleanup. Same-value eligible PUTs still stage a refresh; a stored page, if present, may contribute under the current choice and ranking rules until refresh commits.
- **Recommendation seed contribution**: A source-aware contribution from either a library movie or an eligible marked title; distinct identities allow one of each to establish two-seed agreement.

## Success Criteria

### Measurable Outcomes

- **SC-001**: A real-database test proves the marked-title table migration applies and persists recommendation rows.
- **SC-002**: The required consumer, mixed-ranking, Undo and carry-over scenarios pass, including rollback/retry and cleanup race coverage.
- **SC-003**: On the home library, a candidate absent with only one library seed appears on a later load after a Liked outside title supplies a second distinct seed.
- **SC-004**: Existing discovery agreement, floor, collection, cap and exclusion behavior is unchanged for the combined contribution set.

## Assumptions

- DEV-588's choice table, PUT/DELETE and ADR are merged before implementation pickup; if not, stop and re-anchor the work.
- TMDb page 1 and the existing enrichment worker/outbox conventions are reused. Relay routing paths must be confirmed at implementation pickup; if the relay is absent and would need creation, return for recon and a Patron ruling.
- The existing discovery row and response remain the surface; no new client behavior is included.
- Ticket scope is limited to existing layers/contracts, its marked-title table and migration, minimum required wiring, tests, and the required glossary edit.
- TMDb page 2, similar/discover lists, negative signals, DEV-590 batches and unrelated implementation changes are out of scope.
