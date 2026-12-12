# Implementation Plan: For You rows — one endpoint that composes the whole feed

**Branch**: `feature/600-spec` (worktree `F:/Dev/LamuFlix.worktrees/feature-600-spec`) | **Date**: 2026-12-12 | **Spec**: `specs/DEV-600/spec.md`

**Input**: Grill-closed `specs/DEV-600/brief.md` (Q1–Q6); `specs/DEV-600/CONCLUSIONS.md`; `specs/DEV-600/ASSUMPTIONS.md`; Maestri notes `DEV-600` and `recon-DEV-600`; `specs/PRODUCT.md`; `.specify/memory/constitution.md` (cite only).

**Status**: Phase A spec, plan and ADR 0059 FROZEN following the final [plan-challenge reread](PLAN_CHALLENGE_ADJUDICATION.md). This status supersedes the draft status carried in the task list and drafting receipt. Ready for Patron to rule `gate1: provisional`. Gate 1 remains closed pending that ruling and the Spec Kit PR merge. Runtime acceptance remains pending.

**Artifacts**: `spec.md`, `plan.md`, `tasks.md`, `checklists/requirements.md`, `checklists/feed-composition.md`, `contracts/recommendation-rows.md`, `DRAFTING_RECEIPT.md`. No `research.md` / `data-model.md` / `quickstart.md`: grill Q1–Q6 freeze inventable unknowns, this delivery changes no schema and persists nothing new, and the wire shape is documented under `contracts/`. `plan.md` and `tasks.md` are mirrored into the ticket private artifact directory that `setup-plan.ps1` resolved (`C:\Users\lamun\AppData\Local\LamuFlix\artifacts\LamuFlix\DEV-600\`). The design record is [ADR 0059](../../docs/adr/0059-compose-for-you-feed.md); this plan carries the implementation order, the test map and the measurement receipt procedure.

## Summary

Replace the For You page's flat, short feed with one unpaged server-composed endpoint, `GET /api/recommendations/rows`. Load the library features and one scoring context once, score every liked seed in memory through the per-seed scorer and tier selection extracted from `GetRecommendationsQueryHandler` (leaving `/api/movies/{id}/recommendations` unchanged), build the 12 `Wanted 1` candidate pools in their explicit orders, then walk the `Wanted 4` pick and rewatch sequences so each emitted row shows at least 3 films no row above it showed, new films before repeated ones, cut to 10. Derive `rewatch` from the emitted cards, carry `subject`, deterministic `key`, nullable `evidence` and `See all` targets, and regenerate C# → OpenAPI → TypeScript. Observe the request cancellation token between seed scoring calls and throughout the composer, including between candidate placements. Measure the uncached route on the home library; open the `HybridCache` branch only if measured p95 exceeds 1 second.

## Technical Context

**Language/Version**: C# / .NET 10 (`LamuFlix.Core`, `LamuFlix.Api`, `LamuFlix.Infrastructure`) + React 19 / TypeScript / Vite (`web/`) per `specs/PRODUCT.md` §1. No `ui:` tag on the ticket.

**Primary Dependencies**: Existing recommendation query/handler pipeline (`IQueryHandler`, `AddHandler`), `IRecommendationCandidateSource` / `EfRecommendationCandidateSource`, `RecommendationLibrarySnapshot` / `RecommendationLibraryEntry` / `MovieFeatures` / `MovieSummary`, `SimilarityScorer`, `MmrSelector`, `SeedCollectionGrouper`, `CrowdScoring`, `GenreWeightsCalculator`, `KeywordWeightsCalculator`, `IMovieCatalog.BrowseAsync` (`MovieSort.Added`), `MovieSummaryResponse`, OpenAPI → generated TypeScript chain. No new NuGet/npm dependency (`brief.md` Frozen scope; `PRODUCT.md` §5 item 1).

**Storage**: Existing PostgreSQL library, enrichment and embedding tables read through existing ports. No schema or migration change (`CONCLUSIONS.md` Q2).

**Testing**: Existing xUnit v3 unit/integration homes (`tests/LamuFlix.UnitTests/Features/Recommendations/`, `tests/LamuFlix.IntegrationTests/`, `tests/LamuFlix.ArchitectureTests/`), FsCheck properties tagged `Category=Property` in the existing unit project, `WebApplicationFactory` + real Postgres for the composed feed, `OpenApiContractTests` for the contract. No new test framework; never mock the data-access driver for behaviour that depends on real query translation.

**Target Platform**: Local API + Compose stack; consumed by the generated web client (page is a follow-up ticket).

**Project Type**: Existing ports-and-adapters .NET API with a feature-organised Core; SPA consumes generated types only.

**Performance Goals**: Two thresholds, and they are not the same line. The strict target is the **endpoint** p95 **strictly under 1 s on the home library**, and it applies to both measurements: the uncached endpoint and, if the branch opens, the cached endpoint. A p95 **at or above 1 s** is a measured miss in either measurement. The `HybridCache` branch opens only when measured **uncached** p95 **exceeds** 1 s, so exactly 1 s misses the strict target and still leaves the cache unactivated — that outcome is reported as a measured miss, never as a pass and never as a cache trigger. The uncached baseline (p95, sample size, warmup conditions, four shape counts) is recorded in **either** measured case. Wireframe figures (56 rows, 30 `becauseYouLiked` rows, 365 distinct films, 71 of 77 unwatched) are an observational reference, never hardcoded assertions (`brief.md` Closing bar; `CONCLUSIONS.md` Q4).

**Constraints**: One library feature load plus one scoring context; `recent` order from the browse port; at most one batched metadata read on the named candidate source/adapter; no second full library load. Edits bounded to the ticket `Where it lands` paths plus the authorized `src/LamuFlix.Api/HandlerRegistration.cs` registration (`CONCLUSIONS.md` Q2). Conditional cache envelope only if measurement triggers it: `EfMovieRepository.cs`, `EfPlaybackHistory.cs`, minimal `HybridCachedRecommendationProfileSource.cs` and `PersistenceServiceCollectionExtensions.cs` wiring (`CONCLUSIONS.md` Q4). Contract chain C# DTO → OpenAPI → TypeScript. No `Features:LocalPlay`, secrets or `Process.Start`. Honest gate labels; never lower a threshold.

**Scale/Scope**: Size L. Parent DEV-490. One new route + 12 row kinds + composer + extraction + contract regeneration + tests + measurement receipt. No page work.

### Endpoint access, response bound and read behaviour

- **Access policy**: the route is mapped inside the existing recommendation route group (`RecommendationEndpoints.MapRecommendationEndpoints`), so it follows that group's existing access policy unchanged and returns the installation's shared taste-profile data — subjects, keys, `seeAll` counts and similarity evidence — to callers already authorized for the group. No new authorization, throttling or compression rule is added (`CONCLUSIONS.md` Q2, Q3). T001 cites the effective host/group policy and the profile scope the composer reads.
- **Success and faults**: `200 OK` means successful composition, including an empty feed. An unexpected dependency fault goes through the existing global ProblemDetails mapping and answers `500` with a trace ID, and client cancellation or disconnect follows the existing host handling; neither is reported as an empty success. No route-specific error status is defined (`CONCLUSIONS.md` Q3; constitution V).
- **Response bound**: the ten-card cap and the at-least-three-new-distinct-films qualification together imply at most one emitted row per three distinct eligible films, so the row count is derived from the library and there is no fixed row cap. Wireframe figures remain observational.
- **Read consistency**: the snapshot, browse and Library count reads happen at independent points, so a concurrent write can be visible to some reads and not others. The feed offers no cross-read snapshot guarantee; `recent` order comes from the browse port and `seeAll.count` from the matching Library filter, and unchanged equivalent inputs compose identically. A controlled test with different read observations proves which source supplies order and count (T032).

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

Gates checked against `.specify/memory/constitution.md` in this worktree. No owner structural checkbox is open: the ticket text is unchanged and no principle is departed (`CONCLUSIONS.md` Q6). This table cites numbered principles only; stack/API/workflow checks follow.

| Principle | Gate | Plan response |
|---|---|---|
| I (Ports and Adapters) | Named ports; Core isolation; ArchitectureTests enforce (`constitution.md:704`, `:732`) | **PASS (design)** — read only through existing `IRecommendationCandidateSource` and `IMovieCatalog`; at most one batched read added to the existing named port and its EF adapter if the pickup inventory requires it. No new port, project or layer. |
| II (Explicit Handlers) | Handler + `AddHandler`, no MediatR (`constitution.md:740`) | **PASS (design)** — one **sealed record** `GetRecommendationRowsQuery` and one **sealed** `GetRecommendationRowsQueryHandler`, registered via `AddHandler` exactly as sibling recommendation handlers are (`HandlerRegistration.cs:74-85`). `AddHandler` composes the prescribed decorator order **Tracing → Logging → Validation → handler** itself (`src/LamuFlix.Infrastructure/Pipeline/ServiceCollectionExtensions.cs:14`); no MediatR, pipeline behaviour or reflection dispatch. |
| III (Typed query model) | Typed `MovieQuery` for browse (`constitution.md:760`) | **PASS** — `recent` and `See all` counts use `MovieQuery` with `MovieSort.Added`; no string-composed filter. |
| IV (Domain transitions) | Movie mutators (`constitution.md:782`) | **PASS** — read-only path; no `Movie` mutation, no playback insert. |
| V (Validated inputs, consistent errors) | Validators + ProblemDetails (`constitution.md:817`) | **PASS (design)** — `GetRecommendationRowsQuery` gets a **registered FluentValidation validator** in the authorized Recommendations scope (`src/LamuFlix.Infrastructure/Recommendations/GetRecommendationRowsQueryValidator.cs`, registered in `HandlerRegistration.cs` as the sibling recommendation validators are), so the validation decorator `AddHandler` actually executes FluentValidation for this query. The decorator tolerates an empty validator collection, but an empty collection runs no validator and Principle V requires validation of every query, so this registered validator is the compliance point and not an optional extra. The validator is deliberately **rule-free** (empty-bodied constructor, no `RuleFor` call): the query carries no request input, so there is no new input surface, no new rejection case, no new error taxonomy and no `ProblemDetails` mapping change, and the parameterless success contract is preserved — the route answers `200 OK` with the envelope on every successful composition, and validation failure stays unreachable for any call. Decorator order remains Tracing → Logging → Validation → handler. This placement and its `HandlerRegistration.cs` wiring were ruled Principle V-forced within Q2/Q3 (`CONCLUSIONS.md`, phase 2 plan challenge ruling). |
| VI (Observability) | Safe diagnostics (`constitution.md:840`) | **PASS** — no new credential or secret surface; any measurement log carries counts only. |
| VII (Configuration, deterministic time, LocalPlay) | Options; `TimeProvider`; LocalPlay gated (`constitution.md:864`) | **PASS, conditional** — uses the existing injected `TimeProvider` and `RecommendationOptions`; no `DateTime.Now`; no LocalPlay, secret or `Process.Start` change. The conditional cache reuses existing `HybridCache` + `TasteProfileCacheOptions`, adding no option record unless the cache branch opens. |
| VIII (Ubiquitous language) | English domain terms (`constitution.md:941`) | **PASS (design), reviewed explicitly** — the twelve kind identities and the row vocabulary are ticket-named (`Wanted 1`, `Wanted 5`) and are documented spec-locally, not asserted as `CONTEXT.md` terms. No new domain term is introduced by this plan; if implementation needs one, it MUST be added to `CONTEXT.md` in the same PR (`constitution.md:950`) and that addition is a §2.3 scope question routed through the existing Patron ruling path before it is written, not a drafting assumption. No Portuguese or vendor identifiers. |
| IX (Test pyramid, real infrastructure) | Meaningful layers (`constitution.md:963`, `:970`) | **PASS (design)** — unit per kind, FsCheck properties, one Postgres integration test, contract tests, existing per-film suite unmodified; ArchitectureTests expected green when T007/T036/T042 run. |

**Closed-set obligation (Coding Conventions, `constitution.md:1091`, PR checklist `:1036`)**: the twelve row-kind identities are a new closed set, so they MUST be a sealed SmartEnum-style Enumeration in `LamuFlix.Core` — never a project-owned C# `enum` — with members named exactly the ticket's camelCase strings (`series`, `becauseYouLiked`, … `decadeLoved`), following the naming precedent of `StatusState` / `StatusKind`, which give members their wire spelling (`src/LamuFlix.Api/Status/StatusEnums.cs`) — the row-kind type itself lives with its feature in `LamuFlix.Core` — and serialized by name so no numeric value crosses the API (`constitution.md:1157`). Members declare their name and value as `const` literals, the Enumeration constructor is empty or expression-bodied because it is called only from static initialisation, and no mutable derived static state exists in the kind, the pools or the comparers (AGENTS.md mutation guidance; DEV-410). The closed set and the candidate-row model share `RecommendationRowKind.cs`, separate from the pool builders that consume them. The existing camelCase strings on the wire are unchanged: the DTO carries the name, never an int.

**Design obligations, not executed gates**: every PASS above is a design commitment reviewed against the constitution text at planning time; no CI gate has run. Executable gates remain pending until T007, T036 and T042 run and report each verdict honestly — `LamuFlix.ArchitectureTests`, the three static-analysis gates, `dotnet format --verify-no-changes`, `dotnet test`, property, mutation, vulnerable-package and web gates. A design obligation is never recorded as a gate PASS.

### Stack / API / workflow checks (outside Constitution Check principle rows)

| Check | Plan response |
|---|---|
| API & contract rules (`constitution.md:1150`, `:1159`) | **PASS (contingent on regeneration)** — new route added to `ExpectedOperations`; `web/src/api/openapi.json` regenerated with `LAMUFLIX_REGENERATE_OPENAPI=true`; `npm run generate:api` regenerates `types.ts` and MSW handlers; no hand-edited generated file. |
| PR quality gates (`constitution.md:1027-1041`) | Delivery PR **MUST** have `LamuFlix.ArchitectureTests` pass and the committed OpenAPI document in sync. |
| Static-analysis gates (`constitution.md:1061-1083`) | Every changed `.cs` task is complete only after Roslyn, cyclomatic complexity and InspectCode pass on those files; `dotnet format --verify-no-changes` stays clean. |
| Gate ownership and honesty (`brief.md` Verification; `CONCLUSIONS.md` Q6) | The gate lane owns the scripts (`run-roslyn-analyzers.ps1`, `run-cyclomatic-complexity.ps1`, `run-jetbrains-inspectcode.ps1` without `-All`, `run-property-tests.ps1` on the `Done when` FsCheck suite, `run-mutation.ps1` without `--since` whenever `src/` C# changes, `run-vulnerable-packages.ps1`, `dotnet format`, `dotnet test`, `run-web-gates.ps1`). Exit 2 is `SKIPPED (scope-empty)` / `NOT APPLICABLE` / opt-out, never PASS. Mutation exclusion for a changed project is not a drafting decision. |
| Static-initialisation discipline (`AGENTS.md`, DEV-410) | Any mutable literal consumed by a static instance in mutated projects stays `const`; derived values compute in getters; constructors called from static initialisers stay empty-bodied. |

### Complexity Tracking

No constitution violation requires justification. The one metadata read is additive on an existing port, not a new layer; the cache branch is conditional and reuses the existing cache.

## Approach

- **Phase A (planning and freeze)**: the Spec Kit artifacts are drafted, analyzed and plan-challenged in place. Gate 1 stays closed until Patron rules `gate1: provisional` and the user merges the Spec Kit PR; that Gate 1 receipt is required before any Build work starts, and no Build task, measurement or gate claim precedes it. The design record is ADR 0059.
- **Phase B pickup (after Gate 1)**: gather pickup evidence against pickup HEAD — `RecommendationLibrarySnapshot`/`RecommendationLibraryEntry`/`MovieFeatures` field inventory versus the composer's needs (`AddedAt`, genres, directors, main cast `Actors` rather than `FullCast`, collection identity and name, runtime, rating, watch/review state, all `MovieSummaryResponse` fields), the effective route-group access policy and profile scope, the exact reuse seam for `take=50` scoring, current browse-port `Added` ordering and count semantics, and `HybridCache`/`tasteProfileCache.InvalidateAsync` writer coverage. A strictly read-only pickup analysis precedes any production edit. Stop `needs recon:` if a required read path or contract is missing.
- **Task order (`brief.md` Plan and task order)**:
  1. Field inventory and data-access decision (port untouched unless the inventory proves a gap; then exactly one batched read next to `GetLibraryFeaturesAsync`).
  2. Extract the per-seed scorer and tier selection from `GetRecommendationsQueryHandler` within the Recommendations feature; run the existing per-film recommendation tests unmodified before wiring anything new.
  3. Add the Recommendations query, handler and row composer: pools and orders first, then the feed walk.
  4. Wire `RecommendationEndpoints.cs` and `HandlerRegistration.cs`; add the `WebApplicationFactory`/Postgres composed-feed test and the `ExpectedOperations` entry; regenerate OpenAPI, then `npm run generate:api`.
  5. Measure the uncached route on the home library, apply the performance ruling, attach evidence to the delivery PR; run the applicable gates.
- **Pickup STOP**: T002's `needs recon:` STOP blocks every production edit. No pool, composer, handler, route or contract work starts until the field inventory and the data-access decision are recorded.
- **Do not**: change scoring, ranking or candidate-pool semantics; pad rows; page the feed; edit the For You page, the Library watched/liked filters, the not-in-library list, Explore, or remove `/api/recommendations/for-you`; add a dependency, project, layer or schema change; cache speculatively; touch LocalPlay, secrets or `Process.Start`; lower a gate threshold; hand-edit generated contract files; claim p95 or a gate PASS without the receipt.

## Verification Approach

- **Unit** (`tests/LamuFlix.UnitTests/Features/Recommendations/`): each kind's pool, exclusion rules, inside-row order, subject and `See all` eligibility; the qualification boundary (3 distinct new films, including a duplicate-ID pool that cannot reach it), new-before-repeated partition, 10-card cut, single-walk cadence and tail drain, `seen` growth, and per-kind `Rewatch` from emitted cards; empty input and insufficient novel films; cancellation observed between candidate placements leaves no partial feed; repeat composition of equivalent inputs with exact ties yields identical rows and keys.
- **Property** (`Category=Property`, existing unit project): at most 10 cards; at least 3 distinct new films per emitted row; unique IDs within a row; `becauseYouLiked` cards only AboveBar or StrongReason; ticket order preserved in the new prefix and repeated suffix across all 12 kinds; unwatched-before-watched among new films for `becauseYouLiked`, `director`, `actor` and the vacuous single-watch-state kinds (`series`, `short`, `genreToWatch`, `highlyRated`, `romcomsLoved`, `genreLoved`) and not for `recent`, `highestRated`, `decadeLoved`; no disliked film; per-kind `Rewatch`. Include mixed watched/unwatched pools for `recent` and the applicable liked kinds so their own sort orders are guarded.
- **Integration**: one `WebApplicationFactory` + real Postgres composed-feed test; route and wire shape; `hasSeeds` true/false including empty-but-seeded; `See all` count against Library semantics; a controlled dependency fault answering global `500` ProblemDetails with a trace ID; propagated cancellation without an empty success; and a controlled double-read observation proving `recent` order and `seeAll.count` come from the browse port and the matching Library filter.
- **Cancellation**: a deterministic many-seed fixture over a controlled scoring seam proves the work stops between seed scoring calls, that no later seed is scored, and that no partial feed is returned.
- **Contract**: `OpenApiContractTests` `ExpectedOperations`; regenerated snapshot, `types.ts` and MSW handlers; DTO → OpenAPI → TypeScript preserved; `kind` declared as a DTO-backed string schema with all twelve camelCase names documented and proven by outbound JSON assertions.
- **Regression**: the existing per-film recommendation tests pass with no modification; `/api/movies/{id}/recommendations` wire shape unchanged.
- **Gates** (harness thresholds, on the rebased head): build, `dotnet test`, `dotnet format --verify-no-changes`, the three analyzer gates, `run-property-tests.ps1`, `run-mutation.ps1` whenever `src/` C# changed, `run-vulnerable-packages.ps1`, `run-web-gates.ps1`. Report `SKIPPED`/`SKIP`/`Could not run` distinctly from PASS.
- **Performance receipt**: home-library p95 and sample/warmup conditions plus rows / `becauseYouLiked` rows / distinct films / unwatched films reached, recorded separately from local gate results; `acceptance pending` if no authorized home run exists.
- **Review**: Size L ship-review split (a pre-pass, then the Risk, Standards and Spec axis reports, then adjudication and remediation); every verified in-scope finding at any severity closed with evidence or an explicit allowed disposition; at most two review rounds and two fix commits per round.

## Project Structure

### Documentation (this feature)

```text
specs/DEV-600/
├── brief.md                       # grill handoff (Keel; not edited here)
├── CONCLUSIONS.md                 # Patron rulings (Keel; not edited here)
├── ASSUMPTIONS.md                 # taste rulings (Keel; not edited here)
├── spec.md                        # /speckit-specify + /speckit-clarify
├── plan.md                        # /speckit-plan (this file)
├── tasks.md                       # /speckit-tasks
├── contracts/
│   └── recommendation-rows.md     # /speckit-plan Phase 1 contract note
├── checklists/
│   ├── requirements.md            # /speckit-specify quality checklist
│   └── feed-composition.md        # /speckit-checklist
└── DRAFTING_RECEIPT.md            # Quill drafting record
```

### Source Code (repository root, edit envelope from `CONCLUSIONS.md` Q2/Q4)

```text
src/LamuFlix.Core/Features/Recommendations/
├── GetRecommendationsQueryHandler.cs          # per-seed scorer + tier selection extracted, behaviour unchanged
├── GetRecommendationRowsQuery.cs              # new query (explicit handler pipeline, no MediatR)
├── GetRecommendationRowsQueryHandler.cs       # new handler: load once, score seeds with cancellation checkpoints, build pools, compose
├── RecommendationRowKind.cs                   # new: sealed closed-set Enumeration (12 camelCase names, const names/values) + candidate-row model
├── RecommendationRowCatalogPools.cs           # new: whole-library ordered pools — series, recent, short, highlyRated, romcomsLoved, highestRated
├── RecommendationRowEntityPools.cs            # new: one candidate row per entity — genreToWatch, genreLoved, director, actor, decadeLoved
├── RecommendationRowSimilarityPools.cs        # new: becauseYouLiked pool per liked seed, on T004's extracted scorer
├── RecommendationSeeAllTargets.cs             # new: See all filter fields and Library counts via the browse port
├── RecommendationRowComposer.cs               # new: feed walk, qualification, cadence, seen set, cancellation checkpoints
└── (helper files only if the composer needs them)

src/LamuFlix.Core/Ports/IRecommendationCandidateSource.cs      # only if the inventory proves a gap (max one batched read)
src/LamuFlix.Infrastructure/Persistence/EfRecommendationCandidateSource.cs  # same condition, same single read
src/LamuFlix.Infrastructure/Recommendations/GetRecommendationRowsQueryValidator.cs  # new: sealed rule-free FluentValidation validator for the input-free query

src/LamuFlix.Api/Endpoints/RecommendationEndpoints.cs          # GET /api/recommendations/rows
src/LamuFlix.Api/Endpoints/RecommendationRowsDto.cs            # new wire DTOs (envelope, row, item, subject, seeAll)
src/LamuFlix.Api/HandlerRegistration.cs                        # authorized: AddHandler for the new query + its rule-free IValidator registration

web/src/api/openapi.json, web/src/api/types.ts, web/src/mocks/handlers.ts   # regenerated only

tests/LamuFlix.UnitTests/Features/Recommendations/             # per-responsibility kind, pool, similarity and composer tests + FsCheck properties
tests/LamuFlix.IntegrationTests/                               # composed-feed, cancellation, fault and read-observation tests + OpenApiContractTests
```

**Structure Decision**: Keep the existing feature-folder Core layout. All new production types live under `src/LamuFlix.Core/Features/Recommendations/` beside their siblings, grouped by responsibility: kind identity and the candidate-row model in `RecommendationRowKind.cs`, seedless and liked-listing pools in `RecommendationRowCatalogPools.cs`, per-entity subject pools in `RecommendationRowEntityPools.cs`, per-seed similarity pools in `RecommendationRowSimilarityPools.cs`, `See all` targets in `RecommendationSeeAllTargets.cs`, and the walk in `RecommendationRowComposer.cs`. The endpoint and DTOs stay in `src/LamuFlix.Api/Endpoints/` as the ticket's `Where it lands` names. No new project, folder or layer; no schema change; the port and adapter change only if the field inventory proves a gap, and then by exactly one batched method (`CONCLUSIONS.md` Q2).

## Conditional cache branch (only if measured home-library p95 > 1 s)

- **Evidence first**: before any cache edit, quote the measured Q4 receipt — uncached p95, sample size, warmup conditions and the four shape counts — as recorded by T037 in `recon-DEV-600`, carried on the delivery PR, and linked from the decision record (`specs/DEV-600/CONCLUSIONS.md`). No cache or persistence write-path file is edited without that recorded receipt, and a missing authorized home run keeps the criterion `acceptance pending` (`CONCLUSIONS.md` Q4; `PLAN_CHALLENGE_ADJUDICATION.md` Ledger L4).
- Cache the composed feed in the existing `HybridCache` (`PersistenceServiceCollectionExtensions.cs:41`) under a tag invalidated on the exact taste-profile write paths, preserving the existing profile scope. A single shared key is used only if pickup recon confirms the taste profile is shared.
- Authorized minimal wiring: `EfMovieRepository.cs` and `EfPlaybackHistory.cs` (`"playback inserts"`), plus `HybridCachedRecommendationProfileSource.cs` and `PersistenceServiceCollectionExtensions.cs` if the existing `tasteProfileCache.InvalidateAsync` seam must be shared.
- When the branch opens, record the actual input-writer coverage of the shared tag against the feed's inputs, every writer gap, the shared eviction effect, and verify and document the existing cache's behaviour for concurrent requests to the same key, adding no coalescing, throttling or stale serving (`PLAN_CHALLENGE_ADJUDICATION.md` Sentry M1). Test freshness across both authorized write paths, then remeasure. The remeasurement MUST report whether the resulting endpoint meets the strict p95 < 1 s target, separately from the fact that the branch opened; a cached endpoint whose remeasured p95 is **at or above** 1 s (`p95 ≥ 1 s`, equality included) is reported as a measured miss with evidence. No cache file is edited when measured uncached p95 is at or below 1 s, and no cache work is claimed when no authorized home run exists (`CONCLUSIONS.md` Q4).

## Complexity Tracking

| Violation | Why Needed | Simpler Alternative Rejected Because |
|-----------|------------|-------------------------------------|
| none | — | — |
