# Implementation Plan: Explore page on the Library layout, replacing the For You section

**Branch**: `feature/602-spec` | **Date**: 2026-12-12 | **Spec**: [spec.md](./spec.md)

**Input**: Feature specification from `/specs/DEV-602/spec.md`, decisions from `brief.md` / `CONCLUSIONS.md` / `ASSUMPTIONS.md`, facts from `recon-DEV-602`.

## Summary

Move, do not duplicate, the outside-library discovery UI out of For You into a new ticket-named `web/src/features/explore/` feature that behaves like the Library: a collapsible filter rail (**Because you liked**, **Decade**) with counts, the shared `LibraryResultsToolbar` and `Pagination`, a card grid at Library card size, and Grid/List view. Page, sort and filters live in the URL; Grid/List is local. Card choices — TMDB link, **Liked it** / **Watched it** / **Not interested**, 10-second Undo, TMDB attribution — keep exact parity, with the logic extracted from `OutsideLibrarySection` into an Explore choices hook. For You loses the section entirely. `/explore` is added to `App.tsx` with a header link after **For you**, marked current and hiding the shell search as `/for-you` does. The page consumes only the DEV-601 paged contract, through the regenerated `openapi.json` → `types.ts`. `specs/PRODUCT.md` line 16 is rewritten to the Patron Q9 intent, keeping the ADR citations.

## Technical Context

**Language/Version**: TypeScript 5.x on React 19, Vite build (`web/`). No .NET change.

**Primary Dependencies**: Existing only — React, `@tanstack/react-query`, the generated API client (`web/src/api/client`, `web/src/api/types`), existing `LibraryResultsToolbar`, `Pagination`, `TmdbAttribution` and library CSS. No new npm or NuGet dependency.

**Storage**: None in DEV-602. The paged endpoint and any schema belong to DEV-601.

**Testing**: Vitest + React Testing Library component tests under the moved feature, plus the four named Playwright e2e specs (`web/e2e/*.e2e.ts`) moved to `/explore`.

**Target Platform**: Browser SPA served by the existing web container.

**Project Type**: Web frontend feature inside an existing .NET + Vite repository.

**Performance Goals**: No new requirement. One paged request per page/sort/filter change, plus one refetch of the current page after a choice.

**Constraints**: Contract chain is mandatory — C# DTO → `web/src/api/openapi.json` → `web/src/api/types.ts`; no hand-rolled request or response types. Web gates green; .NET analyzer/complexity/mutation reported `SKIPPED (scope-empty)`, never PASS.

**Scale/Scope**: One new feature folder, one removed section, one route + nav entry, one product-spec line, four moved e2e specs, moved unit tests. **~29 added or modified paths**: 17 under `web/src/features/explore/` (including the new `ExploreFilterRail.css`), `App.tsx`, `App.test.tsx`, `appNavigation.ts` and its test, `ForYouPage.tsx` and its test, the four e2e specs, `specs/PRODUCT.md`, plus `LibraryResultsToolbar.tsx`. **7 deleted for-you originals**.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

- **I. Ports and Adapters / feature organisation**: `web/src/features/explore/` is a ticket-named frontend feature folder (Patron Q7). No backend project, layer, repository/mediator/service wrapper or state library is introduced. PASS.
- **III. Typed query model / V. validated inputs**: the explore rail and sort are a typed query state parsed from the URL with an explicit fallback for invalid values (FR-008). No dynamic property access. PASS.
- **IX. Test pyramid**: component tests use the repo's existing Vitest + RTL conventions; e2e stays Playwright. No second assertion or mocking library. The retained `OutsideLibrarySection.test.tsx` assertions move into `ExplorePage.choices.test.tsx`; the two blocks that assert behaviour this ticket removes (`ForYouPage with discovery`, `OutsideLibrarySection batch navigation`) are retired with named replacement coverage — T025's For You absence assertions and the paged-navigation assertions in T014/T015 — so no coverage of retained behaviour is dropped (FR-015). PASS.
- **Pull Request Quality Gates**: no new endpoint, DTO, status code, filter, port, `Movie` transition, options record, secret or `DateTime` call. OpenAPI drift is not affected because the document is regenerated from the merged DEV-601 contract, not edited by hand. PASS.
- **Static-Analysis Gates**: no `.cs` file is expected in the diff, so Roslyn/complexity/InspectCode/mutation report `SKIPPED (scope-empty)`. If a `.cs` file is touched, all three must run and pass. PASS with the scope qualifier.
- **API and Contract Rules**: types come from generation only (FR-016). PASS.
- **Documentation Rules**: `specs/PRODUCT.md` line 16 is updated per Patron Q9; no ADR is written or amended by DEV-602 (ADRs belong to Keel). PASS.

No violation requires Complexity Tracking.

## Project Structure

### Documentation (this feature)

```text
specs/DEV-602/
├── spec.md              # this feature's specification
├── plan.md              # this file
├── tasks.md             # task list (/speckit-tasks output)
├── brief.md             # Patron brief (read-only input)
├── CONCLUSIONS.md       # Patron rulings (read-only input)
└── ASSUMPTIONS.md       # [assumed] taste rulings (read-only input)
```

### Source Code (repository root)

```text
web/src/
├── App.tsx                                        # /explore route, header link after For you, shell search hidden
├── App.test.tsx                                   # Explore header link, ordering and shell-search assertions
├── features/
│   ├── app-navigation/
│   │   └── appNavigation.ts                        # /explore route helper/constant + test
│   ├── explore/                                    # NEW ticket-named feature
│   │   ├── ExplorePage.tsx
│   │   ├── ExplorePage.test.tsx
│   │   ├── ExplorePage.choices.test.tsx            # retained blocks moved and retargeted; 2 obsolete blocks retired with named replacement coverage
│   │   ├── ExplorePage.css                         # moved section CSS (name parallel to the component)
│   │   ├── ExploreFilterRail.tsx
│   │   ├── ExploreFilterRail.test.tsx
│   │   ├── ExploreFilterRail.css                   # Explore-only rail additions; library classes imported read-only
│   │   ├── ExploreCard.tsx                         # grid card; also renders the List variant reusing the movie-row* classes and the same fields (FR-006)
│   │   ├── ExploreCard.test.tsx
│   │   ├── useExploreChoices.ts                    # card-choice logic moved out of OutsideLibrarySection
│   │   ├── useExploreChoices.test.ts
│   │   ├── exploreQuery.ts                         # URL parse/serialise: page, sort, seed, decade
│   │   ├── exploreQuery.test.ts
│   │   ├── outsideLibraryApi.ts                    # moved, retargeted to the paged DEV-601 contract
│   │   ├── outsideLibraryApi.test.ts
│   │   ├── outsideLibraryUrls.ts                   # moved unchanged
│   │   └── outsideLibraryUrls.test.ts
│   ├── for-you/
│   │   ├── ForYouPage.tsx                          # section removed
│   │   ├── ForYouPage.test.tsx                     # asserts the section is absent
│   │   └── (OutsideLibrarySection.tsx/.css/.test.tsx, outsideLibraryApi*, outsideLibraryUrls* deleted)
│   └── library/                                    # filter components only, untouched by DEV-602
├── library/                                        # reused controls and grid/list CSS
│   ├── LibraryResultsToolbar.tsx                   # reused; add an optional sortOptions prop (label+value) so Explore can pass Best match=match, Title (A-Z)=title, Year (newest)=year; the default built from SORT_OPTIONS keeps Library behaviour unchanged
│   ├── Pagination.tsx                              # reused unchanged; already renders Showing ${start}–${end} of ${safeTotal}
│   └── library.css                                 # existing grid/list CSS reused
└── api/
    ├── openapi.json                                # regenerated from merged DEV-601
    └── types.ts                                    # regenerated

web/e2e/
├── dev588-outside-library-choice.e2e.ts            # moved to /explore
├── dev589-marked-title-seed.e2e.ts                 # moved to /explore
├── zz-dev561-outside-library.e2e.ts                # moved to /explore
└── zz-dev571-outside-library.e2e.ts                # moved to /explore

specs/PRODUCT.md                                    # line 16 wording (Patron Q9)
```

**Structure Decision**: Web-only change. The Explore feature folder is the single new directory; everything else is an edit, a move, or a deletion inside ticket-named paths (`T Where-it-lands`). No new top-level folder, no backend project.

List view reuses the Library list-row presentation (fields and `movie-row*` classes from `web/src/library/library.css`), not the `MovieListRow` component, which takes `MovieCardProps` and renders library feedback/Play affordances that are out of scope for Explore.

## Contract Dependency (DEV-601 only)

`DEV-602` consumes exactly one contract, owned by DEV-601 PR #612:

```text
GET /api/recommendations/not-in-library
    ?page&pageSize&sort=match|title|year&seed&decade   (seed and decade repeatable)
  -> items[{tmdbId,title,releaseYear,posterPath,reason,seeds[{key,title}]}],
     page, pageSize, totalCount, facets{seeds,decades}
```

plus the unchanged choice `PUT`/`DELETE`. It is consumed only through regenerated `web/src/api/openapi.json` → `web/src/api/types.ts`.

- **Repeated `seed`/`decade` is an explicit DEV-601 dependency requirement** recorded per Patron Q4. If the merged contract does not accept repeats, DEV-602 follows the merged contract only, Keel re-checks the Q4 mapping, and a material mismatch returns to Patron before implementation.
- `DEV-600` PR #611 is not a dependency; its rows feed is untouched.

## Sequencing (Patron Q10 — a dependency constraint, not a suggestion)

1. DEV-601 #612 merged; `openapi.json` and `types.ts` regenerated and checked.
2. Explore feature folder + choices hook move (moved api/urls/CSS and their tests).
3. For You removal.
4. `App.tsx` route and header nav, `appNavigation.ts` helper.
5. Unit test moves and the four e2e moves.
6. `specs/PRODUCT.md` line 16.
7. Screenshots (desktop + phone, before and after) and web gates.

## Complexity Tracking

No Constitution Check violation; table intentionally empty.
