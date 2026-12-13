# Implementation Plan: Not in your library yet as one paged, sorted and filtered list

**Branch**: `feature/601-spec` | **Date**: 2026-12-12 | **Spec**: `specs/DEV-601/spec.md`

**Input**: Feature specification at `specs/DEV-601/spec.md`, grounded in `specs/DEV-601/brief.md`, `specs/DEV-601/CONCLUSIONS.md` Q1–Q7, `specs/DEV-601/ASSUMPTIONS.md`, the `recon-DEV-601` note, the `DEV-601` task note and `specs/PRODUCT.md`.

## Summary

Replace the `batch` outside-library contract in place with one paged list. Materialize the whole admitted, collection-deduplicated candidate list once in match-rank order, keeping the best-ranked film per positive collection and every uncollected film, with each card retaining its formatted `reason` and its full eligible seed provenance as `movie:` and `tmdb:` keys. Pin that list as one immutable in-process visit snapshot when `page` is 1, serve later pages from the same pinned list, and rebuild once on a cold, expired or choice-invalidated miss. The visit build performs whole-list collection selection exactly once over the ranked candidates; every response then applies the fixed five-stage pipeline to that one captured list: cross-filtered facets, then the conjunctive seed and decade filters with `totalCount`, then the requested sort with match-rank and `tmdbId` tie-break, then the 64-bit page slice. Selection never re-runs during a response.

Cut the query, validator and endpoint over to `page`, `pageSize`, `sort`, `seed` and `decade`, return the paged envelope with facets, remove `batch` completely, and keep the choice `PUT`/`DELETE` contracts unchanged. Prove runtime JSON and `400` behavior, regenerate OpenAPI and its Verify baseline, then generate TypeScript and adapt only the gate-forced existing For You transport, fixtures and mocks. No new project, dependency, layer, schema, ADR or public visit token.

## Technical Context

**Language/Version**: C# on .NET 10; TypeScript with React 19 and Vite.

**Primary Dependencies**: Existing LamuFlix dependencies only — FluentValidation, EF Core, xUnit, FsCheck, Verify, React Query. No new dependency.

**Storage**: No schema or migration change. The visit snapshot is an immutable in-process value with a bounded lifetime stamped from the injected `TimeProvider`; persistent evidence, choices and quota rows keep their current stores.

**Testing**: Existing xUnit, FsCheck property, integration (`WebApplicationFactory`, Testcontainers, Verify) and Vitest suites named for the baseline endpoint caller and its tests in `recon-DEV-601:44-45` and for the options and settings surfaces in `recon-DEV-601:50-59`. Contract flow is C# DTO → OpenAPI → generated TypeScript, refreshed through `LAMUFLIX_REGENERATE_OPENAPI=true` and the existing Verify baseline.

**Target Platform**: Existing .NET Web API and web application.

**Project Type**: Multi-project web application with a vertical-slice .NET backend and a React frontend.

**Performance Goals**: One admission build per visit boundary, at most 20 live OMDb lookups per build, zero live lookups on a reused visit, and one immutable list read per request. Facets are computed in a single pass over the pinned list.

**Constraints**: Keep the IMDb floors (6.5 and 1,000 votes) and the existing per-request OMDb budget. Single-user host model, no public visit identifier, no cross-process cache requirement. Offsets computed in 64 bits. Validation before any disabled-TMDb short-circuit. Integration and persistence tests where actual provider translation matters; no mocking of the data-access driver.

**Scale/Scope**: One GET contract, one query, one validator, one handler path, one selection and ranking path, the existing candidate source, the contract artifacts and the gate-forced existing web caller files.

## Constitution Check

- **Principles I and II (ports and adapters, explicit handlers):** keep the feature-organized Core, the port/adapter boundary and the explicit handler plus validation decorator; extend the existing query and candidate-source contract instead of adding a layer or mediator. The approved production adapter `EfRecommendationCandidateSource`, the existing choice handlers `RecordOutsideLibraryChoiceCommandHandler` and `RemoveOutsideLibraryChoiceCommandHandler`, and the composition in `HandlerRegistration.cs` all carry the change so the port has a working implementation and both successful choice writes invalidate the snapshot that GET reads.
- **Principle III (typed filters) and IV (enrichment state machine):** unchanged.
- **Coding Conventions (Enumerations):** the closed sort set is an Enumeration in Core, following the existing `MovieSort : SmartEnum<MovieSort, int>` pattern in `src/LamuFlix.Core/Library/MovieSort.cs`; the endpoint parses the exact lowercase wire tokens (`match`, `title`, `year`) to that typed member with `TryFromName`. The public query contract keeps the three lowercase tokens and the `400` at the transport versus `422` at the validator split.
- **Principle V (validated inputs, consistent errors):** parse raw query values at the endpoint via the existing `BadHttpRequestException` → `400` ProblemDetails path with `traceId`, before the disabled-TMDb short-circuit, and mirror the same domain invariants in `GetOutsideLibraryRecommendationsQueryValidator` so decorator failures stay `422`.
- **Principle VI (observability) and VII (configuration, deterministic time):** use the injected `TimeProvider` for the visit lifetime and the existing quota options for the OMDb budget. The lifetime is an optional `TimeSpan` property on the existing `IValidatableObject` record in `src/LamuFlix.Core/Options/RecommendationOptions.cs`, defaulting to `TimeSpan.FromMinutes(15)` and validated through that record's existing `Validate(ValidationContext)` so startup rejects a value at or below `TimeSpan.Zero` and `TimeSpan.MaxValue`, which is the non-finite case for a `TimeSpan`. It binds through the existing `BindAndValidate<RecommendationOptions>` call in `src/LamuFlix.ServiceDefaults/Extensions.cs:97,124-131`, which already applies `ValidateDataAnnotations()` and `ValidateOnStart()`, so no second `IValidateOptions` registration and no new validator class is added. Because the property carries a valid default, the configuration key is optional: omitting it yields a valid 15-minute visit, while an explicit invalid value fails startup. No configuration file and no test fixture changes.
- **Principles VIII and IX (ubiquitous language, test pyramid):** established recommendation vocabulary; xUnit, FsCheck, `WebApplicationFactory` and Testcontainers at their existing layers, including a property test for the ordered-list partition invariant.
- **API and Contract Rules:** this ticket approves the public API shape in `Wanted 1, 3, 4, 5, 7, 8`, so no §2.3 item-4 ruling is outstanding; generated artifacts stay generated and the web consumes generated types only. `web/src/mocks/handlers.ts` is generator output (`web/scripts/generate-api.mjs`), so `npm run generate:api` is its only writer and no task hand-edits it.
- **File Scope (§2.3 item 6):** the non-enumerated edits are the gate-forced transport adaptation of `fixtures.ts`, `outsideLibraryApi.ts`, `OutsideLibrarySection.tsx` and their existing tests, authorized in `CONCLUSIONS.md` Q1, plus the optional validated visit-lifetime property on the existing `src/LamuFlix.Core/Options/RecommendationOptions.cs` with its existing unit test files, the two outside-library choice command handlers, and `src/LamuFlix.Api/HandlerRegistration.cs` for the one shared visit snapshot. No configuration file, no integration test fixture and no `src/LamuFlix.ServiceDefaults/Extensions.cs` change.
- No constitution departure is required, so no owner checkbox applies.

## Project Structure

### Documentation

```text
specs/DEV-601/spec.md
specs/DEV-601/plan.md
specs/DEV-601/tasks.md
specs/DEV-601/brief.md            # read-only
specs/DEV-601/CONCLUSIONS.md      # read-only
specs/DEV-601/ASSUMPTIONS.md      # read-only
```

### Source Code and approved supporting files

```text
src/LamuFlix.Core/Features/Recommendations/
├── GetOutsideLibraryRecommendationsQuery.cs        # paged query and result
├── GetOutsideLibraryRecommendationsQueryHandler.cs  # publishes the visit snapshot gated on the choice generation
├── OutsideLibraryCollectionSelection.cs
├── OutsideLibraryPagePipeline.cs                   # facets, filters, sorts and the 64-bit page slice
├── OutsideLibraryRanking.cs
├── OutsideLibraryRecommendation.cs
├── OutsideLibrarySort.cs                           # typed sort Enumeration, following src/LamuFlix.Core/Library/MovieSort.cs
├── OutsideLibraryVisitSnapshot.cs                  # immutable visit snapshot, choice generation, bounded lifetime
├── RecordOutsideLibraryChoiceCommandHandler.cs     # invalidation on commit
└── RemoveOutsideLibraryChoiceCommandHandler.cs     # invalidation on commit
src/LamuFlix.Core/Ports/IRecommendationCandidateSource.cs
src/LamuFlix.Infrastructure/Recommendations/GetOutsideLibraryRecommendationsQueryValidator.cs
src/LamuFlix.Infrastructure/Persistence/EfRecommendationCandidateSource.cs
src/LamuFlix.Api/Endpoints/RecommendationEndpoints.cs
src/LamuFlix.Api/HandlerRegistration.cs            # registers the one shared visit snapshot singleton
src/LamuFlix.Core/Options/RecommendationOptions.cs         # + optional visit lifetime with a validated 15-minute default
tests/LamuFlix.UnitTests/Features/Recommendations/{GetOutsideLibraryRecommendationsQueryHandlerTests,GetOutsideLibraryRecommendationsQueryValidatorTests,OutsideLibraryCollectionSelectionTests,OutsideLibraryDiscoveryTests,OutsideLibraryEvidenceLookupTests,OutsideLibraryRankingTests,OutsideLibraryRankingPropertyTests,OutsideLibraryVisitSnapshotTests}.cs
tests/LamuFlix.UnitTests/Options/{RecommendationOptionsTests,OptionsStartupValidationTests}.cs
tests/LamuFlix.IntegrationTests/{OutsideLibraryRecommendationEndpointTests,EfRecommendationCandidateSourceTests,OpenApiContractTests}.cs
tests/LamuFlix.IntegrationTests/Snapshots/OpenApiContractTests.DriftMatchesCommittedBaseline.verified.json
web/src/api/openapi.json                          # generated
web/src/api/types.ts                             # generated
web/src/mocks/handlers.ts                        # generated, never hand-edited
web/src/mocks/fixtures.ts
web/src/features/for-you/outsideLibraryApi.ts
web/src/features/for-you/OutsideLibrarySection.tsx
web/src/features/for-you/{outsideLibraryApi.test.ts,OutsideLibrarySection.test.tsx}
```

`web/e2e/*` files are not in this envelope, with one bounded transport-only exception ruled by Keel at Phase 3 step 2 (recorded in `brief.md` and `CONCLUSIONS.md`): the four existing files `web/e2e/dev588-outside-library-choice.e2e.ts`, `web/e2e/dev589-marked-title-seed.e2e.ts`, `web/e2e/zz-dev561-outside-library.e2e.ts` and `web/e2e/zz-dev571-outside-library.e2e.ts` are adapted to the generated paged schemas (`batch` to `page`, `cards` to `items`, fixture envelopes with `page`/`pageSize`/`totalCount`/`facets`/`seeds`) because they break `typecheck:e2e` under `scripts/run-web-gates.ps1`. Scenarios, selectors, behavioural assertions and choice `PUT`/`DELETE` coverage are preserved; no new scenarios and no other `web/e2e` file is modified. Any other caller requires a cited ruling before edit.

**Structure Decision**: Extend the existing outside-library recommendation slice, its transport, its generated contract and the gate-forced existing caller in place. No architectural layer, project, schema, dependency or top-level folder is added.

## Implementation Sequence

1. Replace the batch partition in `OutsideLibraryCollectionSelection` with whole-list one-per-collection selection over the ranked candidates: keep the best-ranked film per positive `CollectionId`, keep every uncollected film, and never re-select during filtering. Retain `reason` and attach deduplicated seed provenance (`movie:<id>` from the library source film, `tmdb:<id>` from a marked liked/watched title) in the existing `ByPreference` order.
2. Add the fixed pipeline in its own file `src/LamuFlix.Core/Features/Recommendations/OutsideLibraryPagePipeline.cs` as one composable unit over a pinned list: cross-filtered facets (seeds under the decade filter, ordered by count descending then key ascending with ordinal comparison; decades under the seed filter, ordered by decade ascending; each counted over the whole pinned list even when the returned page is truncated or empty, unknown years omitted from decades and never matched), conjunctive filters with `totalCount`, the three deterministic sorts selected through the typed Core sort Enumeration with match-rank and `tmdbId` tie-break, and a 64-bit offset slice that preserves totals and facets past the end. Introduce that sort Enumeration as `OutsideLibrarySort` in its own file `src/LamuFlix.Core/Features/Recommendations/OutsideLibrarySort.cs`, following the `MovieSort` pattern at `src/LamuFlix.Core/Library/MovieSort.cs`, here, so the pipeline precedes any consumer: the query, validator and endpoint then consume it in steps 4 to 6 rather than declaring it.
3. Add the visit snapshot: an immutable admitted list carrying its build timestamp and the choice generation it was read in, published atomically and replaced last-writer-wins within a generation, invalidated after a committed choice `PUT`/`DELETE`, replaced by any valid `page == 1` request, and expired through the optional bounded lifetime on `RecommendationOptions`, defaulting to 15 minutes and evaluated against the injected `TimeProvider`. Publication MUST compare the captured choice generation with the current one inside the swap, so a build that read pre-choice state cannot publish that state after a successful commit, and an unconditional atomic replacement is not sufficient. Add that optional lifetime property with its validated default on `RecommendationOptions` so omitting the key starts a valid 15-minute visit while an explicit value at or below `TimeSpan.Zero`, or `TimeSpan.MaxValue`, fails startup validation, and implement the invalidation hooks both choice command handlers fire after their commit. The snapshot holder is one DI singleton instance registered in `src/LamuFlix.Api/HandlerRegistration.cs` with no static mutable state; this step does not register it. Capture one reference per response. A cold, expired or invalidated `page > 1` request builds and pins once before slicing, and a build that throws publishes nothing and serves no expired snapshot.
4. Carry `page`, `pageSize`, the `OutsideLibrarySort` Enumeration introduced in step 2, `seed` and `decade` through the Core query and result, and align `IRecommendationCandidateSource`, its `EfRecommendationCandidateSource` adapter and its DI registration with the whole-list admission contract: the source stays at the admission boundary and returns the whole admitted list to pin, paging happens in the pipeline over that pinned list, and the port changes only to drop its `batch` and page input. Register the one shared visit snapshot instance in `src/LamuFlix.Api/HandlerRegistration.cs`, so that the GET handler reads it and both choice command handlers invalidate it.
5. Mirror the same domain invariants in `GetOutsideLibraryRecommendationsQueryValidator` so `ValidationDecorator` still enforces Principle V with `422`, and add focused validator coverage.
6. At the endpoint, parse the five known keys with the adjacent invariant conventions: at most one value each, positive `Int32` `page`, `pageSize` in `1..100`, the exact lowercase sort tokens mapped with `TryFromName`, canonical positive `Int32` seed ids for both namespaces and a canonical four-digit decade divisible by ten; `400` for repeated, empty or malformed values before the disabled-TMDb empty envelope, so a malformed request still returns `400` with TMDb disabled. Map the Core result to the paged DTO with `items`, `page`, `pageSize`, `totalCount` and both facets, and declare `200` DTO plus `400` ProblemDetails. Remove `batch` entirely, with no alias and no advertised parameter. This same endpoint step owns the GET operation's OpenAPI query metadata: each of the five parameters is advertised with its optionality, its `1`/`20`/`match` defaults and its documented value domain, so a working endpoint cannot reach contract regeneration with missing or stale query metadata. The C# DTO and the endpoint stay the source of the contract; `web/src/api/openapi.json`, the Verify baseline, `types.ts` and `mocks/handlers.ts` remain generated under their existing generators.
7. Land the paged-result and visit-snapshot path in `GetOutsideLibraryRecommendationsQueryHandler.cs` after the endpoint edit in step 6, with its coverage in `GetOutsideLibraryRecommendationsQueryHandlerTests.cs`. Reused visits must not resolve evidence and must issue no adapter or evidence-store call.
8. Update `OpenApiContractTests` to lock the five parameters, the paged response shape, the `400` response and the unchanged choice operations, then refresh `web/src/api/openapi.json` and its Verify baseline with `LAMUFLIX_REGENERATE_OPENAPI=true`, review both diffs, and only then run `npm run generate:api`, which is the sole writer of the generated `types.ts` and `mocks/handlers.ts`.
9. Adapt the gate-forced caller: map `page`/`items` in `outsideLibraryApi.ts`, handle past-end cleanly in `OutsideLibrarySection.tsx`, and update the handwritten `fixtures.ts` against the generated paged contract — `handlers.ts` stays generator-owned and is not edited by hand. Update the two existing web tests. No new control, copy or layout.
10. Prove the behavior in the layers that own it: selection, pipeline, visit-lifecycle and budget tests in unit and property suites, including the representative the first GET returns after each choice write — the next eligible collection member after an excluding `PUT`, and the prior winner restored after an eligible `DELETE` starting from a state where that winner was excluded; runtime JSON, `400` including with TMDb disabled, past-end, extreme page, both seed namespaces, decade and the combined request, and persistence-translation coverage in integration; the partition invariant as an FsCheck property.
11. Run the brief's delivery gates on the delivery head and collect the home-library HTTP pages 1–3 receipt as the success criterion; when authorized access is unavailable, record `acceptance pending` on the PR and keep the requirement open rather than treating it as met.

## Complexity Tracking

No constitution violations or justified complexity exceptions.
