# Contract note — `GET /api/recommendations/rows`

**Feature**: DEV-600 | **Spec**: `specs/DEV-600/spec.md` | **Decisions**: `CONCLUSIONS.md` Q3 (frozen wire contract), Q4 (performance), Q5 (composition) | **Template**: `Wanted 5`

This note fixes the wire shape only. It does not restate pool or composition rules, which `spec.md` carries.

## Operation

| Item | Value |
|---|---|
| Method and path | `GET /api/recommendations/rows` |
| Parameters | none — no query string, no paging, no offset |
| Success | `200 OK` on successful composition, including `rows: []` |
| Faults | the existing global ProblemDetails mapping answers `500` with a trace ID for an unexpected dependency fault; client cancellation and disconnect follow the existing host handling and never return an empty success |
| Access | the route is mapped inside the existing recommendation route group, so it inherits that group's existing access policy unchanged and returns the installation's shared taste-profile data within that policy; no new authorization, throttling or compression rule is introduced |
| Endpoint mapping | `RecommendationEndpoints.MapRecommendationEndpoints` |
| Operation name | `GetRecommendationRows` (registered in `OpenApiContractTests` `ExpectedOperations`) |
| Read consistency | snapshot, browse and Library count reads happen at independent points, so a concurrent write may be visible to some reads and not others; the feed gives no cross-read snapshot guarantee, `recent` order comes from the browse port and `seeAll.count` from the matching Library filter |

## Envelope

```text
{ hasSeeds: boolean,
  rows: [ Row ] }
```

- `hasSeeds` is `true` iff at least one liked library film is an eligible similarity seed (non-`Pending`, usable embedding), even when zero `becauseYouLiked` rows survive the 3-new-films rule (`CONCLUSIONS.md` Q3).
- `hasSeeds` and `rows` are independent: a library with no eligible seed can still return qualifying rows (for example `recent`) with `hasSeeds: false`, and a library with an eligible seed can still return `rows: []`.
- `rows` is ordered as composed by the `Wanted 4` walk, and is `[]` only when no candidate row reaches the 3-new-films qualification.

## Row

```text
{ key: string,
  kind: "series" | "becauseYouLiked" | "recent" | "short" | "genreToWatch" | "highlyRated"
      | "romcomsLoved" | "genreLoved" | "director" | "actor" | "highestRated" | "decadeLoved",
  rewatch: boolean,
  subject: { id: integer, name: string } | null,
  seeAll: { genreIds?: [integer], directorId?: integer, actorIds?: [integer],
            sort?: "Added", direction?: "Descending", count: integer } | null,
  items: [ RowItem ] }
```

- `key` = `"<kind>:<subject.id>"` when `subject` is non-null, `"<kind>"` when `null` (`ASSUMPTIONS.md`).
- `kind` is the camelCase string identifier; never a numeric enum. The C# DTO declares it as a string, the OpenAPI document renders a DTO-backed string schema listing the twelve permitted names, and the generated TypeScript type is that string — all twelve names are documented here and proven by outbound JSON assertions (T032, T034).
- `subject` identity by kind: `becauseYouLiked` → movie ID; `genreToWatch` / `genreLoved` → genre ID; `director` / `actor` → person ID; `decadeLoved` → `{ id: <decadeStart>, name: "<decadeStart>" }` (e.g. `{ id: 1990, name: "1990" }`); `series`, `recent`, `short`, `highlyRated`, `romcomsLoved`, `highestRated` → `null`.
- `seeAll` is populated only for `recent` (`sort: "Added"`, `direction: "Descending"`), `genreToWatch` (`genreIds`), `director` (`directorId`) and `actor` (`actorIds`); unused filter fields are omitted; `null` on the other 8 kinds.
- `seeAll.count` equals the Library's own count for that exact filter, unfiltered by watched or liked state, OR semantics for genres.
- `items` holds 3 to 10 distinct entries: an emitted row has at least 3 films new to the rows above it, never repeats a film inside itself, and never exceeds 10 cards.
- The row count is derived, not capped: at most one emitted row per three distinct eligible films, so a library of `N` distinct eligible films yields at most `floor(N / 3)` rows. There is no fixed row cap and no page or offset parameter.

## RowItem

```text
{ movie: MovieSummaryResponse,
  evidence: string | null }
```

- `movie` reuses the existing `MovieSummaryResponse` wire record (`src/LamuFlix.Api/Endpoints/LibraryResponses.cs:16`); no new summary record is introduced.
- `evidence` carries the top evidence text on `becauseYouLiked` similarity hits only and is `null` everywhere else and when a hit has no evidence.

## Contract chain

1. C# DTOs in `src/LamuFlix.Api/Endpoints/`.
2. `LAMUFLIX_REGENERATE_OPENAPI=true` regenerates `web/src/api/openapi.json`.
3. `npm run generate:api` regenerates `web/src/api/types.ts` and `web/src/mocks/handlers.ts`.
4. `OpenApiContractTests` `ExpectedOperations` and the schema assertions cover the new operation.

Generated artifacts are never hand-edited (`Wanted 8`; Constitution API & Contract rules).
