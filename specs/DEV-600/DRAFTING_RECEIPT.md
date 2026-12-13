# DEV-600 — Quill drafting receipt

**Seat**: Quill
**Date**: 2026-12-12
**Worktree**: `F:/Dev/LamuFlix.worktrees/feature-600-spec`
**Branch**: `feature/600-spec` (verified with `git branch --show-current`; HEAD `069487a6`)
**PYTHONUTF8**: set to `1` for the drafting shell
**Size**: L, no `ui:` tag

## Commands run

- `/speckit-specify` → `specs/DEV-600/spec.md` + `specs/DEV-600/checklists/requirements.md`
- `/speckit-clarify` → Clarifications session recorded in `spec.md` (grill-closed; no inventable gap)
- `/speckit-plan` → `specs/DEV-600/plan.md` + `specs/DEV-600/contracts/recommendation-rows.md`
- `/speckit-tasks` → `specs/DEV-600/tasks.md`
- `/speckit-checklist` → `specs/DEV-600/checklists/feed-composition.md`

The `before_specify` hook (`grill-with-docs`) was already satisfied by the closed grill artifacts (`brief.md`, `CONCLUSIONS.md`, `ASSUMPTIONS.md`), so it was not re-executed. The `after_tasks` hook (`speckit-analyze`) belongs to Keel and was not run.

## Files written

- `specs/DEV-600/spec.md`
- `specs/DEV-600/plan.md`
- `specs/DEV-600/tasks.md`
- `specs/DEV-600/checklists/requirements.md`
- `specs/DEV-600/checklists/feed-composition.md`
- `specs/DEV-600/contracts/recommendation-rows.md`
- `specs/DEV-600/DRAFTING_RECEIPT.md`

`plan.md` and `tasks.md` were also mirrored into the ticket private artifact directory resolved by `setup-plan.ps1` (`C:\Users\lamun\AppData\Local\LamuFlix\artifacts\LamuFlix\DEV-600\`), as with DEV-538, so Spec Kit path resolution stays consistent. The Gate 1 commit surface remains `specs/DEV-600/`.

## Sources used

- Decisions: `specs/DEV-600/brief.md` (Q1–Q6 + frozen scope + closing bar), `specs/DEV-600/CONCLUSIONS.md`, `specs/DEV-600/ASSUMPTIONS.md`.
- Facts: Maestri notes `DEV-600` and `recon-DEV-600`, the ticket text via `scripts/get-task.ps1 DEV-600`, `specs/PRODUCT.md`, the worktree source cited below.
- Templates: `.specify/templates/spec-template.md`, `plan-template.md`, `tasks-template.md`, `checklist-template.md`.
- Not edited: `brief.md`, `CONCLUSIONS.md`, `ASSUMPTIONS.md`; `docs/adr/` untouched (ADR number belongs to the Conductor/Keel); `README.md` and `CHANGELOG.md` untouched.

## Facts verified in the worktree (not decisions)

- `GET /api/recommendations/rows` does not exist yet; `RecommendationEndpoints.cs` currently maps `/movies/{id:int}/recommendations`, `/recommendations/for-you`, `/recommendations/not-in-library`, its `PUT` choice and its `DELETE`.
- `GetRecommendationsQueryHandler.HandleAsync` already performs the per-seed AboveBar/StrongReason selection, tier ordering, MMR and collection grouping that `Wanted 2`/`Wanted 6` ask to extract.
- `RecommendationLibrarySnapshot` holds `Entries` (each `MovieFeatures` + `MovieSummary`) and `CrowdLinks`; `EfRecommendationCandidateSource.GetLibraryFeaturesAsync` loads only `EnrichmentStatus.Enriched` movies. The browse port is already the decided source for `recent` and for `See all` counts (Q2/Q3), so T001 stays a field-availability inventory and decides only whether one batched read is needed for the remaining composer fields. Because `recent` comes from the browse port over any library film, a library with no enriched entries does not empty every pool: only a feed where no candidate row reaches 3 new films returns `rows: []`, and `hasSeeds` is independent of whether `rows` is empty (FR-005, FR-009).
- `MovieSummaryResponse` is `internal sealed record` at `LibraryResponses.cs:16`, already used by browse; `IMovieCatalog.BrowseAsync(MovieQuery, ct)` and `MovieSort.Added` exist.
- `HybridCache` is registered in `PersistenceServiceCollectionExtensions.cs:41`; `HybridCachedRecommendationProfileSource.InvalidateAsync` is already called from `EfMovieRepository` and `EfPlaybackHistory` — the conditional cache branch can reuse that seam.
- Ticket numeric boundaries, read from the UTF-8 ticket payload, are inclusive: runtime `≤ 100 min`, rating `≥ 7.5`, director `≥ 3` library films and `≥ 1` liked.

## needs decision

None. Grill Q1–Q6 close every inventable drafting choice; the frozen scope, closing bar and round cap are recorded in `brief.md`. No owner structural checkbox is open: the delivery changes no ticket text and departs from no constitution principle. No `needs decision:` line was raised in either analyze fix round.

## Analyze fix round (Keel's `ANALYZE_FIXES.md`, five items)

1. Constitution alignment: `plan.md` principle rows II, V, VIII and the new closed-set obligation, plus T008/T029/T030/T031 (sealed record query and handler, decorator order, input-free validation handling, `TypedResults`, cancellation, kind Enumeration with camelCase wire names).
2. Seed and feed independence: `spec.md` user-visible note, US4 scenarios 1–2, edge cases, `contracts/recommendation-rows.md` envelope, T001, T009 and T032; a seedless library can emit rows and a seeded library can return an empty feed.
3. Candidate versus emitted ordering: raw `take=50` hit set separated from the ordered pool (FR-007, FR-008, US2, T014, T018), one walk with tail ordering before the drain (FR-021, T021, T025), distinct-ID qualification and within-row uniqueness (FR-022, T022), tie-breaks moved to FR-032 and cited by T020/T024, decade edge case repaired, `items` 3–10 distinct in the contract note.
4. Task sequence and traceability: `[P]` only on T028, Phase 3–5 and 6 dependency text corrected, MVP reordered so the composer precedes the route, and T017 requires an explicit per-kind assertion matrix incl. `Rewatch` constants and `See all` (SC-002).
5. Performance thresholds: strict p95 < 1 s target separated from the > 1 s cache trigger (US5 scenarios, FR-031, SC-007, `plan.md` Performance Goals and cache branch, T037–T039), and both checklists rechecked (CHK003, CHK008, CHK018, CHK025, visible-change items).

No item required a `needs decision:` line; `brief.md`, `CONCLUSIONS.md`, `ASSUMPTIONS.md`, `ANALYZE_FIXES.md` and `docs/adr/` were not edited.

## Analyze fix round 2 (Keel's `ANALYZE_FIXES.md` Round 2 reread, four items)

1. **FluentValidation (C1)**: `plan.md` Principle V row now registers a rule-free FluentValidation validator for the input-free query instead of resolving none; the plan source layout lists `src/LamuFlix.Infrastructure/Recommendations/GetRecommendationRowsQueryValidator.cs` and the `HandlerRegistration.cs` `IValidator` registration; T031 adds the validator file, the `AddScoped<GetRecommendationRowsQueryValidator>()` / `AddScoped<IValidator<GetRecommendationRowsQuery>>(…)` pair beside the sibling recommendation registrations and the `AddHandler` call, keeping the always-`200 OK` envelope with no new input or rejection case.
2. **SC-002 test dependencies (I3)**: T015 now requires unit assertions for all four `See all` filter shapes plus the eight `null` kinds; T017 is scheduled after its actual dependencies (T009–T016, T018–T019, T025–T027) and reads as the closing assertion matrix in Phase 5 rather than Phase 3; the local phase order, dependency section, MVP and incremental delivery list now show Phase 4 scorer-parity tests before Phase 5 and composer coverage before Phase 6; T028 keeps `[P]` only from the point T008's kind closed set exists.
3. **Ordering and qualification wording (I2)**: `spec.md` Scope item 3 separates the raw `take=50` parity claim from the post-score seed/not-interested exclusion and watch partition (US2 scenario 4 aligned the same way); CHK009 now cites exclusion from the ordered candidate pool; FR-032 and T024 carry ordinal comparison on the collection key alongside title and name; the edge case now states that rows above can only reduce a candidate's new-ID count and that a candidate still qualifies when at least three distinct new IDs remain.
4. **Endpoint p95 verdict (U1)**: `plan.md` Performance Goals states p95 < 1 s as the endpoint target applying to both measurements, uncached p95 > 1 s as the cache trigger, and p95 ≥ 1 s as a miss for either endpoint measurement; the cache branch includes equality (`p95 ≥ 1 s`) in the cached miss case.

No item required a `needs decision:` line. `brief.md`, `CONCLUSIONS.md`, `ASSUMPTIONS.md`, `ANALYZE_FIXES.md` and `docs/adr/` were not edited. `plan.md` and `tasks.md` were re-mirrored into `C:\Users\lamun\AppData\Local\LamuFlix\artifacts\LamuFlix\DEV-600\`.

## Analyze fix round 3 (Keel's `ANALYZE_FIXES.md` Round 3 reread, three items)

1. **`See all` assertions (I3)**: T015 now asks for the filter fields and `count` of the four eligible kinds only — `recent`, `genreToWatch`, `director`, `actor` — and `seeAll: null` on each of the other eight, `genreLoved` included, with the corrected test mapping stated as: `genreLoved` carries a genre subject but no `See all` target, because the genre subject is independent of `See all` eligibility (FR-014, FR-020; Q3). The same four-eligible/eight-null mapping is what T017's matrix and T032's field presence assert.
2. **Similarity acceptance scenario (I2)**: `spec.md` US2 scenario 4 now sets a watched AboveBar hit ahead of an unwatched StrongReason hit in the raw set, keeps that raw order for the parity proof, and asserts the unwatched hit moves ahead of the watched one in the ordered candidate pool as a stable unwatched/watched partition preserving raw order inside each partition, matching FR-007 and T018.
3. **Phase 5 closure (I3)**: the MVP list now closes Phase 5 with T017 after T025–T027 and before the Phase 6 route, matching the phase headers, incremental delivery and this receipt; T029 and the Phase 6 dependency wording both name T020–T027 as the composer-and-coverage prerequisite; T028 stays independently runnable but gated on T008's kind closed set.

No item required a `needs decision:` line; no task or requirement count changed. `brief.md`, `CONCLUSIONS.md`, `ASSUMPTIONS.md`, `ANALYZE_FIXES.md` and `docs/adr/` were not edited. `plan.md` required no change this round and `tasks.md` was re-mirrored into `C:\Users\lamun\AppData\Local\LamuFlix\artifacts\LamuFlix\DEV-600\`.

## Plan challenge fix round (Keel's `ANALYZE_FIXES.md` Round 4, six items)

1. **Cancellation and scale (S1)**: `plan.md` Summary and the pick order state that the request token is observed between seed scoring calls and throughout the composer including between candidate placements; T014 observes it during seed fan-out, T020 while pools are ordered and candidates routed, T021 before each placement, and T029 between seed scoring calls; T025 proves cancellation between placements leaves no partial feed; T032 adds the deterministic many-seed work-stoppage test proving no later seed is scored and no partial feed is returned, tied to Phase 6 because that phase owns the handler's seed fan-out; T025 adds repeat composition of equivalent inputs with exact ties; T037 records the concurrency of the measured workload. All eligible seeds, raw `take=50` parity, existing scorer and clock behaviour and the Q4 threshold are unchanged.
2. **Endpoint and read behaviour (S2)**: `plan.md` gains an Endpoint access, response bound and read behaviour section (existing route-group access policy and shared-profile taste data, `200 OK` as successful composition, global ProblemDetails `500` with a trace ID, existing host cancellation handling, the derived one-row-per-three-distinct-films bound with no fixed row cap, and the cross-read consistency window); the contract note gains the same access, fault, bound and consistency rows; T001 cites the effective access policy and profile scope; T030 inherits the policy and documents fault and cancellation behaviour; T032 adds the dependency-fault `500`, propagated-cancellation and controlled double-read proofs; `spec.md` Scope item 1, FR-001 and the Key Entities line qualify `200 OK` as successful composition.
3. **Kind model, validator and wire tests (S3)**: `plan.md` source tree and Structure Decision split `RecommendationRowKind.cs` (closed set plus candidate-row model) from the pool builders (`RecommendationRowCatalogPools.cs`, `RecommendationRowEntityPools.cs`, `RecommendationRowSimilarityPools.cs`, `RecommendationSeeAllTargets.cs`); T008–T016 carry the new file ownership, `const` member names and values, a mutation-safe constructor and no mutable derived static state; T028, T032, T034 and the contract note fix `kind` as a DTO-backed string schema with all twelve camelCase names documented and proven by outbound JSON assertions; the rule-free validator stays, and the `plan.md` Principle V row and T031 now explain that the decorator tolerates an empty collection but Principle V requires actual FluentValidation, citing the Patron placement ruling in `CONCLUSIONS.md`.
4. **Composition and evidence boundary tests (S4)**: T025 adds the duplicate-ID novelty boundary at the three-new threshold; T027 adds exactly one unwatched hit in the full pool routing to picks; T025 proves `evidence` stays `null` on all eleven non-similarity kinds after the new-before-repeated slice, while T019 keeps the hit-evidence assertions that need no composer slice; T032 round-trips evidence text containing JSON-sensitive characters; T017 names the three new assertions in the per-kind matrix.
5. **Conditional cache and pickup (S5)**: `plan.md` cache section and T038 require the measured Q4 receipt to be quoted before any cache edit, record actual input-writer coverage of the shared tag with every gap, keep the existing profile scope and use a shared key only if recon confirms a shared profile; T039 documents the shared eviction effect and concurrent same-key behaviour; T002's STOP is restated in the tasks preamble and in the Phase 1 dependency line.
6. **Plan cleanup and mirrors (S6)**: `plan.md` drops the draft-round status wording and the seat orchestration in Approach, keeps Gate 1, the phase order and the review bar, and links [ADR 0059](../../docs/adr/0059-compose-for-you-feed.md) for the design record; the spec, contract, both checklists and this receipt are reconciled; `plan.md` and `tasks.md` are re-mirrored into `C:\Users\lamun\AppData\Local\LamuFlix\artifacts\LamuFlix\DEV-600\`.

No item required a `needs decision:` line. `brief.md`, `CONCLUSIONS.md`, `ASSUMPTIONS.md`, `ANALYZE_FIXES.md`, `PLAN_CHALLENGE_ADJUDICATION.md` and `docs/adr/0059-compose-for-you-feed.md` were not edited. Nothing was committed.

## Phase 5 assertion matrix (T017, added by Anvil, Phase B)

One row per kind (SC-002). Each cell names the test proving it; pool tests are in `tests/LamuFlix.UnitTests/Features/Recommendations/` unless noted. `Composer` = `RecommendationRowComposerTests` / `RecommendationRowComposerPropertyTests`.

| Kind | Pool membership + exclusions | Inside-row order | Subject | Rewatch | See all |
|---|---|---|---|---|---|
| `series` | `Series_UnwatchedInWatchedCollection_OrderedByCollectionThenYearNullLast` (unwatched only, watched-collection films only, disliked excluded); `Series_NoWatchedCollection_ReturnsNoRow` | same test (collection, then release year, null year last, ID tie-break) | null — `Series_UnwatchedInWatchedCollection_OrderedByCollectionThenYearNullLast`; key `series` — `CandidateRow_WithoutSubject_KeyIsKindNameOnly` | `false` constant — `Compose_RewatchConstants_AlwaysKindsTrueNeverKindsFalse` | null — `OtherEightKinds_CarryNullSeeAll` (`RecommendationSeeAllTargetsTests`) |
| `becauseYouLiked` | `BuildForSeed_RealScorer_RawHitsEqualTake50EndpointResultInOrder` (raw parity); `BuildCandidate_PartitionsUnwatchedBeforeWatchedPreservingRawOrderAndEvidence` (seed + disliked excluded); `BuildForSeed_RealScorer_CandidatePoolIsStablePartitionOfRawHits` | `BuildCandidate_PartitionsUnwatchedBeforeWatchedPreservingRawOrderAndEvidence` (stable partition); candidate order `OrderAndRoute_BecauseOrdering_UnwatchedCountTopScoreHitCountTitleThenSeedId` | seed movie — `BuildCandidate_PartitionsUnwatchedBeforeWatchedPreservingRawOrderAndEvidence`; key with subject — `CandidateRow_WithSubject_KeyIncludesSubjectId` | all-watched emitted — `Compose_BecauseRewatch_AllWatchedEmittedTrue_MixedEmittedFalse` | null — `OtherEightKinds_CarryNullSeeAll` |
| `recent` | `RecentAsync_FromBrowsePort_PreservesBrowseOrderExcludesDislikedAndCountsLibraryTotal` (any film, disliked excluded, browse-sourced); `RecentAsync_EmptyBrowse_ReturnsNoRow` | same test (browse `Added` descending preserved) | null — same test | `false` constant — `Compose_RewatchConstants_AlwaysKindsTrueNeverKindsFalse` | `{sort: Added, direction: Descending, count}` — `ForRecentAsync_UsesAddedDescendingQueryAndLibraryCount` + same pool test |
| `short` | `Short_UnwatchedAtMost100Minutes_RatingOrderUnratedLast` (unwatched, runtime ≤ 100 inclusive, disliked excluded) | same test (rating order, unrated last) | null — same test | `false` constant — `Compose_RewatchConstants_AlwaysKindsTrueNeverKindsFalse` | null — `OtherEightKinds_CarryNullSeeAll` |
| `genreToWatch` | `GenreToWatch_OneRowPerGenre_UnwatchedInRatingOrderWithGenreSubject` (one row per genre, unwatched only, disliked excluded) | same test (rating order); candidate order `OrderAndRoute_GenreAndPersonOrdering_LikedCountsThenDeterministicTieBreaks` (liked-in-genre desc, genre ID asc) | genre — same pool test (`genreToWatch:10`) | `false` constant — `Compose_RewatchConstants_AlwaysKindsTrueNeverKindsFalse` | `{genreIds: [id], count}` — `ForGenreAsync_UsesGenreIdsQueryAndCount` |
| `highlyRated` | `HighlyRated_UnwatchedAtLeast75_RatingOrderThenTitle` (unwatched, rating ≥ 7.5 inclusive, disliked excluded) | same test (rating order, then title, ID tie-break) | null — same test | `false` constant — `Compose_RewatchConstants_AlwaysKindsTrueNeverKindsFalse` | null — `OtherEightKinds_CarryNullSeeAll` |
| `romcomsLoved` | `RomcomsLoved_LikedWatchedRomanceAndComedy_RatingOrder` (liked + watched + Romance + Comedy, disliked excluded) | same test (rating order) | null — same test | `true` constant — `Compose_RewatchConstants_AlwaysKindsTrueNeverKindsFalse` | null — `OtherEightKinds_CarryNullSeeAll` |
| `genreLoved` | `GenreLoved_OneRowPerGenre_LikedWatchedInRatingOrder` (liked + watched per genre) | same test (rating order); candidate order `OrderAndRoute_GenreAndPersonOrdering_LikedCountsThenDeterministicTieBreaks` (pool size desc, genre ID asc) | genre — same pool test | `true` constant — `Compose_RewatchConstants_AlwaysKindsTrueNeverKindsFalse` | null despite genre subject — `OtherEightKinds_CarryNullSeeAll` + pool test asserts `SeeAll` null |
| `director` | `Director_AtLeastThreeFilmsAndOneLiked_PartitionUnwatchedLikedWatchedOtherWatched` (≥3 library + ≥1 liked, disliked excluded); `Director_LessThanThreeFilmsOrNoLiked_ProducesNoRow` | same first test (unwatched, then liked watched, then other watched; rating order each); candidate order `OrderAndRoute_GenreAndPersonOrdering_LikedCountsThenDeterministicTieBreaks` (liked desc, library desc, name ordinal, person ID asc) | person — same pool test (`director:100`) | strict majority of emitted — `Compose_DirectorActorRewatch_StrictMajorityWatchedEmitted` | `{directorId, count}` — `ForDirectorAsync_UsesDirectorIdQueryAndCount` |
| `actor` | `Actor_UsesMainCastIdentitiesOnly_PartitionAndSubject` (main cast `Actors`, not FullCast); `Actor_OnlyTwoMainCastFilms_ReturnsNoRowEvenWithFullCastElsewhere` | same first test (same partition as director); candidate order as director row above | person — same pool test (`actor:300`) | strict majority of emitted — `Compose_DirectorActorRewatch_StrictMajorityWatchedEmitted` | `{actorIds: [id], count}` — `ForActorAsync_UsesActorIdsQueryAndCount` |
| `highestRated` | `HighestRated_LikedFilms_RatingOrderUnratedLastExcludesDisliked` (liked only, disliked excluded) | same test (rating order, unrated last) | null — same test | `true` constant — `Compose_RewatchConstants_AlwaysKindsTrueNeverKindsFalse` | null — `OtherEightKinds_CarryNullSeeAll` |
| `decadeLoved` (incl. single-film decade) | `DecadeLoved_OneRowPerDecade_LikedInRatingOrderSingleFilmDecadeIncluded` (liked per decade, disliked/no-year excluded) | same test (rating order); candidate order `OrderAndRoute_GenreAndPersonOrdering_LikedCountsThenDeterministicTieBreaks` (liked desc, decade asc) | `{id: decadeStart, name: "decadeStart"}` — same pool test; key `decadeLoved:1980` — `DecadeRow_KeyUsesDecadeSubjectId` (`RecommendationRowKindTests`) | `true` constant — `Compose_RewatchConstants_AlwaysKindsTrueNeverKindsFalse` | null — `OtherEightKinds_CarryNullSeeAll` |

Cross-kind Phase 5 cells:

- Wire names (all 12, no numeric): `Kind_TwelveMembers_HaveExactWireNames`.
- Duplicate-ID novelty boundary at 3 new films: `Compose_FewerThanThreeDistinctNew_DuplicatesCannotCountTwiceAndRowDroppedWhole`; property form `Compose_GeneratedFeed_AtLeastThreeDistinctNewFilmsPerRow`.
- Exactly-one-unwatched-hit routing to picks / all-watched to rewatch: `OrderAndRoute_BecauseRouting_FullPoolOneUnwatchedToPicksAllWatchedToRewatch`; pool-side `BuildCandidate_EmptyOrAllWatched_HandlesPoolAndRouting`.
- Evidence null on the eleven non-similarity kinds after the new-before-repeated slice, because hits keep top evidence: `Compose_EvidenceStaysNullOnElevenNonSimilarityKindsAfterSlice_BecauseKeepsEvidence`; hit-side `BuildForSeed_RealScorer_CarriesTopEvidenceThroughPartitionAndNullWhenNoEvidence`.
- Templates, cadence, tail drain, `seen` growth, cap 10: `Compose_PickTemplateExactOrder_AlternatingTailAfterHighlyRated`, `Compose_RewatchTemplateExactOrder_TailRoundRobinEstablishedBeforeDrain`, `Compose_CadenceAfterTwoPlacedPicks_SkippedRewatchDoesNotConsumeSlot`, `Compose_DroppedPickDoesNotConsumeCadence`, `Compose_SeriesFirst_UpdatesSeenButDoesNotConsumeCadence`, `Compose_DroppedRowFilmsDoNotJoinSeen`, `Compose_NewBeforeRepeated_CutToTen_TruncatedFilmsDoNotJoinSeen`; properties `Compose_GeneratedFeed_AtMostTenCardsPerRow`, `Compose_GeneratedFeed_UniqueIdsWithinRowAndNoDislikedFilm`, `Compose_GeneratedFeed_TicketOrderPreservedInBothPartitions`, `Compose_GeneratedFeed_UnwatchedBeforeWatchedAmongNewFilmsForPartitionedKinds`, `Compose_GeneratedFeed_MixedPoolsForRecentAndLikedKindsPreserveTheirOwnOrder`, `Compose_GeneratedFeed_BecauseCardsCarryScoreOtherKindsEvidenceNull`.
- Empty / insufficient / seedless / seeded-but-empty: `Compose_EmptyAndInsufficientInputs_ProduceEmptyFeed`, `Compose_NoLikedSeedCandidates_SeedlessRecentStillEmits`, `Compose_SeededButNothingQualifies_EmptyFeed`; empty pools `CatalogPools_EmptyLibrary_ReturnNoRow`, `EntityPools_EmptyInputs_ProduceNoRows`.
- Determinism / cancellation: `Compose_RepeatComposition_IdenticalRowsAndKeys`, `Compose_GeneratedFeed_RepeatCompositionIdentical`, `Compose_CancelledToken_ThrowsAndReturnsNoPartialFeed`, `BuildForSeeds_CancelledToken_ThrowsBeforeScoring`.


## Notes

- "What the User Will See" records `Nothing visible` with the API-only rationale and the separate page follow-up (`CONCLUSIONS.md` Q6); no SMOKE check applies because no screen changes in this delivery.
- The conditional `HybridCache` branch is kept conditional in `plan.md` and `tasks.md`; no cache file is scheduled unless the measurement triggers it.
- Status is **Draft, not frozen**, in both this receipt and `plan.md`: the Phase 2 step 6 plan-challenge repairs are applied and readiness is for the step 6 reread, while recording the freeze belongs to Keel. This receipt claims no gate, no PLAN FROZEN, and no runtime acceptance.

## Plan challenge reread repair (Keel's three remaining items)

1. **Phase 4 boundary (Item 4)**: `tasks.md` T019 now proves only hit evidence — top text carried on a hit, `null` evidence for a hit without one, and that an eligible hit's text survives the raw `take=50` parity ordering — and no longer asserts the all-eleven-kind post-slice behaviour before the composer exists. That post-slice assertion moved to T025, which owns the new-before-repeated slice, and T017's matrix names T025 as its proving test. This receipt's plan-challenge item 4 now records the same split.
2. **Measurement receipt and concurrency (Item 5)**: T037 records the uncached baseline in `recon-DEV-600` **and** in the delivery-PR measurement receipt T044 carries, then records the measured Q4 receipt in the decision record `specs/DEV-600/CONCLUSIONS.md` with links to both, so T038 cites a receipt that exists rather than requiring a quotation of an absent one. The uncached evidence in recon and the build-PR receipt required by `CONCLUSIONS.md` Q4 are both preserved, and T038 no longer cites a nonexistent Q6 plan-challenge entry — it cites `CONCLUSIONS.md` Q4 and the adjudication's Sentry H3 / Ledger L4. T039 now verifies and documents the existing cache's same-key concurrency behaviour as adjudicated, adding no coalescing, throttling or stale serving.
3. **Status wording (Item 6)**: `plan.md` states `Draft, not frozen` with no analyze-round reference, and this receipt's Notes line matches it exactly.

No item required a `needs decision:` line. `brief.md`, `CONCLUSIONS.md`, `ASSUMPTIONS.md`, `ANALYZE_FIXES.md`, `PLAN_CHALLENGE_ADJUDICATION.md` and `docs/adr/0059-compose-for-you-feed.md` were not edited. `plan.md` and `tasks.md` were re-mirrored into `C:\Users\lamun\AppData\Local\LamuFlix\artifacts\LamuFlix\DEV-600\`. Nothing was committed.
