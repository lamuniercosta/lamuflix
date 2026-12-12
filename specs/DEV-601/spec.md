# Feature Specification: Not in your library yet as one paged, sorted and filtered list

**Feature Branch**: `feature/601-spec`

**Created**: 2026-12-12

**Status**: gate1: provisional

**Input**: DEV-601 ticket (`Wanted`, `Done when`, `Out of scope`), the settled rulings in `specs/DEV-601/brief.md` and `specs/DEV-601/CONCLUSIONS.md` Q1–Q7, and the taste assumptions in `specs/DEV-601/ASSUMPTIONS.md`.

## What the User Will See

**Nothing visible: this ticket replaces the outside-library transport contract and its admission/selection rule behind the existing For You row.** The Explore page, sort and filter controls, facet UI and every other For You or Explore presentation change belong to the follow-up ticket (`Out of scope`). The only `/web` work here is gate-forced transport adaptation of the existing caller so the Contract Chain gate passes: no new control, copy or layout appears.

## User Scenarios & Testing

### User Story 1 - Read one ranked, paged list of titles outside the library (Priority: P1)

As a viewer of the Not in your library yet row, I can page through one ranked list where a collection appears at most once and pagination is consistent, instead of advancing through overlapping batches.

**Why this priority**: `Wanted 2` and `Wanted 3` replace batches with one collection-deduplicated list and paging; this is the change every other story depends on.

**Independent Test**: With a fixture containing collected and uncollected admitted titles, request every page for a fixed filter and sort, and verify titles are unique, pages do not overlap, the union is the whole filtered list, and a past-end page is empty with the real total.

**Acceptance Scenarios**:

1. **Given** several admitted films sharing a positive collection, **When** the list is built, **Then** only the highest-ranked film of that collection is present, and every admitted film without a collection is present.
2. **Given** a collection represented by its highest-ranked film, **When** a committed choice (`PUT`) excludes that winner, **Then** the next-ranked eligible film of that collection takes its place if there is one, and the visit is invalidated and rebuilt.
3. **Given** a collection whose old winner was excluded by a committed choice, **When** that choice is removed (`DELETE`), **Then** the visit is invalidated and rebuilt under the unchanged eligibility and ranking rules, so the old winner returns when it is eligible again and the next representative is not advanced to automatically.
4. **Given** a fixed filter, sort and page size, **When** pages 1..N are requested, **Then** pages do not overlap, their union is exactly the filtered list, and `totalCount` equals that list's size on every page.
5. **Given** a page past the end, **When** it is requested, **Then** the response has no items and the real `totalCount` and `facets`.

### User Story 2 - Sort and filter the list by seed and decade (Priority: P1)

As a viewer of the row, I can request a sort order and narrow the list to a seed title or a decade, with facet counts that follow the other filter.

**Why this priority**: `Wanted 4`, `Wanted 5` and the facet acceptance criteria define the query surface this ticket ships.

**Independent Test**: Exercise each sort, each filter and their combination against a fixed admitted list, then verify item order, `totalCount` and both facet blocks against the same pinned list.

**Acceptance Scenarios**:

1. **Given** a request that omits `sort`, **When** it is served, **Then** items follow today's match rank order, `page` is `1` and `pageSize` is `20`. **Separately**, the serialized envelope exposes exactly `items`, `page`, `pageSize`, `totalCount` and `facets`: no `sort` is echoed or returned as a response field, so the default is observable through item order alone.
2. **Given** `sort=title`, **When** it is served, **Then** items are ordered case-insensitively A–Z; **Given** `sort=year`, **Then** newest first with unknown release years last; equal keys fall back to match rank and then ascending `tmdbId`.
3. **Given** an active `seed` filter, **When** items are computed, **Then** a collection contributes nothing unless its selected representative carries that seed; the representative is never re-chosen to satisfy a filter.
4. **Given** an active `decade` filter, **When** `facets.seeds` is computed, **Then** counts cover the whole pinned list under that decade filter; **Given** an active `seed` filter, **When** `facets.decades` is computed, **Then** counts cover the whole pinned list under that seed filter, including when the returned page is truncated or empty; `totalCount` and items honour both together.
5. **Given** a `seed` filter, **When** it is served, **Then** both seed namespaces are accepted: `movie:<id>` selects cards seeded by a library film and `tmdb:<id>` selects cards seeded by a marked liked or watched title.
6. **Given** a well-formed filter that matches nothing, **When** it is served, **Then** the response is `200` with no items, `totalCount` `0` and cross-filtered facets.

### User Story 3 - Paging stays stable while deferred evidence resolves (Priority: P1)

As a viewer paging through the row, a title whose OMDb evidence has not resolved yet does not shift, duplicate or drop titles inside my visit, and choosing a title takes effect immediately.

**Why this priority**: The `Done when` deferred-title criterion is the correctness risk that batch partitioning previously hid.

**Independent Test**: Build a visit with a deferred title, advance pages, resolve the deferred evidence between requests, and verify the visit's list, totals and facets are unchanged until a new page-1 request, a choice write or the visit's bounded lifetime expires.

**Acceptance Scenarios**:

1. **Given** page 1 was served, **When** page 2 of the same filter and sort is requested, **Then** the same admitted list is used, no live OMDb lookup occurs, and no title admitted after page 1 appears mid-visit.
2. **Given** a visit, **When** page 1 is requested again, **Then** deferred titles whose evidence resolved since are admitted and a new visit begins atomically; between visits, a title admitted by the new build can enter on that page 1 while the previous visit's warm items, totals and facets stayed stable.
3. **Given** a visit, **When** a choice `PUT` or `DELETE` commits, **Then** the visit is invalidated and the next request rebuilds, and a build that read pre-choice state must not publish that state after the invalidation.
4. **Given** no active visit (cold start, expired lifetime, or post-choice invalidation), **When** a page greater than 1 is requested, **Then** one build occurs, pinned before slicing, and the requested page is served from it.
5. **Given** concurrent requests, **When** they run, **Then** each computes from one captured immutable list and never observes a partially replaced one.
6. **Given** any admission build, **When** it runs, **Then** the existing IMDb floors and the at most 20 live OMDb lookups per build are unchanged.

### User Story 4 - Contract cutover without breaking the existing caller (Priority: P2)

As the owner of the contract chain, the regenerated OpenAPI and TypeScript artifacts describe the paged list, the choice writes are unchanged, and the existing row keeps working.

**Why this priority**: `Wanted 7` and `Wanted 8` gate the delivery; Q1 authorizes only transport-level caller adaptation.

**Independent Test**: Run the contract test and the web gates after regeneration; verify the generated schema, the unchanged choice operations, and the existing row test.

**Acceptance Scenarios**:

1. **Given** the regenerated contract, **When** the contract test runs, **Then** the GET operation exposes exactly `page`, `pageSize`, `sort`, `seed`, `decade`, no `batch`, the paged response schema, `400` ProblemDetails, and unchanged `PUT`/`DELETE` choice operations.
2. **Given** the existing For You row, **When** the web gates run, **Then** it still renders and its existing tests pass with zero new UI controls, copy or layout changes.

### Edge Cases

- Invalid `page`, `pageSize`, `sort`, `seed` or `decade`: `400`, including empty, whitespace-only and repeated values, and reinforced by the query validator.
- Valid filters with no matches: `200`, no items, `totalCount` `0`, cross-filtered facets.
- A valid extreme `page` whose offset exceeds 32-bit range: `200`, no items, real total, no overflow.
- TMDb disabled or key missing: a valid request still returns the empty paged envelope; an invalid request still returns `400` first.
- Release year unknown: present in items and seed facets, absent from decade facets, never matched by an active `decade` filter, sorted last for `sort=year`.
- A collection whose representative lacks the active seed or decade: that collection contributes no items for that request.
- Single-item and empty lists: paging and facets stay consistent.

## Requirements

### Functional Requirements

- **FR-001**: `GET /api/recommendations/not-in-library` MUST accept `page` (default `1`, positive `Int32`), `pageSize` (default `20`, `Int32` in `1..100`), `sort` (`match` default, `title`, `year`), optional `seed` (`movie:<id>` or `tmdb:<id>`, each followed by a canonical positive `Int32` id) and optional `decade` (canonical four-digit value divisible by ten). Each known key MUST allow at most one value; a repeated, empty or malformed value MUST be rejected. `batch` MUST have no binding, no alias and no advertised parameter; with no binding it is an unknown query key and is therefore ignored, so a request carrying only `batch` is served as a normal page 1 request.
- **FR-002**: The response MUST be `{ items: [{ tmdbId, title, releaseYear, posterPath, reason, seeds: [{ key, title }] }], page, pageSize, totalCount, facets: { seeds: [{ key, title, count }], decades: [{ decade, count }] } }`.
- **FR-003**: The admitted list MUST contain every admitted film, in today's match rank order, with at most one film per positive collection across the whole list, keeping the best-ranked one and never dropping uncollected films.
- **FR-004**: Each item MUST retain the existing formatted reason sentence and MUST carry its full eligible seed provenance, deduplicated, in existing preference order, keyed `movie:` for a library source film and `tmdb:` for a marked liked/watched title.
- **FR-005**: Collection selection MUST run once over the whole list before any filter or sort, so a filter never re-selects a representative; a representative lacking the active filter contributes no items.
- **FR-006**: `facets.seeds` MUST be computed after applying only the active `decade` filter, and `facets.decades` (`(releaseYear / 10) * 10`) after applying only the active `seed` filter; items and `totalCount` MUST apply both conjunctively. `facets.seeds` MUST be ordered by count descending, then key ascending with ordinal comparison; `facets.decades` MUST be ordered by decade ascending.
- **FR-007**: Items MUST be ordered by `match`, by `title` case-insensitively ascending, or by `year` newest first with unknown years last, breaking equal keys by match rank and then ascending `tmdbId`.
- **FR-008**: Paging MUST slice the sorted filtered list using a 64-bit offset, preserve the true `totalCount` and facets past the end, and return no items there.
- **FR-009**: Every valid `page == 1` request MUST define a new visit by building and atomically replacing one immutable admitted list; a `page > 1` request MUST reuse the active visit, and MUST build and pin one once on a miss. If the evidence store or OMDb throws during a cold, expired or invalidated build, the exception MUST propagate as an error response: no expired snapshot is served and no new snapshot is pinned.
- **FR-010**: A visit MUST be invalidated by a committed choice `PUT`/`DELETE`, replaced by a new `page == 1` request, and expired after a bounded lifetime — an optional `TimeSpan` configuration value defaulting to 15 minutes, validated at startup to reject `<= TimeSpan.Zero` and `TimeSpan.MaxValue` — evaluated against the injected `TimeProvider`; each request MUST read one captured immutable visit for its items, total and facets.
- **FR-011**: Reused-visit requests MUST perform no live OMDb lookups and MUST NOT admit titles resolved after the visit began; admission MUST keep the existing IMDb floors (6.5 rating, 1,000 votes) and at most 20 live OMDb lookups per admission build.
- **FR-012**: Invalid parameters MUST return `400` ProblemDetails before the disabled-TMDb empty response — a malformed request still returns `400` while TMDb is disabled — and the query validator MUST enforce the same domain invariants so validation failures keep `422`.
- **FR-013**: The contract MUST flow C# DTO → OpenAPI (`web/src/api/openapi.json`) → generated TypeScript (`web/src/api/types.ts`), and the existing outside-library web caller, fixtures and tests MUST consume the generated paged types with clean past-end handling and no new UI behaviour.
- **FR-014**: The choice `PUT` and `DELETE` contracts and semantics MUST remain unchanged.

### Key Entities

- **Admitted card**: An outside-library film that passed the existing floors, with its TMDb id, display title, release year, poster path, formatted reason and seed provenance.
- **Seed provenance**: A `movie:<id>` library source film or `tmdb:<id>` marked liked/watched title that contributed the card, with its title.
- **Facet**: A seed or decade bucket with a count computed over the visit list under the other active filter.
- **Visit snapshot**: The immutable admitted, one-per-collection list built at a visit boundary, with its build time and bounded lifetime.
- **Page request**: The validated `page`, `pageSize`, `sort`, `seed` and `decade` values of one GET.

## Success Criteria

### Measurable Outcomes

- **SC-001**: Selection tests show at most one title per collection across the whole list, the best-ranked one retained, every uncollected title preserved, the next representative entering after a committed choice that excludes the winner, and a choice removal invalidating the visit and rebuilding under the unchanged eligibility and ranking rules.
- **SC-002**: Paging tests show non-overlapping pages whose union is the filtered list, distinct titles on every non-empty page, the real total on a past-end page, and no overflow for an extreme page.
- **SC-003**: Facet tests show counts matching the items under the other filter for both facet blocks over the full pinned list, including when the returned page is truncated or empty, and produce different counts for a cross-filtered request than for an unfiltered one, preserving null-year handling and deduplicated seed counts.
- **SC-004**: A deferred title does not break paging within one visit, warm items, totals and facets stay stable while deferred evidence resolves between pages, a newly eligible deferred title can enter on the next page 1, a warm page greater than 1 performs no live OMDb lookup, and each admission build never exceeds 20 live lookups.
- **SC-005**: API tests cover each sort and each filter — `movie:` and `tmdb:` seed namespaces, decade, and a combined request — the omitted defaults, every malformed and repeated known key including a malformed request while TMDb is disabled, the maximum page size, and an extreme past-end page.
- **SC-006**: The regenerated OpenAPI and TypeScript artifacts and the contract test lock the five parameters, the paged response and the unchanged choice operations, with no `batch` in the GET binding, in any alias of it, or among the advertised parameters.
- **SC-007**: The home-library receipt is the success criterion: recorded HTTP responses for pages 1 to 3 on the home library show different titles on each page. When authorized home-library access is unavailable the requirement stays open and the PR records it as `acceptance pending`; that state is an open requirement, never evidence of success.
- **SC-008**: The existing row remains functional under the regenerated contract with no new visible control, copy or layout.

## Assumptions

- The existing outside-library vertical slice, existing OMDb quota configuration, choice stores, single-user host model and contract generation workflow remain in use; no new project, dependency, layer or persistent schema is introduced.
- `sort` is a closed set of the three lowercase wire tokens `match`, `title` and `year`, represented in Core by a typed Enumeration following the existing `SmartEnum` pattern, and the endpoint parses those exact tokens to it rather than accepting free text.
- `pageSize` defaults to `20` and ranges `1..100`; `sort=title` is `StringComparer.OrdinalIgnoreCase` ascending; `sort=year` is descending with unknown years last; ties use match rank then ascending `tmdbId`; `reason` stays alongside `seeds`. These are recorded `[assumed]` in `specs/DEV-601/ASSUMPTIONS.md`.
- The visit snapshot's bounded lifetime is an optional `TimeSpan` property on `RecommendationOptions` with a validated default of 15 minutes, evaluated through the injected `TimeProvider`. Omitting the configuration key uses that valid default; an explicit value that is zero or negative, or that equals `TimeSpan.MaxValue` (the non-finite case for a `TimeSpan`), fails startup validation via the existing `IValidatableObject` mechanism.
- Implementation waits for Gate 1; delivery gates, the home-library receipt and the review cap follow `specs/DEV-601/brief.md`.
