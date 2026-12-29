---
status: proposed
---

# Compose the For You feed in the Recommendations feature

**Ticket** DEV-600 · **Proposed** for the Spec Kit PR

## Context

A For You row qualifies based on the films shown by rows above it. The complete order and qualification therefore belong to one server-side composer. The existing per-film recommendations endpoint defines the reference similarity hits for each eligible liked seed. [DEV-600 brief](../../specs/DEV-600/brief.md)

## Decision

Add a Recommendations query and handler for the parameterless, unpaged `GET /api/recommendations/rows`. Compose in Core through the explicit handler pipeline. The input-free query uses a rule-free FluentValidation validator under Constitution Principle V. Keep the existing recommendation route group's access policy and global error handling. Successful composition returns the Q3 envelope, including when no row qualifies. [Patron rulings Q2–Q3](../../specs/DEV-600/CONCLUSIONS.md)

Load library features once via `IRecommendationCandidateSource.GetLibraryFeaturesAsync` and build one scoring context per request. Extract the existing per-seed scorer and tier selection, preserving `take=50`, AboveBar and StrongReason, MMR and collection grouping. Score each eligible liked seed in memory and observe cancellation between seeds and during composition. Source recent order and See all counts from the existing browse port. Independent reads can observe concurrent writes at different points. At pickup, use the field inventory to decide if the existing candidate source and EF adapter need one batched metadata read. [DEV-600 brief](../../specs/DEV-600/brief.md)

Build the twelve ordered candidate pools and exclude not-interested films. Classify each `becauseYouLiked` candidate from its full hit pool before placement. The composer tries `series` first, then walks the pick and rewatch sequences once, placing the next qualifying rewatch after every two placed picks and draining qualifying rewatch rows after the picks. Missing slots, dropped rows and `series` consume no cadence. Qualification requires three distinct IDs absent from earlier emitted cards. Preserve the kind's order within both partitions, emit new films first and cut to ten. Update `seen` from emitted cards. The emitted cards determine `rewatch` for similarity, director and actor rows using the all-watched and strict-majority rules respectively. Other kinds use their table constants. [Patron rulings Q1 and Q5](../../specs/DEV-600/CONCLUSIONS.md)

Model the kind as a standalone Core Enumeration. The DTO carries its camelCase name as a string. Reuse `MovieSummaryResponse` and carry the top evidence text for similarity hits. Keep `hasSeeds` independent of emitted rows, and use the exact Library filters for See all counts. Generate OpenAPI and TypeScript from the C# DTO. [Wire contract](../../specs/DEV-600/contracts/recommendation-rows.md)

## Alternatives considered

- Separate requests to the per-film endpoint would repeat work across seeds and leave cross-row novelty and ordering to a second stage.
- Client-side composition would require clients to assemble the complete candidate feed and implement its placement rules.
- A new candidate port or standalone scoring service would widen the architecture. The existing candidate source, browse port and scorer extraction cover the design, subject to the pickup inventory.

## Consequences

Per-film recommendation behavior remains covered by the existing unmodified tests. The feed has library-dependent work and response size. If uncached home p95 exceeds one second, use the existing HybridCache and shared taste-profile invalidation from Q4 within its authorized write paths. The [plan](../../specs/DEV-600/plan.md) owns the measurement procedure and conditional-cache verification. [Patron ruling Q4](../../specs/DEV-600/CONCLUSIONS.md)

A repeat rows request may reuse the last composed result from a decorator around the rows handler while a database version covering every table the handler reads is unchanged, and for at most one hour from computation. The version is read before computing and the result is stored under that version, so a concurrent write cannot leave a stale answer behind. There is no timer and no write-path hook; a write from any process changes the version. The stored key also includes the genre- and keyword-weight cache generations, both read before computing: `EfMovieRepository` invalidates those caches only after its commit, so a request that lands between commit and invalidation computes with the old weights but stores under the old generations, and the next request after invalidation mismatches and recomputes instead of reusing that answer. The decorator, the calculators and the repository share the same singleton cache instances.
