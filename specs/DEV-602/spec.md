# Feature Specification: Explore page on the Library layout, replacing the For You section

**Feature Branch**: `feature/602-spec`

**Created**: 2026-12-12

**Status**: Draft

**Input**: `specs/DEV-602/brief.md` (Patron rulings Q1–Q11), ticket DEV-602, `recon-DEV-602`

## What the User Will See *(mandatory)*

- **Where**: A new `/explore` page, reached from an **Explore** link in the header placed immediately after **For You**.
- **What the user sees or does**: A Library-shaped discovery page: a collapsible filter rail (**Because you liked** and **Decade**, checkbox lists with counts), a toolbar reading "{N} picks from TMDB" with Sort by **Best match** / **Title (A-Z)** / **Year (newest)** and a Grid/List toggle, a card grid at Library card size, and pagination at 20 a page with "Showing x–y of z". Each card keeps today's behaviour: a TMDB page link, **Liked it** / **Watched it** / **Not interested**, and a 10-second **Undo**. Page, sort and filters are reflected in the URL and restored from it.
- **What it needs to show up**: The paged, filtered `GET /api/recommendations/not-in-library` endpoint from DEV-601 (merged and its contract regenerated into `web/src/api/openapi.json` → `web/src/api/types.ts`), plus at least one liked or watched library movie that has TMDb recommendation links.

While on `/explore`, the shell search is hidden, exactly as it is on `/for-you`.

For You no longer shows the **Not in your library yet** section, its **Show different picks** button, or its batch label.

### Smoke Test *(mandatory when something is visible)*

- **SMOKE-001**: **Given** a library with at least one liked movie, **When** the user clicks **Explore** in the header, **Then** `/explore` renders the picks grid with the "{N} picks from TMDB" toolbar and the header link is marked current.
- **SMOKE-002**: **Given** the `/explore` page is showing, **When** the user ticks one **Because you liked** checkbox and one **Decade** checkbox, chooses **Year (newest)**, and turns to page 2, **Then** the shown picks match both filters and the URL carries page, sort, seed and decade, and a reload restores the same view.
- **SMOKE-003**: **Given** a pick card on `/explore`, **When** the user clicks **Watched it**, **Then** the card leaves the page, an Undo notice appears, and clicking **Undo** within 10 seconds restores the card in place.
- **SMOKE-004**: **Given** the For You page, **When** the user scrolls to the end, **Then** no **Not in your library yet** section and no **Show different picks** button appear.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Reach Explore and see picks laid out like the Library (Priority: P1)

A user opens the header, clicks **Explore**, and lands on a page that looks and behaves like the Library grid: TMDB picks from outside their library, at Library card size, with pagination.

**Why this priority**: Without the route and the page there is no feature; the rest of the work refines this surface.

**Independent Test**: Load `/explore` with the DEV-601 endpoint available; the page renders a picks grid, the toolbar count, and pagination, and the header link is current.

**Acceptance Scenarios**:

1. **Given** any page, **When** the user clicks the **Explore** header link, **Then** the app navigates to `/explore`.
2. **Given** the user is on `/explore`, **Then** the **Explore** header link carries `aria-current="page"` and the shell search is not rendered.
3. **Given** `/explore` has loaded picks, **Then** cards render at Library card size and the toolbar reads "{N} picks from TMDB" using the response total count.
4. **Given** `/explore` has loaded picks, **Then** pagination shows 20 cards a page and reads "Showing x–y of z".
5. **Given** `/explore`, **Then** a visible `h2` reading **Explore picks** labels the results area, which is `role="region"` labelled by it.

---

### User Story 2 - Filter, sort, page and restore from the URL (Priority: P2)

A user narrows the picks with the rail, changes the sort, and pages through results; the URL holds that view and reloading restores it. Grid or List is a local view choice.

**Why this priority**: This is what turns a list into a Library-like discovery surface; it depends on US1 rendering.

**Independent Test**: Set filters, sort and page on `/explore`, copy the URL, open it fresh, and confirm the same filter, sort and page state is shown.

**Acceptance Scenarios**:

1. **Given** the rail is shown, **Then** it has a **Because you liked** group and a **Decade** group, each a collapsible checkbox list with counts, collapsible like the Library rail.
2. **Given** the user ticks two seeds in **Because you liked** and one decade, **Then** the request carries both seeds and the decade (multi-select within a group is OR, across groups is AND) and the URL repeats `seed` and `decade` parameters.
3. **Given** the user picks **Title (A-Z)** or **Year (newest)**, **Then** the request sends `sort=title` or `sort=year`; the default is **Best match** sending `sort=match`.
4. **Given** the user switches Grid/List, **Then** the layout changes and List shows the same fields in the Library list-row presentation; the choice is not written to the URL.
5. **Given** a sort or filter change, **Then** the page resets to 1; the URL keeps page, sort and filters.
6. **Given** a URL with an invalid page, sort or filter value, **Then** the page falls back to page 1, sort **Best match**, and no filters.

---

### User Story 3 - Record a choice on a card and undo it (Priority: P3)

A user acknowledges a pick with **Liked it**, **Watched it** or **Not interested**, and can reverse it within 10 seconds.

**Why this priority**: The choices are today's behaviour being preserved; they are worthless without the page, but they are the interaction the ticket moves.

**Independent Test**: On `/explore`, click each of the three choice controls and confirm the current page refetches without the title; click **Undo** within 10 seconds and confirm the card returns.

**Acceptance Scenarios**:

1. **Given** a pick card, **Then** it shows the TMDB page link, the three choice controls and the TMDB attribution exactly as today.
2. **Given** the user clicks **Liked it**, **Watched it** or **Not interested**, **Then** the choice is sent with the unchanged choice request and the current page is refetched (no automatic page-back).
3. **Given** a choice was just made, **Then** an Undo notice appears for 10 seconds; clicking it reverses the choice and restores the card.
4. **Given** the request failed, **Then** the existing error rendering is shown unchanged.

---

### User Story 4 - For You no longer carries the outside-library section (Priority: P4)

For You is a library-only surface; the outside-library discovery lives on Explore only.

**Why this priority**: It closes the ticket's move; it is independent of Explore rendering but must ship in the same PR.

**Independent Test**: Open `/for-you`, scroll to the end, and confirm no **Not in your library yet** heading, no **Show different picks** button and no batch label.

**Acceptance Scenarios**:

1. **Given** the For You page, **Then** no **Not in your library yet** section is rendered.
2. **Given** the For You page, **Then** no **Show different picks** button and no batch label are rendered.
3. **Given** the source tree, **Then** no `OutsideLibrarySection` import or render remains in the For You feature, and no re-export shim remains in `web/src/features/for-you/`.

---

### Edge Cases

- **No titles at all**: the page shows `No picks yet — like or watch more films in your library, then check back.`
- **No titles for the chosen filters**: the page shows `No picks match these filters — clear a filter to see more.`
- **Undo after the 10-second window**: the card is not restored; the choice stands.
- **Choice saved but refetch fails**: the existing error rendering is used; the page does not silently drop the card.
- **Page past the end of the results**: the reused `Pagination` past-end handling applies.
- **Merged DEV-601 contract differs** from the contract this spec assumes (params, repeated `seed`/`decade`, response, facets): DEV-602 follows the merged generated contract only; Keel re-checks the filter/sort mapping, and a material mismatch returns to Patron before implementation.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: The app MUST serve `/explore` and expose an **Explore** header link placed immediately after **For You**, marked `aria-current="page"` on `/explore`.
- **FR-002**: The shell search MUST be hidden on `/explore`, as it is on `/for-you`.
- **FR-003**: `/explore` MUST render a filter rail with a collapsible **Because you liked** group and a collapsible **Decade** group, each a checkbox list with counts.
- **FR-004**: The rail MUST support multi-select within a group (OR) and AND across groups, sending repeated `seed` and `decade` query parameters.
- **FR-005**: The page MUST render a toolbar reading "{N} picks from TMDB" from the response total count, with Sort by **Best match** (`match`, default), **Title (A-Z)** (`title`) and **Year (newest)** (`year`), and a Grid/List toggle defaulting to Grid.
- **FR-006**: List view MUST reuse the Library list-row presentation — the same fields, using the existing `movie-row*` classes — without importing the library's `MovieListRow` component.
- **FR-007**: The page MUST render cards at Library card size and paginate at 20 a page with "Showing x–y of z" via the shared `Pagination`.
- **FR-008**: Page, sort and filters MUST live in the URL and restore the view; a sort or filter change MUST reset the page to 1; invalid URL values MUST fall back to page 1, sort `match` and no filters.
- **FR-009**: Grid/List view state MUST be local component state and MUST NOT be written to the URL.
- **FR-010**: Each card MUST keep the TMDB page link, **Liked it** / **Watched it** / **Not interested**, the 10-second Undo that restores the card, and the TMDB attribution, with the choice request unchanged.
- **FR-011**: After a choice, the page MUST refetch the current page; it MUST NOT page back automatically.
- **FR-012**: The card-choice behaviour MUST be extracted from `OutsideLibrarySection` into an Explore choices hook.
- **FR-013**: The page MUST show the two distinct empty states with the copy fixed in `ASSUMPTIONS.md`.
- **FR-014**: The For You page MUST NOT render the outside-library section, the **Show different picks** button or the batch label, and MUST NOT import `OutsideLibrarySection`; no re-export shim MAY remain in `web/src/features/for-you/`.
- **FR-015**: `outsideLibraryApi.ts`, `outsideLibraryUrls.ts`, the section CSS and their tests MUST be moved into `web/src/features/explore/` and the For You originals deleted in the same PR; existing loading and error rendering MUST move unchanged.
- **FR-016**: DEV-602 MUST consume the DEV-601 endpoint only through the regenerated `web/src/api/openapi.json` → `web/src/api/types.ts`; it MUST NOT hand-roll request or response types.
- **FR-017**: The four named e2e specs (`dev588-outside-library-choice`, `dev589-marked-title-seed`, `zz-dev561-outside-library`, `zz-dev571-outside-library`) MUST run against `/explore` with navigation, request fixtures and assertions adapted to the paged DEV-601 contract; no other e2e spec changes, and no case is deleted without the replacement named in T029.
- **FR-018**: `specs/PRODUCT.md` line 16 MUST state that For You and Related remain library-only recommendation surfaces, and Explore is the separate discovery-only surface for titles not in the library (ranked locally from TMDb recommendation links contributed by liked or watched library movies), where a user may record one local choice per title — Liked it, Watched it, or Not interested — with no Play, library details, requests or Wanted-list behaviour, keeping the ADR 0049 (amended by ADR 0057) citation.

**DEV-601 dependency requirement (recorded per Patron Q4)**: the merged `GET /api/recommendations/not-in-library` MUST accept repeated `seed` and `decade` query parameters so multi-select within a group reaches the server, and MUST return `items`, `page`, `pageSize`, `totalCount` and `facets{seeds, decades}`. If it does not, the edge-cases rule above applies.

### Key Entities

- **Explore pick**: a title offered outside the library — `tmdbId`, `title`, `releaseYear`, `posterPath`, `reason`, `seeds[]` (contributing liked or watched seed titles).
- **Explore facets**: the rail's option sources — `seeds` and `decades` with their counts, as delivered by the merged generated contract.
- **Explore query state**: page, sort (`match` | `title` | `year`), selected seeds, selected decades, plus local Grid/List view state that is not in the URL.
- **Title choice**: one of `liked`, `watched`, `notInterested`, recorded per title through the unchanged choice request.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Component tests cover the rail filters and their counts, each of the three sorts, Grid/List, paging with "Showing x–y of z", and URL restore of page, sort and filters.
- **SC-002**: Component tests show **Liked it**, **Watched it** and **Not interested** each refetch the current page, and Undo within 10 seconds restores the card.
- **SC-003**: Both empty states are covered by their own text.
- **SC-004**: A component test shows the **Explore** header link reaches `/explore` and is marked current there, and a test shows For You renders no **Not in your library yet** section.
- **SC-005**: The four moved e2e specs pass against `/explore`; no other e2e spec changes.
- **SC-006**: Web gates are green (unit/component tests, typecheck/lint, e2e); .NET analyzer, complexity and mutation gates report `SKIPPED (scope-empty)` because no `.cs` file changed, and are never reported as PASS.
- **SC-007**: Before and after screenshots at desktop and phone width are attached to the PR.
- **SC-008**: No open in-scope finding at any severity remains, or each carries an explicit Patron-allowed disposition recorded in `CONCLUSIONS.md`.

## Assumptions

- Grid/List view state is local component state, not URL state. Recorded in `ASSUMPTIONS.md` from Patron Q4.
- Empty-state copy is the two strings fixed in `ASSUMPTIONS.md` from Patron Q5.
- The card-choice logic moves rather than duplicating; the For You originals are deleted in the same PR with no shim.
- DEV-601 PR #612 is the sole contract dependency and is merged before any task that calls the endpoint; DEV-600 PR #611 is not waited on and its rows feed is not touched.
- The CSS file moves with the component; content is not redesigned, and its name stays parallel with the moved component as ruled in Patron Q3.
- No `.cs` file is expected to change, so the .NET gates are scope-empty for this ticket.
