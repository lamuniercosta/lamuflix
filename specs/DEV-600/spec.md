# Feature Specification: For You rows — one endpoint that composes the whole feed

**Feature Branch**: `feature/600-spec`

**Created**: 2026-12-12

**Status**: gate1: provisional

**Input**: Ticket DEV-600 (parent DEV-490, size L, no `ui:` tag); grill-closed `specs/DEV-600/brief.md` (Q1–Q6); `specs/DEV-600/CONCLUSIONS.md`; `specs/DEV-600/ASSUMPTIONS.md`; Maestri notes `DEV-600` and `recon-DEV-600`; `specs/PRODUCT.md`. Constitution cited only in the plan. Quill invents no decisions beyond the brief.

## Clarifications

### Session 2026-12-12

- Q: Interactive `/speckit-clarify` after grill closure — any remaining critical ambiguity for drafting? → A: None. Grill Q1–Q6 close every inventable drafting choice: per-kind pool and order win over the general FsCheck wording (Q1); the data-access bound, one extra batched read at most, and the authorized `HandlerRegistration.cs` edit (Q2); the frozen wire contract, `hasSeeds` rule, decade subject shape and row `key` format (Q3); measure-first performance with the conditional `HybridCache` branch and the acceptance-pending discipline (Q4); pool routing vs emitted-card `Rewatch`, cadence, `seen` tracking and deterministic tie-breaks (Q5); frozen scope, closing bar and round cap (Q6). Ticket Scope & Technical Design and Done when remain approved authority (`PRODUCT.md` §3). Taste assumptions are logged in `ASSUMPTIONS.md`. No `[NEEDS CLARIFICATION]` markers remain inside this spec for inventable behaviour; any gap Quill cannot close from the brief goes to `DRAFTING_RECEIPT.md` as `needs decision:`.

## What the User Will See

- **Nothing visible**: this delivery is the API only. It adds the single unpaged `GET /api/recommendations/rows` route that composes the whole For You feed server-side; the For You page that renders those rows is a follow-up ticket (`Wanted`, "This ticket is the API; the page is a follow-up ticket"; `brief.md` Frozen scope; `CONCLUSIONS.md` Q6). No existing screen, route, badge or copy changes in this delivery, and `GET /api/recommendations/for-you` stays in place until a later ticket removes it.
- **What it needs to show up**: nothing beyond the default Compose stack. A library of films is enough for the route to answer `200 OK`. Rows that need liked films with usable embeddings appear only when such films exist, and seeds and rows are independent: a library with no eligible seed can still emit qualifying rows (for example `recent`, whose pool comes from the browse port over any film) with `hasSeeds: false`, and a library with an eligible seed can still return an empty feed. Only a feed with no qualifying row at all answers `rows: []`.

## Scope

**In scope** (ticket Wanted 1–8 / Done when / Where it lands; `brief.md` Frozen scope, Plan and task order, Verification):

1. **The single composed-feed route** `GET /api/recommendations/rows`: no parameters, never paged, `200 OK` on successful composition including an empty feed, envelope `{ hasSeeds, rows }` with the `Wanted 5` row shape, `items[].movie` reusing the existing `MovieSummaryResponse` wire record (`CONCLUSIONS.md` Q3).
2. **The 12 Wanted 1 row kinds** with their ticket-defined candidate pools, subject, inside-row order, `Rewatch` rule and `See all` eligibility; not-interested films (`Review.Disliked`) excluded from every row; "unwatched" meaning not watched and not not-interested; ratings are IMDb, and "rating order" is rating descending with unrated films last, then title.
3. **Real similarity hits for liked seeds**: the **raw hit set** is exactly what `GET /api/movies/{seed}/recommendations?take=50` returns today — the AboveBar tier (score ≥ `MinimumSimilarity`) then the StrongReason tier (a full Collection, Director or Themes match), the same MMR and collection grouping, in the endpoint's own order — and a scorer-parity test proves that set before any candidate pool is ordered. The seed and not-interested exclusion and the unwatched-before-watched partition are **post-score** steps applied afterwards, when the ordered candidate pool is formed from that raw set, not part of the parity claim; each item carries the top evidence text (`Wanted 2`). The per-seed scoring and tier selection is extracted from `GetRecommendationsQueryHandler` with that route's behaviour unchanged (`Wanted 6`).
4. **Server-side composition**: the `Wanted 4` walk over pick and rewatch sequences, the "at least 3 films that no row above it showed" qualification, new-then-repeated ordering cut to 10, the two-placed-picks rewatch cadence, series first, `seen` tracking from emitted cards only, and deterministic tie-breaks (`Wanted 3`, `Wanted 4`; `CONCLUSIONS.md` Q1, Q5).
5. **Data access within the frozen bound**: one library feature load plus one scoring context, `recent` order from the existing browse port sorted by `Added`, and at most one batched metadata read on the existing recommendation candidate source/EF adapter if the first pickup task's field inventory finds a gap (`Wanted 6`; `CONCLUSIONS.md` Q2).
6. **Contract chain**: register the route in `OpenApiContractTests` `ExpectedOperations`; regenerate `web/src/api/openapi.json` with `LAMUFLIX_REGENERATE_OPENAPI=true`, then `npm run generate:api`, including generated `web/src/api/types.ts` and `web/src/mocks/handlers.ts` (`Wanted 8`).
7. **Verification**: unit tests per kind (pool, order, `Rewatch`), FsCheck properties over random libraries, one composed-feed integration test through `WebApplicationFactory` and Postgres, the existing per-film recommendation tests passing unmodified, and honest harness gate verdicts (`Done when`; `brief.md` Verification).
8. **Measurement receipt and conditional cache**: measure the uncached route on the home library, report p95 with sample and warmup conditions plus the four shape counts, and activate the `HybridCache` branch only if measured p95 exceeds 1 second (`Wanted 7`; `CONCLUSIONS.md` Q4).

**Out of scope** (ticket Out of scope; `brief.md` Frozen scope):

- The For You page that renders the rows (follow-up ticket), including all row title copy, plurals and localization.
- Watched or liked filters on the Library, so that `See all` could cover more rows.
- Scoring changes; the not-in-library list; the Explore page.
- Removing `/api/recommendations/for-you` (a later ticket, after the page moves).
- New NuGet/npm dependency; new project, top-level folder or architectural layer; any database schema change beyond the ticket's own tables; anything touching `Features:LocalPlay`, secrets or `Process.Start` (all closed at zero changes, `CONCLUSIONS.md` Q2).
- Caching the composed feed unless the measured home-library p95 exceeds 1 second.
- Anything else is a follow-up issue, not a finding in this round.

**Precedence**: The ticket's Scope & Technical Design and Done when are approved authority (`PRODUCT.md` §3). `brief.md` Q1–Q6 plus `CONCLUSIONS.md` govern plan boundaries and interpretation; `ASSUMPTIONS.md` carries the taste rulings. Quill invents no decisions. Only Keel declares PLAN FROZEN after independent reread.

## Domain vocabulary *(mandatory — spec-local clarification of existing ticket/brief meanings only; no CONTEXT.md expansion)*

**Row kind**
One of the 12 `Wanted 1` identifiers: `series`, `becauseYouLiked`, `recent`, `short`, `genreToWatch`, `highlyRated`, `romcomsLoved`, `genreLoved`, `director`, `actor`, `highestRated`, `decadeLoved`.
_Avoid_: inventing a 13th kind; serializing kinds as numbers.

**Row**
One composed feed entry carrying `key`, `kind`, `rewatch`, `subject`, `seeAll`, and up to 10 `items`.
_Avoid_: calling a candidate row a row before it qualifies; calling a Library page a row.

**Candidate row**
A row built from its kind's pool in the kind's explicit order, before the feed walk decides whether it qualifies.
_Avoid_: treating a dropped candidate row as an emitted row.

**New film / repeated film**
Relative to one candidate row at its turn in the walk: a new film appears in no row already emitted above it; a repeated film does.
_Avoid_: calling a film new because the row is new; counting films of dropped rows as shown.

**Real similarity hit**
An item returned today by `GET /api/movies/{seed}/recommendations?take=50` for that seed: AboveBar tier then StrongReason tier, same MMR and collection grouping. The hit set is the raw scorer output in the endpoint's own order; removing the seed and not-interested films and partitioning unwatched before watched produce that seed's candidate pool, not the hit set.
_Avoid_: padding a row to reach a count; treating a keyword-only or score-below-bar film as a hit; calling the ordered candidate pool the raw hit set.

**Pick sequence / rewatch sequence**
The two ordered candidate streams of `Wanted 4.2` and `Wanted 4.3`: picks carry `becauseYouLiked` rows with at least one unwatched hit, rewatch rows carry the `becauseYouLiked` rows with none.
_Avoid_: re-deriving a candidate's stream from its emitted cards; merging the two streams.

**Placed pick**
A qualifying candidate row from the pick sequence that was emitted during the walk.
_Avoid_: counting series, rewatch rows, dropped rows, or absent template slots as placed picks.

**Rewatch flag**
The row-level boolean computed from the row's emitted (≤ 10) cards after the new-before-repeated cut, per the kind's `Wanted 1` rule.
_Avoid_: deriving it from the full pool; deriving it from the emitted order before slicing.

**Subject**
The row identity carried on the wire: `{ id, name }` for `becauseYouLiked` (movie ID), `genreToWatch` / `genreLoved` (genre ID), `director` / `actor` (person ID) and `decadeLoved` (`{ id: <decadeStart>, name: "<decadeStart>" }`); `null` for subjectless kinds.
_Avoid_: localized display titles for subjects (web follow-up).

**Row key**
`"<kind>:<subject.id>"` when the subject is non-null, `"<kind>"` when it is null (`ASSUMPTIONS.md`).
_Avoid_: array-position keys; per-request unstable keys.

**See all**
The optional Library target for a row: `sort`/`direction`/`genreIds`/`directorId`/`actorIds` and the Library's own count for that exact filter, which is unfiltered by watched or liked state.
_Avoid_: narrowing the count by row membership; emitting `seeAll` for kinds no single Library filter covers.

**Seed**
A liked library film eligible as a similarity seed: non-`Pending` with a usable embedding under the existing per-film recommendation seed rules.
_Avoid_: treating a watched-only, watchlist-only or disliked film as a seed.

**hasSeeds**
Envelope boolean, true iff at least one liked library film is an eligible seed, even when no `becauseYouLiked` row survives.
_Avoid_: inferring it from a non-empty `rows`; broadening it to watched or watchlist signals.

**Evidence**
`items[].evidence`, the top evidence text of a real similarity hit (`"Same director: Martin Scorsese"`), `null` on every non-similarity kind.
_Avoid_: evidence on genre/director/actor/listing kinds; re-deriving evidence from titles.

Consumed vocabulary (already in use; not redefined): For You, library, watched, liked, not interested, collection, above-the-bar, strong reason, MMR, `MovieSummaryResponse`, OpenAPI → generated TypeScript contract chain.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Every row kind builds its ticket pool in its ticket order (Priority: P1) 🎯 MVP

The composer produces, for each of the 12 kinds, exactly the films the ticket names, in the order the ticket names, with the ticket's subject and `See all` eligibility, excluding not-interested films.

**Why this priority**: A composed feed is only as good as its pools; every later rule (qualification, `Rewatch`, `See all`) reads from these pools.

**Independent Test**: Unit tests per kind with fixed libraries assert pool membership, inclusion/exclusion of watched, liked and not-interested films, inside-row order including unrated-last-then-title, subject identity, and which kinds carry `See all` and with which filter. No feed walk needed.

**Acceptance Scenarios**:

1. **Given** a library with unwatched and watched members of a collection that has a watched film, **When** `series` is built, **Then** it holds only the unwatched members of that collection and is ordered by collection then release year, with `subject: null`, `rewatch: false` and `seeAll: null`.
2. **Given** a liked film with real similarity hits, **When** `becauseYouLiked` is built for that seed, **Then** exactly one candidate row exists for that seed, holding its real hits minus the seed and not-interested films, with unwatched hits first and then watched hits, each in hit order, subject = the seed movie, and `seeAll: null`.
3. **Given** a library of mixed watched state, **When** `recent` is built, **Then** it holds any film (not just unwatched) minus not-interested films in `AddedAt` descending order, with `subject: null`, `rewatch: false` and `seeAll` = Library `sort: Added`, `direction: Descending`, count = the Library's count for that filter.
4. **Given** a library with 100-minute and 99-minute films, **When** `short` is built, **Then** it holds only unwatched films with runtime ≤ 100 min in rating order, with `seeAll: null`.
5. **Given** a library with genres, **When** `genreToWatch` is built, **Then** one candidate row exists per genre holding that genre's unwatched films in rating order, subject = the genre, and `seeAll` = Library filtered by that genre with the Library's own count.
6. **Given** a library with IMDb ratings, **When** `highlyRated` is built, **Then** it holds only unwatched films with rating ≥ 7.5 in rating order, with `seeAll: null`.
7. **Given** a library with Romance and Comedy films, **When** `romcomsLoved` is built, **Then** it holds only liked and watched films that are both Romance and Comedy in rating order, with `rewatch: true` and `seeAll: null`.
8. **Given** a library with genres, **When** `genreLoved` is built, **Then** one candidate row exists per genre holding that genre's liked and watched films in rating order, `rewatch: true`, `seeAll: null`.
9. **Given** directors with ≥ 3 library films and ≥ 1 liked film, **When** `director` is built, **Then** one candidate row exists per qualifying director holding unwatched films, then liked watched films, then other watched films, each in rating order, subject = the person, and `seeAll` = Library filtered by that director with the Library's own count.
10. **Given** the same shape over the main cast, **When** `actor` is built, **Then** the rule is identical using `Actors` (not `FullCast`), subject = the person, `seeAll` = Library filtered by that actor.
11. **Given** a library with liked films, **When** `highestRated` is built, **Then** it holds liked films in rating order, `rewatch: true`, `seeAll: null`.
12. **Given** a library with liked films across decades, **When** `decadeLoved` is built, **Then** one candidate row exists per decade holding that decade's liked films in rating order, subject `{ id: <decadeStart>, name: "<decadeStart>" }`, `rewatch: true`, `seeAll: null`.
13. **Given** any library, **When** any kind is built, **Then** no not-interested film appears in any pool, and a genre/director/actor/decade row with no eligible film yields no candidate row.

---

### User Story 2 - Liked seeds reuse today's real similarity hits (Priority: P1)

Extracting the per-seed scorer and tier selection leaves `/api/movies/{id}/recommendations` byte-for-byte unchanged, so `becauseYouLiked` rows are today's real hits rather than a new ranking.

**Why this priority**: The ticket forbids new scoring and padding; the existing endpoint is the definition of a hit.

**Independent Test**: The existing per-film recommendation tests run unmodified and green; new tests prove take=50 semantics, AboveBar-then-StrongReason tier selection, MMR and collection grouping reuse, seed and not-interested exclusion, and top evidence text.

**Acceptance Scenarios**:

1. **Given** the extracted scoring and tier selection, **When** the existing per-film recommendation test suite runs, **Then** every test passes with no test change.
2. **Given** a liked seed, **When** its raw hit set is built, **Then** it equals the `take=50` result set exactly as today's endpoint returns it, in the endpoint's own order — this scorer-parity check runs before any candidate pool is ordered, and the raw set is not itself a row.
3. **Given** a raw hit set with unwatched and watched hits interleaved, **When** its `becauseYouLiked` candidate pool is ordered, **Then** the pool is the raw set minus the seed and not-interested films, stable-partitioned into the unwatched hits in raw hit order followed by the watched hits in raw hit order, and no hit is reordered inside either partition.
4. **Given** a watched hit film in the AboveBar tier and an unwatched hit film in the StrongReason tier, **When** the raw hit set is built, **Then** both appear in the endpoint's own tier order, the watched AboveBar hit ahead of the unwatched StrongReason hit, and that raw order is preserved for the parity proof; **When** the ordered candidate pool is formed from that raw set, **Then** the watched AboveBar hit moves behind the unwatched StrongReason hit, the seed and any not-interested film are removed after the parity proof, and the pool is a stable partition — all unwatched hits in raw hit order followed by all watched hits in raw hit order — with no hit reordered inside either partition (FR-007, FR-008).
5. **Given** a hit with evidence text, **When** the row item is emitted, **Then** `items[].evidence` carries the top evidence text; **Given** a hit with no evidence, **Then** `evidence` is `null`.

---

### User Story 3 - The composer walks the feed and qualifies rows (Priority: P1)

The feed is composed in the `Wanted 4` order with the "at least 3 new films" rule, new-before-repeated cards cut to 10, rewatch after every two picks, and `Rewatch` derived from the emitted cards.

**Why this priority**: This is the deliverable the ticket exists for — a walk over every candidate row that only the server can do.

**Independent Test**: Unit and FsCheck coverage over random libraries: template order, series first, qualification boundary at 3 new films, stable new-then-repeated partition, cap of 10, rewatch cadence, skipped slots not consuming the cadence, `seen` growth from emitted cards only, and per-kind `Rewatch`.

**Acceptance Scenarios**:

1. **Given** a qualifying `series` candidate, **When** the feed is composed, **Then** it is the first row, its emitted cards update `seen`, and it is not counted as a placed pick.
2. **Given** the pick template, **When** picks place, **Then** the order is `becauseYouLiked[0]`, `recent`, `becauseYouLiked[1]`, `genreToWatch[0]`, `becauseYouLiked[2]`, `short`, `becauseYouLiked[3]`, `genreToWatch[1]`, `highlyRated`, then alternating remaining `becauseYouLiked` and `genreToWatch`, with absent slots and dropped rows skipped and consuming no cadence.
3. **Given** the rewatch template, **When** rewatch rows place, **Then** the order starts `romcomsLoved`, `director[0]`, `genreLoved[0]`, `actor[0]`, `becauseAllWatched[0]`, `director[1]`, `genreLoved[1]`, `actor[1]`, `highestRated`, `becauseAllWatched[1]`, then round-robin over remaining `genreLoved`, `director`, `actor`, `becauseAllWatched` and `decadeLoved`.
4. **Given** two placed pick rows, **When** the walk continues, **Then** the next qualifying rewatch row is placed before the next pick in the same single walk, with the rewatch cursor advancing past skipped rewatch candidates; **Given** picks run out, **Then** the remaining qualifying rewatch rows are drained in the tail order the template already established, never in a second traversal and never in a re-derived order.
5. **Given** a candidate row with exactly 3 films new to the feed and 5 repeats, **When** it is emitted, **Then** it shows its 3 new films in row order followed by its repeats in row order; **Given** 2 new films, **Then** the row is dropped entirely and its films do not join `seen`.
6. **Given** a candidate row with 12 new films, **When** it is emitted, **Then** only its first 10 new films are cards and only those 10 join `seen`.
7. **Given** an emitted `becauseYouLiked` row whose live cards are all watched, **When** the row is serialized, **Then** `rewatch` is `true`; **Given** any live card is unwatched, **Then** `rewatch` is `false`.
8. **Given** an emitted `director` or `actor` row with more watched cards than unwatched, **Then** `rewatch` is `true`; **Given** half or fewer, **Then** `rewatch` is `false`.
9. **Given** a `Wanted 1` "always" kind, **When** emitted, **Then** `rewatch` is `true`; **Given** a "no" kind, **Then** `rewatch` is `false`.
10. **Given** two candidate films equal on every ticket sort key, **When** the row is ordered, **Then** the lower domain ID comes first, deterministically across requests.

---

### User Story 4 - One route answers the whole feed (Priority: P1)

`GET /api/recommendations/rows` returns the composed feed in a single `200 OK` response with the frozen `Wanted 5` wire shape, `hasSeeds`, subjects, keys, evidence and `See all`.

**Why this priority**: This is the contract the follow-up page consumes; without it nothing is delivered.

**Independent Test**: HTTP tests and one `WebApplicationFactory` + Postgres integration test assert route, status, envelope, `hasSeeds` true/false cases including an empty feed with seeds, row keys, subject shapes, `evidence` nullability, `seeAll` presence and count semantics, and `MovieSummaryResponse` reuse; `OpenApiContractTests` plus regenerated OpenAPI and TypeScript assert the shape.

**Acceptance Scenarios**:

1. **Given** a library with at least one eligible liked seed, **When** the route is called, **Then** it returns `200 OK` with `hasSeeds: true`, and `rows` may still be `[]` when no row qualifies; **Given** no eligible seed, **Then** `hasSeeds: false` while qualifying rows that need no seed (for example `recent`) may still be emitted, so `hasSeeds: false` does not imply `rows: []`.
2. **Given** eligible seeds whose `becauseYouLiked` rows all fail the 3-new-films rule, **When** the route is called, **Then** `hasSeeds` is still `true` and `rows` holds whatever other kinds qualified, or is `[]` when none did.
3. **Given** any successful call, **When** a row is inspected, **Then** `key` is `"<kind>:<subject.id>"` for a subject row and `"<kind>"` for a subjectless row, and `kind` is one of the 12 camelCase identifiers.
4. **Given** the route, **When** it is called with any query string or paging parameter, **Then** the response is unaffected (no parameters are defined; the feed is never paged).
5. **Given** a `seeAll`-bearing row, **When** it is inspected, **Then** only the fields its kind defines are present and `count` equals the Library's count for that exact filter with no watched or liked narrowing; **Given** any other kind, **Then** `seeAll` is `null`.
6. **Given** the regenerated contract, **When** the OpenAPI document and generated TypeScript are checked, **Then** `GET /api/recommendations/rows` is present with the envelope shape, `MovieSummaryResponse` is reused for `items[].movie`, and MSW handlers are regenerated from the same source.
7. **Given** a library of any shape, **When** the route is called, **Then** no not-interested film appears anywhere in the feed and no film appears twice inside one row.

---

### User Story 5 - Measure first, cache only on evidence (Priority: P2)

The uncached route is measured on the home library and reported with its shape; the cache branch is a conditional consequence, not a default.

**Why this priority**: The ticket forbids speculative caching and demands a receipt; this story protects the delivery from both over-engineering and a false performance claim.

**Independent Test**: A recorded measurement run of the uncached route reports p95, sample and warmup conditions, and the four shape counts; if p95 > 1 s, the cache tests prove shared invalidation on both write paths and a remeasurement; if no authorized home run exists, the PR records `acceptance pending`.

**Acceptance Scenarios**:

1. **Given** an authorized home-library run, **When** the uncached route is measured, **Then** the PR reports p95, sample and warmup conditions, rows, `becauseYouLiked` rows, distinct films and unwatched films reached, with the wireframe figures treated as reference only.
2. **Given** measured uncached p95 of exactly 1 s, **When** delivery completes, **Then** the strict target is recorded as missed by the measurement and no cache or persistence write-path file is edited, because the branch opens only above 1 s.
3. **Given** measured uncached p95 below 1 s, **When** delivery completes, **Then** the target is recorded as met and no cache or persistence write-path file is edited.
4. **Given** measured uncached p95 above 1 s, **When** the cache branch opens, **Then** the composed feed is cached in the existing `HybridCache` under a tag invalidated on the taste-profile write paths, freshness is tested on both the movie-repository write and the playback insert, and p95 is remeasured with an explicit verdict on whether the cached endpoint now meets the strict p95 < 1 s target.
5. **Given** either measured case, **When** delivery completes, **Then** the uncached baseline p95 and its sample and warmup conditions are recorded, so the cached figure is always read against an uncached one.
6. **Given** no authorized home-library measurement, **When** delivery completes, **Then** the cache stays unactivated and the performance acceptance criterion is recorded as `acceptance pending`, never as passed.

---

### Edge Cases

- Library with no liked film → `hasSeeds: false`; kinds that need liked films (`genreLoved`, `highestRated`, `decadeLoved`, `romcomsLoved`, `director`, `actor`, all `becauseYouLiked`) yield nothing; the seedless kinds (`series`, `recent`, `short`, `genreToWatch`, `highlyRated`) can still emit qualifying rows, so a seedless library can return a non-empty feed with `hasSeeds: false`.
- No enriched library entries → the snapshot-backed pools (including every liked-seed pool) are empty, but `recent` still comes from the browse port over any film, so `rows: []` is not implied; only a feed where no candidate row reaches 3 new films returns `rows: []`.
- A candidate row with fewer than 3 new films at its turn (including a row whose repeats exceed its new films) is dropped whole, never shortened.
- Films already emitted above can only **reduce** a candidate's count of new IDs, never raise it, so a film that repeats stays repeated and qualification is evaluated at the candidate's turn against that reduced set, never against the whole pool; a candidate that loses some of its IDs to the rows above still qualifies whenever at least three distinct new IDs remain.
- Series with a null release year → those films order last within the collection (null-last convention), tie-broken by ID.
- A liked seed whose hits are all watched → its row belongs to the rewatch sequence, not the pick sequence.
- `decadeLoved` with a single liked film in a decade → still one candidate row for that decade, carrying `subject: { id: <decadeStart>, name: "<decadeStart>" }` and therefore `key: "decadeLoved:<decadeStart>"`.
- `short`/`highlyRated` boundaries are inclusive (runtime ≤ 100 min, rating ≥ 7.5).
- No film rated → rating order falls back to title.
- A row whose kind has no single Library filter → `seeAll: null`, never a partial filter.
- The route is never paginated and returns the whole feed in one response, so the feed cannot shift between pages.
- Empty candidate streams → the walk places only what exists and still returns `200 OK`.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: The system MUST expose `GET /api/recommendations/rows` with no parameters, no paging, and `200 OK` on successful composition including an empty feed, returning `{ hasSeeds: bool, rows: [...] }`; an unexpected fault surfaces through the existing global ProblemDetails `500` mapping and a cancelled request through the existing host handling, never as an empty success (`Wanted 5`; Q3).
- **FR-002**: `rows[]` MUST carry `key`, `kind`, `rewatch`, `subject` (nullable `{ id, name }`), `seeAll` (nullable) and `items[]`, where each item is `{ movie: MovieSummaryResponse, evidence: string | null }` (`Wanted 5`; Q3).
- **FR-003**: `kind` MUST be one of the 12 camelCase string identifiers from `Wanted 1` — `series`, `becauseYouLiked`, `recent`, `short`, `genreToWatch`, `highlyRated`, `romcomsLoved`, `genreLoved`, `director`, `actor`, `highestRated`, `decadeLoved` — never a numeric enum (`Wanted 1`; Constitution API rules; Q3).
- **FR-004**: `key` MUST be `"<kind>:<subject.id>"` when `subject` is non-null and `"<kind>"` when null, deterministic across calls (`ASSUMPTIONS.md`; Q3).
- **FR-005**: `hasSeeds` MUST be `true` iff at least one liked library film is an eligible similarity seed (non-`Pending` with a usable embedding), even when zero `becauseYouLiked` rows survive (`Wanted 1`, `Wanted 6`, `Open points` bullet 4; Q3).
- **FR-006**: `series` MUST hold unwatched films whose collection has a watched film, ordered by collection then release year, `subject: null`, `rewatch: false`, `seeAll: null` (`Wanted 1`).
- **FR-007**: `becauseYouLiked` MUST produce one candidate row per liked film, and its ordered candidate pool MUST be FR-008's raw hit set minus the seed and not-interested films, stable-partitioned into the unwatched hits in raw hit order followed by the watched hits in raw hit order; `subject` is the seed movie; `seeAll: null`; candidate order across seeds is unwatched-hit count descending, then top hit score descending, then hit count descending, then title (`Wanted 1`, `Wanted 3`; Q5).
- **FR-008**: The raw hit set for a seed MUST be exactly today's `GET /api/movies/{seed}/recommendations?take=50` result in the endpoint's own order — AboveBar tier (score ≥ `MinimumSimilarity`) then StrongReason tier (full Collection, Director or Themes match), the same MMR and collection grouping — and scorer parity MUST be proven against that raw set before any candidate pool is ordered; the seed and not-interested exclusion and the watch partition are applied afterwards under FR-007, and `evidence` carries the top evidence text when one exists (`Wanted 2`; Q3, Q5).
- **FR-009**: `recent` MUST hold any film minus not-interested films, ordered `AddedAt` descending sourced from the existing browse port sorted by `Added`, `subject: null`, `rewatch: false`, and `seeAll` = `{ sort: "Added", direction: "Descending", count }` (`Wanted 1`, `Wanted 6`; Q3).
- **FR-010**: `short` MUST hold unwatched films with runtime ≤ 100 min in rating order, `seeAll: null` (`Wanted 1`).
- **FR-011**: `genreToWatch` MUST produce one candidate row per genre holding that genre's unwatched films in rating order, `subject` = the genre, `seeAll` = `{ genreIds: [id], count }`, candidate order liked films in that genre descending (`Wanted 1`, `Wanted 3`).
- **FR-012**: `highlyRated` MUST hold unwatched films with rating ≥ 7.5 in rating order, `seeAll: null` (`Wanted 1`).
- **FR-013**: `romcomsLoved` MUST hold liked and watched films that are both Romance and Comedy in rating order, `rewatch: true`, `seeAll: null` (`Wanted 1`).
- **FR-014**: `genreLoved` MUST produce one candidate row per genre holding that genre's liked and watched films in rating order, `rewatch: true`, `seeAll: null`, candidate order pool size descending (`Wanted 1`, `Wanted 3`).
- **FR-015**: `director` MUST produce one candidate row per director with ≥ 3 library films and ≥ 1 liked film, holding unwatched films then liked watched films then other watched films, each in rating order, `subject` = the person, `seeAll` = `{ directorId: id, count }`, candidate order liked films descending then library films descending then name (`Wanted 1`, `Wanted 3`).
- **FR-016**: `actor` MUST apply the `director` rule over the main cast (`Actors`, not `FullCast`), `subject` = the person, `seeAll` = `{ actorIds: [id], count }` (`Wanted 1`).
- **FR-017**: `highestRated` MUST hold liked films in rating order, `rewatch: true`, `seeAll: null` (`Wanted 1`).
- **FR-018**: `decadeLoved` MUST produce one candidate row per decade holding that decade's liked films in rating order, `subject` = `{ id: <decadeStart>, name: "<decadeStart>" }`, `rewatch: true`, `seeAll: null`, candidate order liked films descending then decade ascending (`Wanted 1`, `Wanted 3`; Q3).
- **FR-019**: "Unwatched" MUST mean not watched and not not-interested; not-interested films (`Review.Disliked`) MUST never appear in any row; "rating order" MUST be IMDb rating descending with unrated films last, then title (`Wanted 1`).
- **FR-020**: `seeAll.count` MUST equal the Library's own count for that exact filter, with no narrowing by watched or liked state and OR semantics for genres; kinds without a single Library filter MUST carry `seeAll: null` (`Wanted 1`, `Wanted 5`).
- **FR-021**: Feed composition MUST follow `Wanted 4.1`–`4.5` in one single walk — series first, then the pick template and the rewatch template driven by one rewatch cursor — placing the next qualifying rewatch row after every 2 placed picks and draining the remaining qualifying rewatch rows once picks run out; the tail round-robin order over the remaining rewatch streams MUST be established by the template before that drain and the drain MUST continue it rather than re-derive it, and a rewatch candidate that is skipped, absent or dropped MUST be passed over without consuming a cadence slot (`Wanted 4`; Q5).
- **FR-022**: Qualification MUST count at least 3 **distinct** films whose IDs appear in no row emitted above (distinctness is by film ID, so a duplicated film cannot count twice), and a row with fewer than 3 such films MUST be dropped whole; each emitted row MUST take its new films in row order then its repeated films in row order, contain no duplicated film inside itself, and be cut to 10 (`Wanted 4.5`; Q1, Q5).
- **FR-023**: `seen` IDs MUST grow only from the emitted (≤ 10) cards of placed rows, never from dropped rows or truncated cards; absent template slots and dropped rows MUST NOT consume the 2-placed-picks cadence; `series` MUST place first without counting as a placed pick (`Wanted 4`, `Why`; Q5).
- **FR-024**: `rewatch` MUST be computed from the row's emitted (≤ 10) cards after the cut: all emitted cards watched for `becauseYouLiked`; strict majority (`watched * 2 > emitted`) for `director` and `actor`; `false` for `Wanted 1` "no" kinds; `true` for "always" kinds (`Wanted 1`; Q5).
- **FR-025**: Candidate routing to the pick or rewatch sequence MUST be decided from the `becauseYouLiked` candidate's full pool before the walk: at least one unwatched hit → pick; none → rewatch (`Wanted 3`, `Wanted 4.3`; Q5).
- **FR-026**: The library features and scoring context MUST be loaded once and every liked seed scored in memory; `recent` order MUST come from the existing browse port; at most one batched metadata read may be added to the existing recommendation candidate source/EF adapter if the pickup field inventory finds a gap, and never a second full library load (`Wanted 6`; Q2).
- **FR-027**: The per-seed scoring and tier selection MUST be extracted from `GetRecommendationsQueryHandler` into a reusable piece with `GET /api/movies/{id}/recommendations` behaviour unchanged and its existing tests passing unmodified (`Wanted 6`; `Done when`; Q2).
- **FR-028**: The route MUST be registered in `OpenApiContractTests` `ExpectedOperations` and the contract artifacts regenerated (`LAMUFLIX_REGENERATE_OPENAPI=true`, then `npm run generate:api`), including `web/src/api/openapi.json`, `web/src/api/types.ts` and `web/src/mocks/handlers.ts` (`Wanted 8`; Q3).
- **FR-029**: Unit tests MUST cover every row kind's pool, order and `Rewatch` rule, plus empty input, insufficient new films and the new/repeated partition; FsCheck properties MUST hold for at most 10 cards per row, at least 3 new films per emitted row, no duplicated film within a row, similarity-tier-only `becauseYouLiked` cards, ticket order preserved in both the new prefix and repeated suffix for all 12 kinds, unwatched-before-watched among new films for the watch-partitioned kinds (`becauseYouLiked`, `director`, `actor`, plus the vacuous single-watch-state kinds `series`, `short`, `genreToWatch`, `highlyRated`, `romcomsLoved`, `genreLoved`) and not for `recent`, `highestRated` or `decadeLoved`, no not-interested film anywhere, and the per-kind `Rewatch` rule (`Done when`; Q1).
- **FR-030**: One integration test through `WebApplicationFactory` and Postgres MUST return a composed feed, and the exact-ticket `Done when` behaviours for `hasSeeds` and `See all` count MUST be covered (`Done when`; brief Verification).
- **FR-031**: The uncached route MUST be measured on the home library and reported with p95, sample and warmup conditions and the four shape counts; the strict target is p95 strictly under 1 second, so a measured 1 second or more misses it; `HybridCache` MUST stay unactivated unless measured uncached p95 exceeds 1 second (exactly 1 second opens nothing); when the branch opens, the remeasurement MUST report whether the cached endpoint meets the strict target; the uncached baseline MUST be recorded in either measured case; without an authorized home run the criterion MUST be recorded as `acceptance pending` (`Wanted 7`; Q4).
- **FR-032**: Every explicit ticket sort key MUST be preserved, and any remaining exact tie MUST be broken deterministically by ascending domain ID — `MovieId`, `CollectionId` with a null release year last inside `series`, `GenreId`, `PersonId`, and the ascending decade integer in `decadeLoved` — with ordinal string comparison on the ticket-named title key, the name keys **and the collection key**, so ordering is identical across requests; this requirement, not the row-key FR-004, governs ordering determinism (`ASSUMPTIONS.md`; Q5).

### Key Entities

- **Composed feed response**: `{ hasSeeds, rows }`, `200 OK` on successful composition including an empty feed, never paged.
- **Row**: kind identity, deterministic key, nullable subject, nullable `seeAll`, `rewatch`, 3 to 10 distinct items.
- **Row item**: the existing `MovieSummaryResponse` plus nullable `evidence`.
- **Candidate row**: a kind's pool in the kind's order, awaiting qualification.
- **Similarity hit**: a scored AboveBar or StrongReason library film for one liked seed, carrying top evidence.
- **See all target**: optional Library filter descriptors plus the Library's own count.
- **Seen set**: the set of film IDs already shown by emitted rows.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: A caller gets the entire For You feed from one call to `GET /api/recommendations/rows`; the response contains every row the feed rules permit and no page/offset parameter exists.
- **SC-002**: Every one of the 12 kinds is proven by unit tests on pool membership, exclusion rules, inside-row order, subject identity, its `Rewatch` constant or majority rule and `See all` eligibility, through named tests or an explicit per-kind assertion matrix; a reviewer can trace each kind's behaviour to a passing test.
- **SC-003**: FsCheck properties over random libraries pass for the 10-card cap, the 3-new-distinct-films qualification, no duplicate film inside a row, similarity-tier-only `becauseYouLiked` cards, order preservation in both partitions for all 12 kinds, unwatched-before-watched among new films for the watch-partitioned kinds, no not-interested film, and the per-kind `Rewatch` rule.
- **SC-004**: The existing per-film recommendation tests pass with no modification, and `GET /api/movies/{id}/recommendations` keeps its wire shape.
- **SC-005**: One integration test through `WebApplicationFactory` and real Postgres returns a composed feed; `hasSeeds` is `true` with an empty-but-seeded feed and `false` without seeds; `seeAll.count` matches the Library's count for that filter.
- **SC-006**: The OpenAPI document, generated TypeScript and regenerated MSW handlers expose the new route with the frozen envelope shape, and `OpenApiContractTests` lists the operation.
- **SC-007**: The delivery reports uncached home-library p95 — strictly under 1 second is the strict target, so a measured 1 second or more is reported as a miss — the sample and warmup conditions, and rows / `becauseYouLiked` rows / distinct films / unwatched films reached; when the cache branch opens it also reports whether the remeasured endpoint meets the strict target; or records the performance criterion as `acceptance pending` when no authorized home run is available.
- **SC-008**: Every applicable harness gate reports an honest verdict on the rebased head — build, tests, format, static analysis, property, mutation, contract and web gates — with scope-empty `SKIPPED` never reported as PASS.
- **SC-009**: The Size L review closes only with Sentry, Ledger and Compass reports on the reviewed head, every verified in-scope finding at any severity closed with evidence or an explicit allowed disposition, at most two review rounds and two fix commits per round.

## Assumptions

- The three taste rulings in `ASSUMPTIONS.md` apply: the decade subject wire format, the deterministic row `key` format, and ascending-domain-ID tie-breaks after every explicit ticket sort key.
- `RecommendationLibrarySnapshot` plus the browse port supply enough data for pools and ordering, and at most one batched metadata read is added; the first pickup task's field inventory decides (`CONCLUSIONS.md` Q2).
- The scoring context (genre weights, keyword counts, crowd scoring, recency decay) is reusable outside `GetRecommendationsQueryHandler` without behaviour change; its extraction is a refactor, not a scoring change.
- The home-library measurement needs owner/authorized access; when it is unavailable, `acceptance pending` is the honest receipt (`CONCLUSIONS.md` Q4).
- The `HybridCache` branch is out of scope unless measurement triggers it, and then only the ticket-named write-path files are touched.
- No new `CONTEXT.md` glossary terms are required; the vocabulary above is spec-local.
- No owner structural checkbox is open: the grill closed at Q6 with zero unresolved structural checkboxes, and this delivery changes no ticket text and departs from no constitution principle.
