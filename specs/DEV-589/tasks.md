# Tasks: Marked-title recommendations in outside-library discovery

**Input**: Design documents from `specs/DEV-589/`

**Prerequisites**: `plan.md`, `spec.md`

**Tests**: Required by DEV-589 acceptance criteria and the feature specification.

**Organization**: Sequential phases: pickup, storage, joint durable write path (US1 and US3 test/implementation headings), ranking, then acceptance and gates.

## Phase 1: Pickup Anchor

**Purpose**: Confirm the prerequisite and resolve actual integration points before implementation.

- [X] T001 Confirm DEV-588 is merged with its choice table, PUT/DELETE and ADR in the implementation base; re-anchor choice persistence, outbox relay and ranking wiring against that base.
- [X] T002 After merge confirmation, perform Phase B recon and read-only drift analysis against the implementation base. Record actual Movie domain operations and applicable glossary text, existing relay/routing path, provider-supported transaction primitive and deterministic race synchronization, retry classifier, attempt cap, delay, terminal/dead-letter behavior, minimal existing outbound seam extension/payload wiring required for atomic PUT, and the FK decision against the merged DEV-588 model. Record the FK decision in `CONCLUSIONS.md` before implementation. Record concrete paths and map every minimum unnamed-file DbContext/DI/host registration change to its acceptance criterion in `CONCLUSIONS.md`. If retry parity requires a new Core port/pipeline or is incompatible, or wiring exceeds Q4/a missing relay needs creation, stop for Patron.

**Checkpoint**: Pickup facts and all required Patron/Q4 boundaries are recorded; otherwise implementation is gated.

## Phase 2: Ticket-owned Storage and Migration

**Purpose**: Prove the marked-title persistence shape before adding writes.

- [X] T003 Add the marked-title recommendation record and EF mapping under `src/LamuFlix.Infrastructure/Persistence/`; key by marked TMDb ID first and recommended TMDb ID, retain title, and allow nullable release year/poster path.
- [X] T004 Add the migration for the ticket-owned marked-title recommendation table under `src/LamuFlix.Infrastructure/Persistence/Migrations/`; use the FK decision recorded in T002.
- [X] T005 Add a real-database integration test in `tests/LamuFlix.IntegrationTests/` that applies the migration and reads/writes marked-title recommendation rows, including nullable metadata and the composite key.
- [X] T006 Apply the migration test and establish it passes before integrating choice writes.

**Checkpoint**: Migration is applied and the real-database persistence test passes before dependent writes.

## Phase 3: Joint Durable Write Path

**Purpose**: Complete PUT/outbox, consumer replacement, Undo and carry-over before ranking.

### Tests for User Story 1: Marked titles contribute recommendations

- [X] T007 [US1] Extend `tests/LamuFlix.IntegrationTests/EnrichmentOutboxPersistenceTests.cs` to verify Liked and Watched choice plus message commit atomically, rollback together on failure, eligible same-value PUT stages a refresh, and Not interested stages no message while retaining its stored page.
- [X] T008 [US1] Add a dedicated marked-title consumer test class under `tests/LamuFlix.IntegrationTests/`, reusing existing fixtures where applicable. With fake TMDb, cover page-1 field storage, replacement on repeat, successful empty-page clearing, duplicate recommended IDs retaining first normalized occurrence, nullable year/poster, absent/Not interested no-op, eligible same-value refresh behavior, retryable/nonretryable/exhausted outcomes per the existing classifier/attempt/delay/terminal convention, terminal failure preserving old rows without Movie or marked-title settlement state, and failed fetch preserving rows.
- [X] T009 [US1] Add real-persistence consumer race coverage using independent transactions and explicit barriers, including after authoritative recheck. For both Undo and carry-over, prove both commit orders: cleanup first makes replacement a no-op; replacement first leaves no rows once cleanup commits. Preserve fetch-outside-transaction, queued-after-cleanup no-op, replacement rollback preserving prior rows, and retry success.

### Implementation for User Story 1: Marked titles contribute recommendations

- [X] T010 [US1] Stage a convention-following internal recommendation-fetch message with eligible Liked/Watched PUT persistence in the same transaction, next to the confirmed existing outbox seam; eligible same-value PUT also stages refresh, while Not interested stages none.
- [X] T011 [US1] Reuse the page-1 recommendation request in the confirmed `TmdbMetadataProvider` path for a bare marked TMDb ID.
- [X] T012 [US1] Add a thin transport consumer under `src/LamuFlix.Infrastructure/RabbitMq/`, following confirmed `EnrichmentConsumer` topology/delivery conventions. Delegate eligibility/state and retry decisions to existing application/Core conventions; preserve trace context; check before fetch, fetch outside transaction, then serialize authoritative recheck and atomic replacement against cleanup using the T002 provider-supported primitive. Normalize repeated recommended IDs before insert, retaining the first normalized occurrence. Match bounded category-driven retries and terminal behavior; no Movie or marked-title settlement state. If compatible parity needs a new port/pipeline or existing behavior is incompatible, stop for Patron.
- [X] T013 [US1] Register and route the consumer through the confirmed existing outbox relay and RabbitMQ conventions, with minimum registration in the existing API host; preserve trace and retry wiring and add no relay abstraction or host.

### Tests for User Story 3: Undo and library enrichment consume choices safely

- [X] T014 [US3] Add/extend the independent real-database DELETE/Undo tests to prove choice and recommendation deletion are transactional, queued delivery is a no-op, rollback/retry works, and cleanup is idempotent. The next-load candidate-loss assertion is a separate [US3] task in Phase 4, after ranking is available.
- [X] T015 [US3] Add/extend dedicated real-database carry-over tests for Liked with empty review and unwatched (fill both independently), Liked with existing review and unwatched (fill watched only), Watched (fill watched only when false), and Not interested (cleanup only). Verify existing values are preserved, movie metadata/state/choice/rows roll back together on failure, retry succeeds, and re-enrichment is idempotent.

### Implementation for User Story 3: Undo and library enrichment consume choices safely

- [X] T016 [US3] Integrate DEV-588 DELETE persistence so Undo explicitly deletes stored recommendations with the choice in the same transaction.
- [X] T017 [US3] Implement carry-over in the existing enrichment persistence flow around `Movie.MarkEnriched`: metadata, applicable existing-domain state changes, choice deletion and recommendation-row deletion commit atomically. Preserve existing values and keep persistence out of the Movie domain method.
- [X] T018 [US1][US3] Complete and pass the joint durable path before ranking: atomic outbox, consumer replacement/retry/fetch-failure preservation and rollback/retry, both cleanup transactions, both-order race proof for each cleanup, carry-over state/rollback/retry/idempotence. No later task reimplements cleanup.

**Checkpoint**: PUT/outbox, consumer replacement, Undo and carry-over transaction tests pass together before ranking.

## Phase 4: User Story 2 - Combined ranking preserves discovery rules

**Goal**: Combine marked and library contributions without changing existing outside-library admission and ranking rules.

### Tests for User Story 2

- [X] T019 [US2] Extend `tests/LamuFlix.UnitTests/Features/Recommendations/OutsideLibraryRankingTests.cs` for marked Liked weight 2, Watched weight 1, choice-title reasons, distinct mixed-source agreement, source-ID collision, Not interested exclusion despite retained rows, and unchanged admission/exclusion rules.
- [X] T020 [US2] Extend `tests/LamuFlix.UnitTests/Features/Recommendations/OutsideLibraryRankingPropertyTests.cs` for mixed-source identity and ranking invariants.
- [X] T021 [US2] Extend `tests/LamuFlix.IntegrationTests/EfRecommendationCandidateSourceTests.cs` for current choice values and unconditional library-TMDb-ID dropping for marked seeds, including an ineligible library copy.


### Implementation for User Story 2

- [X] T022 [US2] Add marked-title contributions to the snapshot in `EfRecommendationCandidateSource`, reading current choice title/value, excluding Not interested, and dropping marked IDs present in any library movie.
- [X] T023 [US2] Integrate source-aware library and marked seed identities in `OutsideLibraryRanking`; preserve candidate identity, agreement, floors, collection, cap, library/choice exclusions and response.
- [X] T024 [US2] Update the existing outside-library row definition, seed wording and applicable glossary text in `CONTEXT.md` to include marked-title seeds and eligibility.
- [X] T025 [US3] Extend `tests/LamuFlix.IntegrationTests/ApiEndToEndRecommendationTests.cs` to verify Undo removes recommendations and candidates losing required agreement disappear on the next load after Phase 4 ranking/glossary implementation is complete.
- [X] T026 [US2] Make mixed-source ranking and candidate-source coverage pass.

**Checkpoint**: Ranking and glossary implementation are complete, and the separate next-load Undo [US3] assertion passes.

## Phase 5: End-to-end Acceptance and Gates

**Purpose**: Capture attributable visible proof after ranking, then verify the final diff.

- [X] T027 Capture home-library before/after evidence for SMOKE-001: establish a qualifying candidate absent with one library seed, mark an outside title Liked, process its page-1 recommendations, and show that candidate on a later load because the marked title is the second distinct seed; include observations and reason evidence in the delivery PR.
- [ ] T028 Run or rerun applicable implementation verification on the final diff (Roslyn analyzers, cyclomatic complexity, InspectCode, mutation for eligible production C#, property tests, vulnerable-package scan, format and full test suite). Report exit-2 outcomes with exact gate meanings; exit 1 or Could not run blocks.

**Checkpoint**: Home-library SMOKE-001 proof is captured; applicable implementation gates are rerun on the final diff.

## Dependencies & Execution Order

- T001–T002 gate all implementation; missing relay, incompatible retry behavior or out-of-scope wiring returns for recon/Patron ruling.
- T003–T006 complete and pass real-database migration coverage before table-dependent work.
- T007–T018 complete the joint durable path before ranking. T009 uses T002 synchronization/transaction findings; T014–T018 depend on T003–T006.
- T019–T024 cover and implement ranking after T018; T025 is the separate next-load Undo [US3] acceptance after ranking/glossary implementation; T026 passes ranking/candidate-source coverage.
- T027 follows ranking and durable-path completion; T028 follows T027 and runs applicable gates against the final diff.
- Final closure follows brief.md Q8: Gauge and Sentry/Ledger/Compass on the same reviewed head, applicable Phase 3 and hosted checks, rebased-head receipts, confirmed in-scope findings explicitly dispositioned, and the two-round cap.
