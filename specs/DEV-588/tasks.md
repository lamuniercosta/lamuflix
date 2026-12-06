# Tasks: Outside-library Choices

**Input**: Design documents from `specs/DEV-588/`

**Prerequisites**: `plan.md`, `spec.md`

**Tests**: Required by DEV-588 Acceptance Criteria and the approved brief; tests are included for API, real database, query/provider exclusion, web component, and e2e behavior.

**Organization**: Tasks are grouped by user story. The ADR and vocabulary alignment are shared prerequisites because the ticket explicitly blocks all later work until ADR acceptance.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Parallelizable without editing the same files or depending on incomplete work.
- **[Story]**: User story served by the task.
- Every task includes concrete repository paths.

## Phase 1: Setup and approved prerequisites

**Purpose**: Complete the ADR-first gate and establish approved vocabulary before code work.

- [X] T001 Create the next-numbered ADR (number assigned by the Conductor) as the Phase B ADR-first delivery prerequisite, amending ADR-0049. Record the full ticket Wanted 1 policy: the three local choices hide that title; future policy allows Liked it and Watched it titles to seed from their own first-page TMDb recommendations fetched in the background, and reasons may name those marked titles as well as library seeds; DEV-589 owns this implementation; only TMDb movie IDs go to the provider while viewing history and taste remain local. Obtain the Accepted receipt before T002 onward.
- [X] T002 [US3] After T001 Accepted receipt, update the Outside-library recommendation entry and add the Outside-library choice term in `CONTEXT.md`, using the existing glossary entry format and an `_Avoid_:` line for `rating`, `review`, and `verdict`; use the existing closed-set Enumeration convention and keep exact stored tokens (`liked`, `watched`, `not-interested`) distinct from exact wire tokens (`liked`, `watched`, `notInterested`).
- [X] T003 [US3] After T001 is accepted, apply only the approved Not in your library yet wording in `specs/PRODUCT.md` §1, preserving the For You and Related library-only wording.
- [X] T004 [US1] Verify DEV-587 is merged before editing ranking code in `src/LamuFlix.Infrastructure/Persistence/EfRecommendationCandidateSource.cs` or `src/LamuFlix.Core/Features/Recommendations/`.

## Phase 2: Foundational persistence and contract prerequisites

**Purpose**: Establish durable choice storage and prove persistence before dependent API and web work.

- [X] T005 [US3] Add the per-TMDb-ID outside-library choice entity and store in the existing persistence area under `src/LamuFlix.Infrastructure/Persistence/`.
- [X] T006 [US3] Configure the unique TMDb ID key, closed choice values, nullable card snapshot fields, and UTC timestamp mapping in `src/LamuFlix.Infrastructure/Persistence/`.
- [X] T007 [US3] Add the EF migration for the ticket’s choice table under `src/LamuFlix.Infrastructure/Persistence/Migrations/`.
- [X] T008 [US3] Author strictly Testcontainers real-database persistence/store proof in the existing test project for migration, unique TMDb ID, available snapshot readback from local persisted recommendation-contribution data, identical-repeat no-op preserving timestamp and snapshot after advancing injected UTC and varying available snapshot data, same-row distinct-choice replacement, nullable snapshot readback, concurrent first writes (both succeed), and a repeat racing replacement (valid serialized outcome, one row, no unique-key failure). No HTTP/API assertions belong here. Execute after T007 and T009 and before T013/T014; its passing receipt is consumed by T016.
- [X] T009 [US3] Implement same-ID identical no-op and database-atomic insert/update or equivalent serialization for different-choice replacement with injected TimeProvider UTC in the existing persistence store under `src/LamuFlix.Infrastructure/Persistence/`; record handlers/store resolve snapshot data from the existing approved recommendation boundary and persist nullable snapshot fields when absent, without a new port. Use one closed-set Enumeration mapping for exact wire/stored value pairs and mutation-safe Enumeration initialization, following the supplied `EnrichmentFailureCategory` symbol example.

## Phase 3: User Story 1 - Mark and hide a title (Priority: P1)

**Goal**: Persist one choice per title, hide that ID before candidate evidence resolution, and expose the choice API.

**Independent Test**: API and real-database tests prove all three choices, idempotency, replacement, invalid inputs, idempotent DELETE, exact-ID filtering before evidence lookup, zero provider work for hidden IDs, and sibling eligibility.

### Tests for User Story 1

- [ ] T010 [P] [US1] Extend `OutsideLibraryRecommendationEndpointTests.cs` and `RecommendationEndpointTests.cs` for PUT choices, repeat, same-row distinct-choice replacement, DELETE existing/missing, ID zero and negative on both PUT and DELETE, every exact wire-to-store/readback pair (`liked`→`liked`, `watched`→`watched`, `notInterested`→`not-interested`), and both missing/null choice in a parsed object and an unknown non-null token rejected before dispatch with shared RFC 7807 400 ProblemDetails including `traceId`. Verify both invalid-choice cases dispatch no command. Cover dispatched command validation mapping to 422 and valid PUT with no local snapshot returning 204/null metadata/no provider work. Confirm one Enumeration mapping; do not add transport or binding rules.
- [ ] T011 [P] [US1] Extend `OutsideLibraryEvidenceResolutionTests.cs` to prove every chosen ID is excluded before candidate evidence resolution, causes no candidate-specific OMDb/TMDb operation, and does not exclude same-collection siblings.
- [ ] T012 [P] [US1] Extend recommendation-handler and collection-selection tests in their existing test directories to verify remaining eligible candidates fill slots and marked choices carry zero seed weight.

### Implementation for User Story 1

- [ ] T013 [US1] Add record and remove choice command slices in `src/LamuFlix.Core/Features/Recommendations/` using existing feature patterns and closed-set Enumeration conventions, with explicit distinct stored and wire values. The record handler/store resolves available snapshot metadata from the local persisted recommendation-contribution source through the existing approved recommendation boundary; if absent, it persists nullable metadata, returns through the existing success path, and makes no provider calls. Do not create a port.
- [ ] T014 [US1] Add endpoint prechecks and PUT/DELETE mappings in `src/LamuFlix.Api/Endpoints/RecommendationEndpoints.cs` for the specified route and body: precheck IDs ≤ 0 on both routes and missing/null/unknown PUT choice before dispatch, return shared RFC 7807 400 ProblemDetails including `traceId`, map the wire token through the single Enumeration mapping, and dispatch only. Keep the existing post-dispatch validation-to-422 path. Snapshot lookup and no-snapshot fallback belong to T013 handler/store, not the endpoint; add no transport or binding rules.
- [ ] T015 [US1] Read persisted choices and exclude their exact TMDb IDs before candidate evidence resolution in `src/LamuFlix.Infrastructure/Persistence/EfRecommendationCandidateSource.cs` and the existing recommendation selection path.
- [ ] T016 [US1] Consume the passing T008 real-database persistence/store receipt, then after T013–T015 verify API and provider-exclusion assertions against the real DB and existing provider fakes. Cover concurrent same-ID HTTP PUTs both returning 204; a choice visible to the very next real-database row query with zero candidate-specific TMDb/OMDb calls for that exact ID and a same-collection sibling still eligible; no seed weight; no-snapshot 204/null metadata/no provider work; available metadata readback; same-row replacement; all three wire-to-store/readback pairs; and both-route invalid-ID/traceId prechecks. Leave deeper concurrent first-write/repeat-replacement and no-op snapshot/clock assertions in T008.

## Phase 4: User Story 2 - Undo a recent choice (Priority: P1)

**Goal**: Give the user the approved single notice and reliable title-scoped Undo behavior.

**Independent Test**: Component tests prove immediate removal, exact payloads, rollback, notice text/replacement/expiry, early Undo ordering, restoration position, polite announcements, and DELETE failure handling.

### Tests for User Story 2

- [ ] T017 [US2] First write red component tests in `web/src/features/for-you/OutsideLibrarySection.test.tsx` before the corresponding implementation: own click/button payload, icon/label, title-qualified name, focusability/live-region, optimistic removal, PUT failure rollback/error and notice ownership (including active and superseded PUT failure), same-named different-ID isolation, exact notice strings, replacement reset and 10-second expiry using fake client timers, and notice/heading survival through last-card removal/refetch.
- [ ] T018 [US2] After T017 is red and before T022 implementation, write red Undo-flow tests in `web/src/features/for-you/OutsideLibrarySection.test.tsx`, referencing T017 for click, PUT failure, notice/timer/accessibility cases. Own early Undo waiting for PUT, notice consumption and duplicate prevention, PUT-success refetch guard, immediate ID-based restoration, successful reordered DELETE refetch, failed refetch after committed PUT/DELETE, DELETE request failure (re-hide only the affected card and politely announce “Undo failed”), same-ID re-mark serialization, and stale-result isolation. Verify failed DELETE completion cannot override a newer same-ID operation or its notice; test re-marking the restored same-ID card before DELETE settles and prove DELETE settles before the newer PUT is sent. Verify operations for other IDs remain independent. Preserve existing error/empty behavior and avoid duplicate test assignments from T017.

### Implementation for User Story 2

- [ ] T019 [US2] Sole owner of generated contract outputs: regenerate `web/src/api/openapi.json` from the accepted C# API contract, then regenerate `web/src/api/types.ts` from OpenAPI. Verify using the committed Verify OpenAPI drift check and TypeScript generation check by purpose. Prove the exact generated wire set `liked`, `watched`, `notInterested`.
- [ ] T020 [US2] Add typed PUT/DELETE choice operations in `web/src/features/for-you/outsideLibraryApi.ts` consuming generated API types only; do not hand-roll contract types or edit generated outputs.
- [ ] T021 [US2] Within this task, perform the design pass using current For You styles (no new style system or Palette handoff), then implement the three always-visible icon-and-label buttons (“👍 Liked it”, “✓ Watched it”, “✕ Not interested”) with title-qualified accessible names under each card reason and above View on TMDB in `web/src/features/for-you/OutsideLibrarySection.tsx`; style button/card layout in `web/src/features/for-you/OutsideLibrarySection.css`. T021 owns buttons and layout only; interactive notice behavior belongs to T022.
- [ ] T022 [US2] Own implementation of FR-010–FR-013 in `web/src/features/for-you/OutsideLibrarySection.tsx` and `web/src/features/for-you/outsideLibraryApi.ts`, after T017/T018 red tests. Implement immediate removal and PUT/refetch; correlate state by TMDb ID plus per-click operation identity; isolate same-named different-ID cards; on PUT failure restore only that card, show its independent error, and clear the notice only if the failed operation owns it. Implement exact notice copy/position, focus/live region, client-timed 10-second expiry and replacement reset, notice consumption preventing duplicate Undo, early Undo waiting for its matching PUT, immediate ID-based restoration and DELETE ordering, and guards against PUT-success refetch moving/removing a restored card including late completion. Serialize same-ID writes in user-action order so a newer mark after restoration waits for the older Undo DELETE to settle before sending PUT; stale results cannot alter the newer card or active notice, while other IDs remain independent. On DELETE request failure, re-hide only the affected card and politely announce “Undo failed”; a stale failure cannot override a newer same-ID operation or its notice. Reconcile failed refetch after either committed write to retain mutation-consistent state without revived hidden cards or duplicate restored/refill cards; successful reordered DELETE refetch drops refill and preserves restored position by ID. Keep existing error and empty handling, no new copy/actions, and layout/styling in T021.

## Phase 5: User Story 3 - Preserve local choice behavior (Priority: P1)

**Goal**: Verify local persistence, generated contract consistency, existing row behavior, and complete delivery evidence.

**Independent Test**: Run the required persistence/API/provider and web tests, preserve existing row e2e behavior, run the mark-and-Undo e2e, and capture the requested before/after evidence.

- [ ] T023 [P] [US3] Update `web/e2e/zz-dev561-outside-library.e2e.ts` and `web/e2e/zz-dev571-outside-library.e2e.ts` for the taller card while preserving their row behavior.
- [ ] T024 [P] [US3] Add a mark-and-Undo end-to-end scenario under `web/e2e/` using the connected Test URLs portal policy.
- [ ] T025 [US3] Capture the home-library Not in your library yet row before and after marking a title for the delivery PR evidence.
- [ ] T026 [US3] At Gauge's Phase 3 step 5 delivery gate after Gate 1, run Roslyn, complexity, InspectCode, mutation for eligible changed production C# projects, property tests (including the idempotent-write invariant covered at the applicable refactor/property stage), vulnerable packages, `dotnet format --verify-no-changes`, full `dotnet test`, web gates, contract generation plus Verify OpenAPI drift and TypeScript generation checks, targeted real-database/API/provider tests, and required targeted/e2e evidence. Preserve harness statuses exactly: pass/PASSED, FAILED, `SKIPPED (scope-empty)`, opt-out `SKIP`, mutation `N/A`, or `Could not run`; SKIPPED/SKIP/N/A/Could not run are not PASS, and configured thresholds remain unchanged. No separate architect/mutation run.

## Dependencies & Execution Order

### Phase Dependencies

- **Phase 1**: T001 is first. T002 and T003 depend on the Accepted receipt from T001. T004 must be satisfied before the ranking-code change in T015.
- **Phase 2**: Depends on accepted ADR and vocabulary alignment. T009 depends on T005–T007; T008 executes after T007/T009 and before T013/T014, without a parallel marker.
- **Phase 3**: T013/T014 follow T008 proof; T015 also depends on DEV-587 merge confirmation. T016 consumes the T008 receipt after T013–T015 and closes HTTP/API and provider proof before T019.
- **Phase 4**: T017 is a red-test task before T021 implementation; T018 is a sequential red-test task before T022 implementation. T019 contract generation follows backend contract proof T016. T020 follows generated types; component behavior tests cover the finished mutation flow.
- **Phase 5**: E2E and evidence follow the completed UI and API. Gates run after implementation and Gate 1 as required by the pipeline.

### User Story Dependencies

- **US1 (P1)**: Depends on accepted ADR, persistence, and DEV-587 merge confirmation for shared ranking edits.
- **US2 (P1)**: Depends on US1 API and exclusion proof plus generated OpenAPI and TypeScript contracts.
- **US3 (P1)**: Cross-cutting verification of US1 and US2; its persistence semantics are implemented with the foundational storage work.

### Parallel Opportunities

- T008 contains store-only real-DB assertions and executes after migration and T009; T016 separately owns HTTP/API/provider proof after T013–T015 and consumes rather than re-executes T008.
- T010, T011, and T012 touch distinct existing test files and may be authored in parallel after the contract and intended behavior are established.
- T017 tests precede T021; T018 then tests precede T022. They share one component test file and must be performed sequentially; do not start a corresponding implementation until its red tests exist.
- T023 and T024 use distinct e2e files and may be authored in parallel after the web flow is available.

## Implementation Strategy

### MVP First

1. Complete the accepted ADR and approved vocabulary alignment.
2. Complete choice persistence and real-database proof.
3. Complete choice API and exact-ID pre-evidence exclusion, including sibling behavior.
4. Regenerate API contracts and complete the card choice/Undo flow.
5. Complete component/e2e coverage and delivery evidence.

### Incremental Delivery

Keep all implementation after Gate 1. Do not begin follow-on work until the amending ADR is Accepted. Complete and prove persistence before depending on stored choices; complete API and exclusion proof before web consumers; regenerate OpenAPI and generated TypeScript before wiring web requests.

## Notes

- A marked title is not a seed in DEV-588. Seed weighting, background recommendation fetching, reason naming, and library carry-over belong to DEV-589.
- Batches and Show different picks belong to DEV-590.
- Preserve exact ticket route, DTO, statuses, and scope. Do not add a reversal surface, dependency, layer, or unrelated schema change.
- Follow existing backend test naming `Method_Condition_Expected`, AAA arrange/act/assert headers, assertion and mocking libraries, and existing real-database/API fixture conventions. Do not add explanatory comments; allowed exceptions are AAA test headers, justifications for intentionally empty blocks, and narrowly scoped warning suppressions with same-line justification.
- No implementation or verification is performed by this planning artifact.
