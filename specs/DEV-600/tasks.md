---

description: "Task list for DEV-600 For You rows composed feed endpoint"
---

# Tasks: For You rows — one endpoint that composes the whole feed

**Input**: Design documents from `specs/DEV-600/` — `spec.md`, `plan.md`, grill-closed `brief.md` (Q1–Q6), `CONCLUSIONS.md`, `ASSUMPTIONS.md`, `contracts/recommendation-rows.md`; Maestri notes `DEV-600`, `recon-DEV-600`; `specs/PRODUCT.md`.

**Status**: Draft for Keel's analyze round. Not PLAN FROZEN. Gate 1 remains closed pending the user's Spec Kit PR merge; no owner structural checkbox is open.

**Tests**: Required (`brief.md` Verification; ticket Done when; FR-029–FR-030; SC-002–SC-006). TDD optional. Use the existing unit, property, integration and contract test homes. No new test framework or dependency. Never mock the data-access driver for behaviour that depends on real query translation.

**Format**: `- [ ] [ID] [P?] [Story?] Description with file path`. `[P]` = parallelisable once its own prerequisites are complete (different files, no incomplete dependency). Same-file edits are never `[P]`. Shared gate, evidence and checkpoint tasks are never `[P]`.

**Conventions**: Follow the `brief.md` Plan task order — inventory → extract → compose → wire and regenerate → measure. Edit only the envelope in `plan.md`; stop for a cited Patron ruling before any other tracked file or §2.3 protected surface; stop `needs recon:` / `needs decision:` when a fact or decision is missing. No scoring, dependency, layer or schema change. No hand-edited generated OpenAPI/TypeScript/MSW. Never lower a harness threshold. No explanatory comments on changed C# beyond the three permitted exemptions. Otherwise-unassigned implementation tasks are owned by the generic Build lane; named seats own pickup, refactor, gates, review and ship per `task-pipeline`.

**Build conventions**: Keep the existing assertion and mocking libraries and `Method_Condition_Expected` naming. Use AAA headers within the permitted comment exemptions. Keep mutable or derived values out of static initialisation in mutated projects; declare literals consumed by static instances as `const`. A changed `.cs` task is complete only after ArchitectureTests and the three static-analysis gates pass for those files.

**Pipeline note**: Numbered `## Phase N:` headings below are **local `tasks.md` phase IDs** for `/implement` dispatch, not canonical `task-pipeline` phases.

**Spec-PR provenance**: After plan challenge clearance and Patron `gate1: provisional`, Bernstein coordinates and Rigger prepares/opens the DEV-600 Spec Kit PR; only the user merges; Keel records the Gate 1 merge receipt in `specs/DEV-600/CONCLUSIONS.md`. No Build task (T001+) runs before that receipt. `docs/adr/` waits for the Conductor to claim the ADR number.

---

## Local phase dependency / execution order

```text
Phase 1   T001 → T002   (field inventory + read-only pickup analysis) — blocks production edits
Phase 2   T003 → T007   (baseline, per-seed scorer/tier extraction, data-access decision, static-gate checkpoint) — blocks pools
Phase 3   T008 → T016   (US1 pools per kind + See all targets and their assertions)
Phase 4   T018 → T019   (US2 real similarity hit semantics)
Phase 5   T020 → T027 → T017   (US3 candidate order + feed walk + Rewatch + FsCheck, then the per-kind assertion matrix)
Phase 6   T028 → T036   (US4 DTOs, handler, route, integration, contract regeneration)
Phase 7   T037 → T040   (US5 measurement receipt + conditional cache)
Phase 8   T041 → T044   (refactor, full gate matrix, Size L review, PR evidence)
```

Ordering per brief: **inventory → extraction → composition → wiring/regeneration → measurement → gates/review**. No dependency cycle. T017 is kept at its own ID but runs after its test dependencies: the assertion matrix names tests written in T009–T016, T018–T019 and T025–T027, so it cannot be completed inside Phase 3.

**STOP gate**: T002's `needs recon:` STOP blocks every production edit. No Phase 2+ task — pool, composer, handler, route or contract work — starts before the field inventory and the recorded data-access decision exist.

---

## Phase 1: Pickup inventory and read-only analysis (blocks production edits)

**Purpose**: Establish what data the composer needs and what already exists, before any production edit.
**Checkpoint**: Written inventory, Keel read-only pickup analysis, and a recorded data-access decision. `STOP` on a missing read path.

- [x] T001 **Wisp** inventories `RecommendationLibrarySnapshot` / `RecommendationLibraryEntry` / `MovieFeatures` / `MovieSummary` against every composer and DTO need — `AddedAt`, genres, directors, main cast `Actors` (not `FullCast`), collection identity and name, release year, runtime, IMDb rating, watch/review/liked state, and all `MovieSummaryResponse` fields — and records, field by field, which of them the snapshot, the browse port (`IMovieCatalog.BrowseAsync` with `MovieSort.Added`) and the existing scoring context already supply. Cite the exact files and members in `recon-DEV-600`. The task is a field-availability inventory and nothing more; whether `recent` and `See all` counts come from the browse port is already decided by Q2/Q3 (FR-026; Q2). The same task cites from the worktree the effective access policy of the existing recommendation route group and the profile scope the feed reads (the shared taste state), because the route inherits that policy unchanged; it records the citation and decides no policy change (Q2, Q3; FR-001).
- [x] T002 **Keel** performs a strictly read-only pickup analysis on that inventory and records the data-access decision in `specs/DEV-600/CONCLUSIONS.md` scope: snapshot plus browse port suffice, or exactly one batched read is added next to `GetLibraryFeaturesAsync` on `src/LamuFlix.Core/Ports/IRecommendationCandidateSource.cs` and `src/LamuFlix.Infrastructure/Persistence/EfRecommendationCandidateSource.cs`. **STOP** `needs recon:` if a required read path, ordering or contract is missing (FR-026; Q2).

**Checkpoint**: T003+ unlocks only with a completed inventory and a recorded data-access decision.

---

## Phase 2: Foundational — extraction and data access (blocks all kinds)

**Purpose**: Reusable per-seed scoring and the decided data access, with today's endpoint unchanged.
**Independent Test**: The existing per-film recommendation tests pass with no modification after the extraction; ArchitectureTests and the three static gates pass on the changed files.

- [x] T003 Capture the current `/api/movies/{id}/recommendations` baseline: run the existing suite in `tests/LamuFlix.UnitTests/Features/Recommendations/GetRecommendationsQueryHandlerTests.cs` and `tests/LamuFlix.IntegrationTests/` recommendation tests, and record the green baseline in `recon-DEV-600` before refactoring.
- [x] T004 Extract the per-seed scoring and tier selection from `src/LamuFlix.Core/Features/Recommendations/GetRecommendationsQueryHandler.cs` into a reusable piece inside the same feature folder (AboveBar then StrongReason, `SelectTier`, MMR, collection grouping, evidence build), leaving `/api/movies/{id}/recommendations` behaviour identical and its wire shape unchanged (FR-027; Q2).
- [x] T005 Run the existing per-film recommendation tests unmodified and record them green after T004; no test edit is permitted for this task (FR-027; `Done when`).
- [x] T006 Implement the data-access decision from T001/T002: if the snapshot and browse port suffice, change neither port nor adapter; otherwise add exactly one batched read beside `GetLibraryFeaturesAsync` in `src/LamuFlix.Core/Ports/IRecommendationCandidateSource.cs` and `src/LamuFlix.Infrastructure/Persistence/EfRecommendationCandidateSource.cs` (never a second full library load) and add the matching test-double update in the existing fake under `tests/` (FR-026; Q2).
- [x] T007 **Gauge** runs `LamuFlix.ArchitectureTests`, `scripts/run-roslyn-analyzers.ps1`, `scripts/run-cyclomatic-complexity.ps1` and `scripts/run-jetbrains-inspectcode.ps1` on the Phase 2 changed `.cs` files, plus `dotnet format --verify-no-changes`; report each verdict honestly (exit 2 is not PASS).

**Checkpoint**: Extraction green with the old endpoint untouched; data access decided and implemented.

---

## Phase 3: User Story 1 — every row kind builds its ticket pool in its ticket order (Priority: P1) 🎯 MVP

**Goal**: All 12 pools, their orders, subjects, exclusions and `See all` eligibility.
**Independent Test**: Unit tests per kind on fixed libraries assert membership, watched/liked/not-interested handling, inside-row order, subject identity, and `See all` presence and filter.

- [x] T008 [US1] Add the kind closed set and the candidate-row model in `src/LamuFlix.Core/Features/Recommendations/RecommendationRowKind.cs`: the twelve identities MUST be a sealed SmartEnum-style Enumeration in Core — never a project-owned C# `enum` — with members named exactly the ticket's camelCase strings, member name and value declared as `const` literals, an empty or expression-bodied constructor because it is called only from static initialisation, no mutable derived static state, and serialization by name, so the existing camelCase strings stay on the wire and no numeric value crosses the API. The same file holds the candidate-row model (subject, deterministic `key`, `seeAll` target, items); pool construction stays out and lives in the pool-builder files T009–T015 own (FR-003, FR-004; constitution closed-set Enumeration rule, `constitution.md:1091`; precedent `StatusState`/`StatusKind`; `AGENTS.md` static-initialisation guidance). No new dependency. Its tests in `tests/LamuFlix.UnitTests/Features/Recommendations/RecommendationRowKindTests.cs` prove the twelve wire names and the two `key` forms.
- [x] T009 [US1] Build the `series` and `recent` pools in `src/LamuFlix.Core/Features/Recommendations/RecommendationRowCatalogPools.cs` with their tests in `tests/LamuFlix.UnitTests/Features/Recommendations/RecommendationRowCatalogPoolsTests.cs`: unwatched films in a collection that has a watched film ordered by collection then release year; `recent` any film minus disliked in `AddedAt` descending sourced from the browse port, independent of enrichment and of any seed (FR-006, FR-009, FR-019).
- [x] T010 [US1] Build the `short` and `highlyRated` pools in `src/LamuFlix.Core/Features/Recommendations/RecommendationRowCatalogPools.cs` with their tests: unwatched runtime ≤ 100 min and unwatched rating ≥ 7.5, both rating order with unrated last then title (FR-010, FR-012, FR-019).
- [x] T011 [US1] Build the `genreToWatch`, `genreLoved` and `decadeLoved` pools in `src/LamuFlix.Core/Features/Recommendations/RecommendationRowEntityPools.cs` with their tests in `tests/LamuFlix.UnitTests/Features/Recommendations/RecommendationRowEntityPoolsTests.cs`: one candidate row per genre, unwatched vs liked-and-watched membership, rating order, `rewatch` constant, subject = genre (FR-011, FR-014); one candidate row per decade over that decade's liked films with `{ id: <decadeStart>, name: "<decadeStart>" }` subject (FR-018).
- [x] T012 [US1] Build the `romcomsLoved` and `highestRated` pools in `src/LamuFlix.Core/Features/Recommendations/RecommendationRowCatalogPools.cs` with their tests: Romance-and-Comedy liked-and-watched; all liked; both rating order (FR-013, FR-017).
- [x] T013 [US1] Build the `director` and `actor` pools in `src/LamuFlix.Core/Features/Recommendations/RecommendationRowEntityPools.cs` with their tests: ≥ 3 library films and ≥ 1 liked film, ordering unwatched then liked watched then other watched each rating order, actor over `Actors` not `FullCast`, subject = person (FR-015, FR-016).
- [x] T014 [US1] Build the `becauseYouLiked` candidate pool assembly on top of T004's extracted scorer in `src/LamuFlix.Core/Features/Recommendations/RecommendationRowSimilarityPools.cs` with its tests in `tests/LamuFlix.UnitTests/Features/Recommendations/RecommendationRowSimilarityPoolsTests.cs`: keep the raw `take=50` hit set from T004 separate from the ordered candidate pool, then form the pool as that raw set minus seed and disliked, stable-partitioned into unwatched hits in raw hit order followed by watched hits in raw hit order, one candidate row per liked seed, subject = seed movie, and observe the request token between seed scoring calls so cancellation stops the fan-out (FR-007, FR-008; depends on T004, T008).
- [x] T015 [US1] Implement the `See all` targets and counts in `src/LamuFlix.Core/Features/Recommendations/RecommendationSeeAllTargets.cs` using `MovieQuery` (`MovieSort.Added` for `recent`, `GenreIds`, `DirectorId`, `ActorIds`) against the browse port, and add unit tests in `tests/LamuFlix.UnitTests/Features/Recommendations/RecommendationSeeAllTargetsTests.cs` asserting **all four eligible kinds' filter fields and counts** — `recent` with `sort: Added` / `direction: Descending`, `genreToWatch` by `genreIds`, `director` by `directorId`, `actor` by `actorIds`, each with its `count` asserted against Library semantics — plus `seeAll: null` on each of the other **eight** kinds, `genreLoved` among them, since the genre subject is independent of `See all` eligibility (FR-014, FR-020; Q3; depends on T008, T013).
- [x] T016 [US1] Add the kind-level edge-case tests in the three pool test files (`RecommendationRowCatalogPoolsTests.cs`, `RecommendationRowEntityPoolsTests.cs`, `RecommendationSeeAllTargetsTests.cs`): disliked exclusion everywhere, empty pools produce no candidate row, inclusive `≤ 100 min` / `≥ 7.5` boundaries, unrated-last ordering, a single-film decade, and a genre/director/actor with no eligible film (FR-019; depends on T009–T015).

**Checkpoint**: Every kind's pool and `See all` target proven independently; no feed walk needed yet, and T017 still waits for its Phase 4 and Phase 5 test dependencies.

---

## Phase 4: User Story 2 — liked seeds reuse today's real similarity hits (Priority: P1)

**Goal**: `becauseYouLiked` cards are exactly today's per-film endpoint semantics.
**Independent Test**: take=50 ordering, tier order, seed and disliked exclusion, evidence carry-through.

- [x] T018 [US2] Add unit tests in `tests/LamuFlix.UnitTests/Features/Recommendations/RecommendationRowSimilarityPoolsTests.cs` proving scorer parity first — the raw hit set for a seed equals today's `take=50` result set in the endpoint's order — and then the ordered candidate pool: the same set minus the seed and disliked films, unwatched hits first then watched hits, each partition preserving the raw hit order (FR-007, FR-008; depends on T014).
- [x] T019 [US2] Add unit tests in the same file proving top evidence text is carried on a hit, that `evidence` is `null` for a hit with no evidence, and that an eligible hit's text survives the raw `take=50` parity ordering unchanged, without changing the existing evidence builder in `src/LamuFlix.Core/Features/Recommendations/SimilarityScorer.cs` (FR-008; `Wanted 2`; depends on T014, after T018). The post-slice null-evidence coverage for the eleven non-similarity kinds is asserted in T025, because it needs the Phase 5 composer's new-before-repeated slice.

**Checkpoint**: Real-hits semantics proven without new scoring.

---

## Phase 5: User Story 3 — the composer walks the feed and qualifies rows (Priority: P1)

**Goal**: The `Wanted 4` walk, qualification, partition, cap, `seen` and `Rewatch`.
**Independent Test**: Unit plus FsCheck coverage of template order, series first, the 3-new-films boundary, new-then-repeated, cap 10, cadence, `seen` growth, per-kind `Rewatch`, deterministic tie-breaks.

- [x] T020 [US3] Implement per-kind candidate ordering in `src/LamuFlix.Core/Features/Recommendations/RecommendationRowComposer.cs` exactly as `Wanted 3` states: `becauseYouLiked` unwatched-hit count, top hit score, hit count, title; `genreToWatch` liked films in that genre; `genreLoved` pool size; `director`/`actor` liked then library count then name; `decadeLoved` liked count then decade (FR-007, FR-011, FR-014, FR-015, FR-018). In the same implementation, route each `becauseYouLiked` candidate to the pick or rewatch sequence from its full pool before the walk starts — at least one unwatched hit → pick, none → rewatch (FR-025) — and observe the request cancellation token while the pools are ordered and while candidates are routed.
- [x] T021 [US3] Implement the feed walk as **one** walk in `src/LamuFlix.Core/Features/Recommendations/RecommendationRowComposer.cs`: series first (updates `seen`, not a placed pick), then the pick template and the rewatch template driven by a single rewatch cursor; skip absent slots and dropped rows without consuming the cadence; place the next qualifying rewatch row after every 2 placed picks; establish the tail round-robin order over the remaining rewatch streams before draining, and continue that same order when picks run out, with no second traversal (FR-021, FR-023; Q5). Observe the request cancellation token before each candidate placement and after each emitted row, so a cancelled request stops between placements rather than returning a partial feed.
- [x] T022 [US3] Implement qualification and card selection in `src/LamuFlix.Core/Features/Recommendations/RecommendationRowComposer.cs`: qualify on at least 3 **distinct** film IDs appearing in no row emitted above, distinctness by film ID so a duplicate cannot count twice, or drop the row whole; emitted cards are the new films in row order then the repeated films in row order, cut to 10, with no film repeated inside one row; only emitted cards update `seen` (FR-022, FR-023).
- [x] T023 [US3] Implement `rewatch` derivation from the emitted cards in `src/LamuFlix.Core/Features/Recommendations/RecommendationRowComposer.cs`: all watched for `becauseYouLiked`, strict majority for `director`/`actor`, `false` for "no" kinds, `true` for "always" kinds (FR-024).
- [x] T024 [US3] Implement the deterministic ascending domain-ID tie-breaks after every explicit ticket sort key in `src/LamuFlix.Core/Features/Recommendations/RecommendationRowComposer.cs` and the kind ordering, per the cited tie-break requirement rather than the row-key format: ordinal string comparison on the ticket-named title key, the name keys **and the collection key**, and null release year last in `series` (FR-032; `ASSUMPTIONS.md`; Q5).
- [x] T025 [US3] Add the composer unit tests in `tests/LamuFlix.UnitTests/Features/Recommendations/RecommendationRowComposerTests.cs`: series-first ordering, the exact pick and rewatch templates, the cadence after two picks, a skipped or non-qualifying rewatch candidate not consuming a cadence slot, dropped rows not consuming cadence, the tail draining in the round-robin order established before the drain once picks run out, the 3-new-distinct-films boundary including a pool whose repeated and duplicate IDs cannot reach it, the 10-card cap, no duplicate film inside one row, `seen` growth only from emitted cards, every `Rewatch` case, repeat composition of equivalent inputs with exact ties yielding identical rows and keys, cancellation observed between candidate placements leaving no partial feed, and that `evidence` stays `null` on all eleven non-similarity kinds after the new-before-repeated slice (FR-021–FR-024, FR-032; FR-008; Q5).
- [x] T026 [US3] Add FsCheck properties tagged `Category=Property` in `tests/LamuFlix.UnitTests/Features/Recommendations/RecommendationRowComposerPropertyTests.cs`: at most 10 cards; at least 3 distinct new films per emitted row; unique IDs within a row; `becauseYouLiked` cards only AboveBar/StrongReason; ticket order preserved in the new prefix and the repeated suffix across all 12 kinds; unwatched-before-watched among new films for `becauseYouLiked`, `director`, `actor`, `series`, `short`, `genreToWatch`, `highlyRated`, `romcomsLoved`, `genreLoved` and **not** asserted for `recent`, `highestRated`, `decadeLoved`; no disliked film; per-kind `Rewatch`; mixed watched/unwatched pools for `recent` and the applicable liked kinds (FR-029; Q1).
- [x] T027 [US3] Add the empty and insufficient-input tests: empty library, no liked film, a library with no enriched entries that may still emit `recent`, a seeded library whose feed is empty, a **mixed-watch** candidate routed to the pick sequence and an **all-watched** candidate routed to rewatch each from its full pool, a candidate with exactly one unwatched hit in its full pool routing to picks, and a library that yields zero qualifying rows (FR-005, FR-021–FR-025; depends on T025).
- [x] T017 Record the per-kind test-to-requirement map in `specs/DEV-600/DRAFTING_RECEIPT.md` as an explicit assertion matrix — one row per kind covering pool membership, exclusion rules, inside-row order, subject identity, the `Rewatch` constant or majority rule, and `See all` presence plus filter fields — naming the test that proves each cell, so SC-002 is traceable for all twelve kinds. The matrix also names the duplicate-ID novelty boundary at the three-new threshold, the exactly-one-unwatched-hit routing to picks, and the evidence-is-null assertion on the eleven non-similarity kinds after slicing, proved by T025. Scheduled here, not in Phase 3, because the matrix names the Phase 4 similarity-order tests and the Phase 5 emitted-card `Rewatch`, qualification and cadence tests (SC-002; depends on T009–T016, T018–T019, T025–T027).

**Checkpoint**: Composition proven independently of the endpoint, and T017's per-kind assertion matrix complete over the Phase 3–5 tests.

---

## Phase 6: User Story 4 — one route answers the whole feed (Priority: P1)

**Goal**: The frozen wire contract, its registration, and the contract chain.
**Independent Test**: HTTP and one Postgres integration test; `OpenApiContractTests`; regenerated artifacts.

- [x] T028 [P] [US4] Add the wire DTOs (envelope, row, item, subject, `seeAll`) in `src/LamuFlix.Api/Endpoints/RecommendationRowsDto.cs`, reusing `MovieSummaryResponse` and declaring `kind` as a **string** property that the OpenAPI document renders as a DTO-backed string schema — not a C# `enum` and not a numeric schema — carrying all twelve permitted camelCase names documented on the property. `[P]` applies only once this task's own prerequisite exists — T008's kind closed set and wire spelling — so it is never started before that (FR-002, FR-003).
- [x] T029 [US4] Add `src/LamuFlix.Core/Features/Recommendations/GetRecommendationRowsQuery.cs` as a **sealed record** with no members and `GetRecommendationRowsQueryHandler.cs` as a **sealed** handler: load library features and the scoring context once, score every eligible liked seed in memory observing the request token between seed scoring calls and stopping without a partial feed when it is cancelled, build and order the pools, compose, and return the feed with `hasSeeds` per FR-005 (FR-005, FR-021, FR-026; constitution Principle II; depends on T006, T020–T027).
- [x] T030 [US4] Map `GET /api/recommendations/rows` in `src/LamuFlix.Api/Endpoints/RecommendationEndpoints.cs` with no parameters, returning `TypedResults` through a `Results<…>` union with `.Produces<>` on the envelope, propagating the `CancellationToken` through every async path, and mapping the Core result to the DTOs including `evidence`, `key`, `subject`, `seeAll` and `kind` serialized by name. It answers `200 OK` on successful composition including an empty feed, leaves unexpected faults to the existing global ProblemDetails `500` mapping and cancellation to the existing host handling, and inherits the recommendation route group's access policy unchanged (FR-001, FR-002, FR-004, FR-020; constitution API rules: `TypedResults`, cancellation end to end; depends on T028, T029).
- [x] T031 [US4] Register the new query in `src/LamuFlix.Api/HandlerRegistration.cs` beside the sibling recommendation registrations (authorized edit, `CONCLUSIONS.md` Q2): add the `AddScoped<GetRecommendationRowsQueryValidator>()` / `AddScoped<IValidator<GetRecommendationRowsQuery>>(…)` pair and the `AddHandler` call exactly as `GetRecommendationsQuery` is registered, and add `src/LamuFlix.Infrastructure/Recommendations/GetRecommendationRowsQueryValidator.cs` as a **sealed rule-free** `AbstractValidator<GetRecommendationRowsQuery>` with an empty-bodied constructor and no `RuleFor` call. Principle V requires FluentValidation on every query, and a decorator that resolves an empty validator collection runs no validator, so this registered rule-free validator is the compliance point rather than an optional extra; the rule-free validator keeps the input-free contract intact — no new request input, no rejection case, and the always-`200 OK` success envelope unchanged — while the composed order stays Tracing → Logging → Validation → handler. This placement and its `HandlerRegistration.cs` wiring were ruled Principle V-forced within Q2/Q3 (`CONCLUSIONS.md`, phase 2 plan challenge). Do not invent a rule and do not route around the decorator (FR-001; constitution Principles II and V; depends on T029).
- [x] T032 [US4] Add unit/HTTP tests in `tests/LamuFlix.UnitTests/Features/Recommendations/` and `tests/LamuFlix.IntegrationTests/` covering seed and feed independence: `hasSeeds: true` with an empty feed; `hasSeeds: false` with qualifying rows from a seedless library (seedless composition); `rows: []` only when no candidate row qualifies; `key` formats; subject shapes including the decade form; `evidence` nullability; `seeAll` field presence and count semantics; no disliked film anywhere; and no duplicate film in one row (FR-002, FR-005, FR-020, FR-030; depends on T030). The same suite adds: outbound JSON assertions proving all twelve camelCase `kind` names serialize as strings and no numeric value appears; an eligible hit whose evidence text contains JSON-sensitive characters round-tripping unchanged; a deterministic many-seed work-stoppage test over a controlled scoring seam proving cancellation prevents any later seed being scored and returns no partial feed; a controlled dependency fault proving the global ProblemDetails `500` mapping with a trace ID; propagated cancellation that never yields an empty success; and a controlled pair of different snapshot and browse observations proving `recent` order and `seeAll.count` come from the browse port and the matching Library filter (FR-005, FR-008, FR-020, FR-026; Q2, Q3).
- [x] T033 [US4] Add one composed-feed integration test through `WebApplicationFactory` and real Postgres in `tests/LamuFlix.IntegrationTests/` proving the route returns a composed feed end to end with at least one qualifying row of each shape the fixture supports (FR-030; depends on T032).
- [x] T034 [US4] Add `GET /api/recommendations/rows` to `OpenApiContractTests` `ExpectedOperations` in `tests/LamuFlix.IntegrationTests/OpenApiContractTests.cs` and extend the schema assertions for the envelope and the DTO-backed `kind` string schema, proving the document lists the closed set of twelve permitted camelCase names and no numeric alternative (FR-003, FR-028; depends on T030).
- [x] T035 [US4] Regenerate the contract: run the suite with `LAMUFLIX_REGENERATE_OPENAPI=true`, then `npm run generate:api` in `web/`; verify `web/src/api/openapi.json`, `web/src/api/types.ts` and `web/src/mocks/handlers.ts` changed only as generated, with no hand edit (FR-028; depends on T034).
- [x] T036 [US4] **Gauge** runs `LamuFlix.ArchitectureTests` and the three static-analysis gates plus `dotnet format --verify-no-changes` on all Phase 3–6 changed `.cs` files before the phase is called complete.

**Checkpoint**: Route live, contract in sync, existing endpoints unchanged.

---

## Phase 7: User Story 5 — measure first, cache only on evidence (Priority: P2)

**Goal**: An honest performance receipt and, only if triggered, the cache branch.
**Independent Test**: Recorded measurement with conditions; cache tests only when the branch opens.

- [x] T037 [US5] Measure the uncached route on the home library and record p95, sample size, warmup conditions, the concurrency of the measured workload (requests in flight: serial or concurrent, and how many) and the four shape counts (rows, `becauseYouLiked` rows, distinct films, unwatched films reached) in `recon-DEV-600` and in the delivery-PR measurement receipt T044 carries, treating the wireframe figures as reference only; this uncached baseline is recorded whichever measured case follows. T037 also records the measured Q4 receipt in the decision record `specs/DEV-600/CONCLUSIONS.md`, linking the `recon-DEV-600` baseline and the delivery-PR receipt, so T038 cites a receipt that exists instead of an absent one (FR-031; SC-007; Q4; `CONCLUSIONS.md` Q4 baseline and PR-receipt ruling).
- [x] T038 [US5] Compare the measured uncached p95 against both thresholds and record the verdict: below 1 s records the strict target as met and no cache or persistence write-path file is edited; exactly 1 s records the strict target as missed with the cache still unactivated, because the branch requires a value above 1 s; above 1 s opens the cache branch, caching the composed feed in the existing `HybridCache` under a tag invalidated on the taste-profile write paths, wiring only `src/LamuFlix.Infrastructure/Persistence/EfMovieRepository.cs`, `EfPlaybackHistory.cs`, and minimal `HybridCachedRecommendationProfileSource.cs` / `PersistenceServiceCollectionExtensions.cs` (FR-031; Q4; depends on T037). No cache edit starts before T037's measured Q4 receipt is recorded in the decision record `specs/DEV-600/CONCLUSIONS.md`, with the uncached evidence kept in `recon-DEV-600` and on the delivery PR, and the receipt is quoted from there (`CONCLUSIONS.md` Q4; `PLAN_CHALLENGE_ADJUDICATION.md` Sentry H3 and Ledger L4). If the branch opens, record the actual input-writer coverage of the shared tag against the feed's inputs with every gap, preserve the existing profile scope, and keep one shared key only if pickup recon confirms a shared profile (Q4).
- [x] T039 [US5] If the cache branch opened, add freshness tests on both write paths, verify and document the existing cache's behaviour for concurrent requests to the same key without adding coalescing, throttling or stale serving, and remeasure the home-library p95, reporting explicitly whether the cached endpoint now meets the strict p95 < 1 s target; if it did not open, add no cache test and record the measured outcome instead (FR-031; Q4; `PLAN_CHALLENGE_ADJUDICATION.md` Sentry M1; depends on T038).
- [x] T040 [US5] If no authorized home-library run is available, record the performance criterion as `acceptance pending` with its blocking reason and activate no cache (FR-031; SC-007; Q4).

**Checkpoint**: Performance either measured with a decision or honestly pending.

---

## Phase 8: Polish and cross-cutting concerns

**Purpose**: Refactor, full gate matrix, Size L review and PR evidence.

- [x] T041 **Cog** runs `/refactor` on the changed code: bring cyclomatic complexity to the refactor threshold, remove duplication, and add FsCheck properties only where the ticket's property list already requires them; no behaviour change.
- [ ] T042 **Gauge** runs the full matrix on the rebased head: `dotnet build`, `dotnet test`, `dotnet format --verify-no-changes`, `scripts/run-roslyn-analyzers.ps1`, `scripts/run-cyclomatic-complexity.ps1`, `scripts/run-jetbrains-inspectcode.ps1`, `scripts/run-property-tests.ps1`, `scripts/run-mutation.ps1` (whenever `src/` C# changed; never `--since`), `scripts/run-vulnerable-packages.ps1`, `scripts/run-web-gates.ps1`; report `SKIPPED`/`SKIP`/`NOT APPLICABLE`/`Could not run` distinctly from PASS and record each verdict.
- [ ] T043 Size L review under the written closing bar: Gauge's pre-pass then Sentry Risk, Ledger Standards and Compass Spec reports on the reviewed head; every verified in-scope finding at any severity closed with fix evidence or an explicit allowed disposition with rationale; at most two review rounds with at most two fix commits each; a third fix commit in one round blocks and cap-exhausted items go to owner review on the PR.
- [ ] T044 Prepare the delivery PR evidence: the merge-bar proof lines, the measurement receipt or `acceptance pending`, the per-kind test map, and every gate verdict; the PR title takes the form `DEV-600 - {subject}`; no claim the receipts do not support.

---

## Dependencies & Execution Order

### Phase Dependencies

- **Phase 1 (T001–T002)**: no prerequisites beyond Gate 1; blocks every production edit. T002's `needs recon:` STOP halts all later phases until the field inventory and data-access decision are recorded.
- **Phase 2 (T003–T007)**: depends on Phase 1; blocks all kinds and the handler.
- **Phase 3 (T008–T016)**: depends on Phase 2. T008 lands the closed set, the candidate-row model and the wire-name tests first; T009, T010 and T012 follow in order because they share `RecommendationRowCatalogPools.cs` and its test file; T011 and T013 follow in order because they share `RecommendationRowEntityPools.cs` and its test file; T014 owns `RecommendationRowSimilarityPools.cs` and depends on T004/T008; T015 owns `RecommendationSeeAllTargets.cs` plus its four filter-shape assertions and the eight null cases and depends on T008/T013; T016 closes the phase across the three pool test files. No task in this phase is `[P]`. T017 is not part of this phase: its matrix names tests that do not exist until Phase 4 and Phase 5.
- **Phase 4 (T018–T019)**: depends on T014; both edit one test file, so they run in order. These scorer-parity and evidence tests close before Phase 5 starts, because the composer consumes the ordered candidate pool they prove.
- **Phase 5 (T020–T027 then T017)**: depends on Phases 3–4; T020–T024 are sequential within one file; T025–T027 depend on them; T017 then records the per-kind assertion matrix over the tests written in T009–T016, T018–T019 and T025–T027.
- **Phase 6 (T028–T036)**: T028 is `[P]` only once its own DTO prerequisite, T008's kind closed set and wire spelling, exists; `RecommendationRowsDto.cs` is a disjoint file from the Phase 5 Core composer work, so it can run beside that work once unblocked. T029 depends on Phase 5 (T020–T027), including the composer and property tests and T017's matrix, so the handler and route follow the composed walk and its proven coverage, never precede them; T030–T035 are sequential per file; T032 carries the many-seed cancellation work-stoppage proof, the fault and cancellation host checks, the outbound kind-name assertions and the read-source observation because Phase 6 owns the handler's seed fan-out; T036 closes the phase.
- **Phase 7 (T037–T040)**: T037 depends on a runnable endpoint (Phase 6); T038–T040 depend on T037.
- **Phase 8 (T041–T044)**: depends on all prior phases.

### Within Each User Story

- Tests may precede implementation (TDD optional) but MUST fail before implementation where written first.
- Pool before ordering; ordering before walk; walk before endpoint; endpoint before contract regeneration; regeneration before measurement. The composer's ordering, single walk and qualification (T020–T024) land before the handler that consumes them (T029). The per-kind assertion matrix (T017) closes only after the similarity-order tests (T018–T019) and the composer tests (T025–T027) exist.

### Parallel Opportunities

- `[P]` is reserved for genuinely disjoint files whose prerequisites are already satisfied: T028 (`src/LamuFlix.Api/Endpoints/RecommendationRowsDto.cs`) is the only `[P]` task in this list, because that file is disjoint from the Phase 5 Core composer work — and it is `[P]` only from the point T008's kind closed set exists.
- No Phase 3, Phase 4, Phase 5 or gate task is `[P]`: the Phase 3 builders share two pool files and their test files (`RecommendationRowCatalogPools.cs`, `RecommendationRowEntityPools.cs`), T014's similarity pool consumes T004's extraction and the T008 model, T015 attaches `See all` targets to the rows T009–T013 build, T018–T019 share one test file, and T020–T026 share the composer and its two test files — all of those run in order. T017 writes `DRAFTING_RECEIPT.md` but is scheduled after its test dependencies, so it is never parallel with them.
- No gate, checkpoint, evidence or measurement task is parallel.

---

## Implementation Strategy

### MVP First (the composed feed, then the route)

1. Phase 1 inventory, Phase 2 extraction.
2. Phase 3 pools (T008–T016), in order, with the `See all` filter-shape assertions.
3. Phase 4 scorer-parity and evidence tests (T018–T019) over the real hit set: the raw `take=50` semantics are proven before the composer consumes them.
4. Phase 5 composer over those pools: candidate ordering and routing (T020), the single walk (T021), qualification and cards (T022), `Rewatch` (T023), tie-breaks (T024), then the composer and property coverage (T025–T027) and T017's per-kind assertion matrix, which closes Phase 5 because it names those tests. T029 requires T020–T027, so the route cannot come first.
5. Phase 6 DTO, handler, route, integration test and contract regeneration.
6. Phase 7 measurement, then Phase 8 gates and review. The walk's edge and property coverage (T025–T027) closes before the delivery is reported complete.

### Incremental Delivery

1. Extraction green with the old endpoint untouched.
2. Pools + tests per kind, including the `See all` filter shapes.
3. Scorer-parity and evidence tests over the real hit set.
4. Composer walk + properties.
5. Per-kind assertion matrix once the tests above exist.
6. Route + contract regeneration.
7. Measurement receipt, then the conditional cache only if evidence demands it.

### Stop conditions

- `needs recon:` — a required read path, ordering or contract is missing at T001/T002.
- `needs decision:` — a gap the brief does not close; report and stop rather than invent.
- blocked — a third fix commit in one review round, or a finding that proves the plan wrong.

---

## Notes

- `[P]` marks different-file work with no incomplete dependency; same-file edits are never parallel.
- Every task names its file path; no task relies on conversation context.
- The conditional cache branch stays unopened unless T037 measures p95 > 1 s.
- Exit 2 from a gate is never PASS.
- Commit messages start `DEV-600 - {subject}`; PR titles take the same form.

## Remediation round 1 (Phase 4 step 4, baseline `03ef08ab`)

- [x] R1.1 [Sentry M1/Ledger F2, Medium] Remove unused `ForRecentAsync`, `BuildForSeeds`, public `HasUnwatchedHit`, `WithSeeAll` and unread `Seed` member; drop their tests, keep live `RecentAsync`, composer routing, cancellation and T018 `RawHits` coverage.
- [x] R1.2 [Ledger F1, Medium] Delete the explanatory row-kind XML comment from `RecommendationRowsDto.cs`.
- [x] R1.3 [Ledger F3, Medium] Share one embedding-validity predicate between `GetRecommendationRowsQueryHandler` and `GetRecommendationsQueryHandler`; preserve both caller guards and arithmetic.
- [x] R1.4 [Compass C1, Low] Make `count` the only required `RecommendationRowSeeAllDto` field in OpenAPI; regenerate OpenAPI/TypeScript/snapshot and assert required keys.
- [x] R1.5 [Sentry L5, Low] Constrain See all `sort` to `Added` and `direction` to `Descending` in OpenAPI; assert both constraints, keep wire values/omission intact.
