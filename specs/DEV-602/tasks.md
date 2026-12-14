---

description: "Task list for DEV-602 — Explore page on the Library layout"
---

# Tasks: Explore page on the Library layout, replacing the For You section

**Input**: Design documents from `/specs/DEV-602/`

**Prerequisites**: `plan.md`, `spec.md`, `brief.md`, `CONCLUSIONS.md`, `ASSUMPTIONS.md`

**Tests**: Required. The ticket's Done-when names component tests and four e2e moves, so every story below carries its test tasks.

**Organization**: Tasks are grouped by user story. All work happens in `F:/Dev/LamuFlix.worktrees/feature-602-spec` on `feature/602-spec`.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependencies)
- **[Story]**: US1–US4 from `spec.md`
- Exact file paths are given in every task

## Path Conventions

Web app under `web/src/` and `web/e2e/`; product docs under `specs/`.

---

## Phase 1: Setup

**Purpose**: Add the route helper; the ticket-named feature folder is created in T004.

- [X] T002 [P] Add the `/explore` route helper/constant and its parsing in the existing `web/src/features/app-navigation/appNavigation.ts`, with unit coverage in the existing `web/src/features/app-navigation/appNavigation.test.ts`.

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: Contract, moved modules and URL-state parsing. No story work starts until these are done.

**⚠️ CRITICAL**: T003 blocks every task that calls the recommendations endpoint.

- [X] T003 Verify DEV-601 PR #612 is merged, then regenerate `web/src/api/openapi.json` and `web/src/api/types.ts` from the API host, and confirm the generated contract exposes `page`, `pageSize`, `sort`, repeatable `seed` and `decade`, and returns `items`, `page`, `pageSize`, `totalCount`, `facets{seeds,decades}`. If the merged contract materially differs from `plan.md` §Contract Dependency, stop and report to Keel (Patron Q4/Q6) instead of adapting silently.
- [X] T004 [P] Create `web/src/features/explore/` and move `web/src/features/for-you/outsideLibraryUrls.ts` → `web/src/features/explore/outsideLibraryUrls.ts` and `outsideLibraryUrls.test.ts` with it; keep content unchanged and fix import paths.
- [X] T005 Move `web/src/features/for-you/outsideLibraryApi.ts` → `web/src/features/explore/outsideLibraryApi.ts` and `outsideLibraryApi.test.ts` with it; retarget the query to the DEV-601 paged contract (page, pageSize, sort, repeatable seed/decade), drop the batch-based fetch, keep the choice `PUT`/`DELETE` wrappers and error type, and consume generated types only (depends on T003).
- [X] T006 [P] Create `web/src/features/explore/exploreQuery.ts` with the Explore query state (page, sort `match|title|year`, seeds, decades) plus parse/serialise for the URL, returning page 1 / `match` / no filters for invalid values, and resetting page to 1 on sort or filter change; cover it in `exploreQuery.test.ts`. Import `DEFAULT_PAGE` and `DEFAULT_PAGE_SIZE` from `web/src/features/library/filterQuery.ts:53-54`; declare no second page-size literal.

**Checkpoint**: Contract generated, moved modules compile, URL state has a tested seam.

---

## Phase 3: User Story 1 - Reach Explore and see picks laid out like the Library (Priority: P1) 🎯 MVP

**Goal**: `/explore` renders picks with the toolbar count and pagination, reachable from the header and marked current.

**Independent Test**: Render `ExplorePage` in a component test against the merged endpoint; the page renders cards at Library card size, "{N} picks from TMDB", and "Showing x–y of z".

### Tests for User Story 1

- [X] T007 [US1] Test in `web/src/App.test.tsx` that the **Explore** header link sits immediately after **For You**, navigates to `/explore`, and carries `aria-current="page"` there, and that the shell search is not rendered on `/explore` (depends on T028, where the route and header link land).
- [X] T008 [P] [US1] Test in `web/src/features/explore/ExplorePage.test.tsx` that the toolbar reads "{N} picks from TMDB" from `totalCount` and that pagination renders "Showing x–y of z" at 20 per page.

### Implementation for User Story 1

- [X] T009 [US1] Move `web/src/features/for-you/OutsideLibrarySection.css` → `web/src/features/explore/ExplorePage.css` with content unchanged, name kept parallel with the component (Patron Q3).
- [X] T010 [US1] Create `web/src/features/explore/ExploreCard.tsx` from the existing card markup (TMDB page link, poster, title, year, reason, seeds, TMDB attribution), preserving today's DOM and classes; add `ExploreCard.test.tsx` for the card's rendered fields and TMDB link.
- [X] T011 [US1] Create `web/src/features/explore/ExplorePage.tsx` rendering the grid at Library card size from the paged query, plus the loading and error rendering moved unchanged from `OutsideLibrarySection`, and both empty states with the exact `ASSUMPTIONS.md` strings — `No picks yet — like or watch more films in your library, then check back.` when no picks exist at all, and `No picks match these filters — clear a filter to see more.` when a seed or decade is selected — chosen by that active-filter condition. Render the visible `h2` reading `Explore picks` and wrap the results area (toolbar, grid/list, pagination, empty state) in `role="region"` with `aria-labelledby` on that `h2`, so `getByRole('region', { name: 'Explore picks' })` resolves (Patron Q12).
- [X] T012 [US1] Move and split `web/src/features/for-you/OutsideLibrarySection.test.tsx` → `web/src/features/explore/ExplorePage.choices.test.tsx` (repo convention names the subject, and the file covers choices/Undo and card rendering), and state explicitly what each block becomes — this file cannot move unchanged: it imports both `ForYouPage` and `OutsideLibrarySection`, imports the batch-shaped `OutsideLibraryCard`/`OutsideLibraryResponse` from `outsideLibraryApi`, and two of its blocks cover behaviour this ticket removes.
  - **Retained blocks** move, each retargeted to `<ExplorePage />` / `<ExploreCard />` and to the paged fixture shape from the regenerated contract, with each retained behaviour still asserted: `:50` card fields/TMDB link; `:94` nullable metadata + poster fallback; `:121` delivered order (paged); `:167` loading; `:185` request failure; `:248` accessible names + Undo notice; `:297` per-card independent error; `:330` superseded PUT failure; `:363` ten-second window reset/expiry; `:389` last card leaves / refetch empty (drop the retired heading assertion, keep the notice); `:420` Undo restores at old position; `:455` late PUT-success refetch guard; `:486` DELETE refetch reorder; `:520` next refill after Undo; `:563` refetch after PUT fails; `:589` refetch after DELETE fails; `:621` DELETE fails → **Undo failed** announced; `:648` older DELETE settles before newer PUT; `:691` other TMDb IDs independent; `:722` stale PUT ignored after Undo.
  - **The region-name assertion is kept, retargeted to the ruled landmark** (Patron Q12): `getByRole('region', { name: 'Explore picks' })` replaces `Not in your library yet` at lines `:40-41, 60` and in the `region` queries throughout, because T011 renders that `h2` and `role="region"`. The copy itself leaves For You with FR-014.
  - **`ForYouPage with discovery` (line 759) is retired**, not moved: it renders `<ForYouPage />` and its subject is the section this ticket removes. Its coverage is replaced by T025's absence assertions.
  - **`OutsideLibrarySection batch navigation` (line 851, including `:890-1065`) is retired** with the batch mechanism itself (`Show different picks`, `Batch N`, batch responses). Its coverage is replaced by paged-navigation assertions — the `page` parameter in the request, **Previous**/**Next**, and page reset — covered by T015 (page parameter and Previous/Next) and T014 (page reset), with the count text already covered by T008. The retire list is exactly these three items (the batch block, `ForYouPage with discovery`, and `Show different picks`/`Batch N`).
  - The for-you original is deleted in T027, never before this move (depends on T011).

**Checkpoint**: `ExplorePage` renders the grid, toolbar count, both empty states and pagination in component tests; the header link and current marking close with T028.

---

## Phase 4: User Story 2 - Filter, sort, page and restore from the URL (Priority: P2)

**Goal**: The rail, sort, Grid/List and pagination work and the view restores from the URL.

**Independent Test**: Set two seeds, one decade, `Year (newest)` and page 2; copy the URL, open it fresh, and see the same state.

### Tests for User Story 2

- [X] T013 [P] [US2] Test in `web/src/features/explore/ExploreFilterRail.test.tsx` that **Because you liked** and **Decade** render as collapsible checkbox lists with counts from `facets`, collapse and expand, and that ticking two seeds sends both while ticking a decade ANDs across groups.
- [X] T014 [P] [US2] Test in `ExplorePage.test.tsx` each sort (**Best match** → `match`, **Title (A-Z)** → `title`, **Year (newest)** → `year`) and that changing sort or a filter resets the page to 1.
- [X] T015 [P] [US2] Test in `ExplorePage.test.tsx` that page, sort, seeds and decades restore from the URL on load, that **Next** and **Previous** move the `page` parameter and request the next/previous page (replacing the retired batch-navigation coverage), and that an invalid page/sort/filter URL falls back to page 1, `match`, no filters.
- [X] T016 [P] [US2] Test in `ExplorePage.test.tsx` that Grid/List toggles the layout, defaults to Grid, reuses the Library list row fields in List, and that the choice is not written to the URL.

### Implementation for User Story 2

- [X] T017 [US2] Create `web/src/features/explore/ExploreFilterRail.tsx` with the two collapsible groups and counts, driven by `exploreQuery.ts`, mirroring the Library rail's collapse behaviour. Reuse the existing rail classes `lamu-filter-panel`, `lamu-filter-group`, `lamu-filter-legend`, `lamu-filter-options`, `lamu-filter-option`, `lamu-filter-row-count` by importing `web/src/features/library/filterPanel.css` read-only; no edit to `FilterPanel.tsx` or that stylesheet. Explore-only additions go in a new `web/src/features/explore/ExploreFilterRail.css`.
- [X] T018 [US2] Wire the reused `web/src/library/LibraryResultsToolbar.tsx` and `web/src/library/Pagination.tsx` into `ExplorePage.tsx`. The toolbar needs an explicit change: add an optional `sortOptions` prop (label+value) so Explore can pass Best match=`match`, Title (A-Z)=`title`, Year (newest)=`year`, with the default built from `SORT_OPTIONS` keeping Library behaviour unchanged (Patron Q4, `T Where-it-lands`). Drop the "only if needed" hedge for the sort control. `Pagination.tsx` already renders `Showing ${start}–${end} of ${safeTotal}`, so it stays unchanged. Render the List view as `ExploreCard`'s list variant, using the existing `movie-row`, `movie-row-poster`, `movie-row-title`, `movie-row-rating`, `movie-row-status` classes from `web/src/library/library.css` and showing the same fields the grid card shows (title, year, poster, reason) — FR-006. Do not import `MovieListRow`. No library component or stylesheet is edited for the List view.
- [X] T018a [US2] Test in `web/src/library/LibraryView.toolbar.test.tsx` that the Library sort list and labels are unchanged after the shared toolbar gains the `sortOptions` prop. Cite the existing file; do not create a new test file.
- [X] T019 [US2] Connect `exploreQuery.ts` to the router so page, sort, seeds and decades live in the URL, keep Grid/List in local state, and drive the paged request from that state.

**Checkpoint**: US1 and US2 work together; every sort, filter and page is URL-restorable.

---

## Phase 5: User Story 3 - Record a choice on a card and undo it (Priority: P3)

**Goal**: Card choices keep exact parity and can be undone within 10 seconds.

**Independent Test**: Choose each of the three options and confirm the current page refetches without the title; Undo within 10 seconds restores the card.

### Tests for User Story 3

- [X] T020 [P] [US3] Test in `web/src/features/explore/useExploreChoices.test.ts` that **Liked it**, **Watched it** and **Not interested** each send the unchanged choice request and refetch the current page without paging back.
- [X] T021 [P] [US3] Test in `useExploreChoices.test.ts` that Undo within 10 seconds reverses the choice and restores the card, and that Undo after the window does not restore it.
- [X] T022 [P] [US3] Test in `ExplorePage.test.tsx` both empty states: `No picks yet — like or watch more films in your library, then check back.` and `No picks match these filters — clear a filter to see more.`

### Implementation for User Story 3

- [X] T023 [US3] Extract the card-choice logic out of `OutsideLibrarySection` into `web/src/features/explore/useExploreChoices.ts`: the three choices, per-card in-flight state, 10-second Undo notice that restores the card at its index, per-card save and undo errors, and the current-page refetch after a choice.
- [X] T024 [US3] Connect the hook to `ExploreCard.tsx` and `ExplorePage.tsx`, keeping the existing accessible names, notice markup and the unchanged choice request.

**Checkpoint**: All three choices and Undo behave as today, on `/explore`.

---

## Phase 6: User Story 4 - For You no longer carries the outside-library section (Priority: P4)

**Goal**: For You is library-only and the for-you originals are gone; the `/explore` route and header entry land in this phase, per Patron Q10 ordering step 4.

**Independent Test**: Open `/for-you`, confirm no **Not in your library yet** section, no **Show different picks** button, no batch label; confirm no source file in `features/for-you/` re-exports the section. Then open `/explore` and confirm the header link is current there.

### Tests for User Story 4

- [X] T025 [US4] Update `web/src/features/for-you/ForYouPage.test.tsx` to assert the **Not in your library yet** section, the **Show different picks** button and the batch label are absent.

### Implementation for User Story 4

- [X] T026 [US4] Remove the `OutsideLibrarySection` import and render from `web/src/features/for-you/ForYouPage.tsx`, along with any batch-label plumbing that only served the section.
- [X] T027 [US4] Delete the for-you originals in the same PR — `web/src/features/for-you/OutsideLibrarySection.tsx`, `OutsideLibrarySection.css`, `OutsideLibrarySection.test.tsx`, `outsideLibraryApi.ts`, `outsideLibraryApi.test.ts`, `outsideLibraryUrls.ts`, `outsideLibraryUrls.test.ts` — leaving no re-export shim (depends on T004, T005, T010, T012).
- [X] T028 [US4] Add the `/explore` route and the **Explore** header link (immediately after **For you**, `aria-current` on `/explore`) in `web/src/App.tsx`, and hide the shell search on `/explore` exactly as on `/for-you`; this is Patron Q10 ordering step 4 and lands after the For You removal (T025, T026, T027).

**Checkpoint**: For You carries no outside-library surface; Explore is the only one and the header reaches it.

---

## Phase 7: Polish & Cross-Cutting Concerns

- [X] T029 [P] Move exactly the four e2e specs to `/explore` — `web/e2e/dev588-outside-library-choice.e2e.ts`, `web/e2e/dev589-marked-title-seed.e2e.ts`, `web/e2e/zz-dev561-outside-library.e2e.ts`, `web/e2e/zz-dev571-outside-library.e2e.ts` — no other e2e spec changed, with these per-spec rulings:
  - Every `{ batch, cards }` fixture becomes the paged response shape from the regenerated DEV-601 contract (`items`, `page`, `pageSize`, `totalCount`, `facets{seeds,decades}`), including the empty response in `zz-dev561-outside-library.e2e.ts` (line ~121).
  - `zz-dev571-outside-library.e2e.ts` — the `SMOKE-001 (DEV-590) Show different picks ...` case (lines 223–258) is **rewritten as a paged-navigation case**, not retired: the fixture reads the `page` parameter instead of `batch`, and the assertions become page-1 → **Next** → page 2 → **Previous** → page 1 with the expected titles per page and `Showing x–y of z`; the `Show different picks` and `Batch N` assertions are removed with the batch mechanism. `zz-dev561-outside-library.e2e.ts` — `SMOKE-001` (lines 52–111) retargets its section queries at `:74` and its section `h2` assertion at `:79` to the `Explore picks` region from the `sectionName` ruling below, and drops the `h1 'For You'` assertion at `:81` (`/explore` has no For You heading); its card, TMDB-link and credit assertions stay, navigated to `/explore`. `SMOKE-002` (line 128, `.for-you-row .movie-card-title`) asserts instead that the paged empty response renders `No picks yet — like or watch more films in your library, then check back.`, that the toolbar and pagination summary render, and that no library-grid assertion remains (`/explore` has no library grid); the `h1 'For You'` assertion at `:127` is removed, because `/explore` renders no For You heading and no library grid. `dev588` and `dev589` keep their choice and seed assertions, navigated to `/explore`.
  - Every `sectionName` changes to `'Explore picks'` — `dev588` (lines 27, 57, 86, 115), `dev589` (40, 65), `zz-dev561` (74, 131) and `zz-dev571` (34, 57, 64, 216, 242) — matching the `role="region"` landmark and visible `h2` that T011 renders (Patron Q12). No other e2e spec changes.
- [X] T030 [P] Update `specs/PRODUCT.md` line 16 to the Patron Q9 wording: For You and Related remain library-only; Explore is the separate discovery-only surface for titles not in the library (ranked locally from TMDb recommendation links contributed by liked or watched library movies), one local choice per title — Liked it, Watched it, or Not interested — with no Play, library details, requests or Wanted-list behaviour; keep the ADR 0049 (amended by ADR 0057) citation.
- [X] T031 Capture before and after screenshots of For You and Explore at desktop and phone width and attach them to the PR (ticket Done-when).
- [X] T032 Run the web gates for `web/` (`./scripts/run-web-gates.ps1`: unit/component tests, typecheck/lint, e2e) and fix anything they report.
- [X] T033 Run the .NET gates and record their real verdicts: `./scripts/run-roslyn-analyzers.ps1`, `./scripts/run-cyclomatic-complexity.ps1`, `./scripts/run-jetbrains-inspectcode.ps1`, `pwsh -NoProfile -File ./scripts/run-mutation.ps1`. Expect `SKIPPED (scope-empty)` because no `.cs` file changes; report exactly that and never as PASS. If any `.cs` file is touched, these must run and pass instead.
- [ ] T034 File the three axis reports (Sentry, Ledger, Compass) for the DEV-602 PR and adjudicate them per the brief's closing bar (d): close every in-scope finding at any severity with evidence (test, gate output, or diff citation) or an explicit Patron-allowed disposition recorded in `CONCLUSIONS.md` by Keel, so SC-008 holds. List each finding with its disposition in the PR body.

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)**: no dependencies.
- **Foundational (Phase 2)**: T003 gates T005 and every later task that calls the endpoint; T004/T006 are parallel after T002.
- **US1 (Phase 3)**: after Phase 2. T012 needs T011. T007 also needs T028 (the route and header link land in Phase 6).
- **US2 (Phase 4)**: after T011 (page exists) and T006 (URL state); T018a needs T018.
- **US3 (Phase 5)**: after T011 (card exists); T023 must fully replace, not copy, the section logic.
- **US4 (Phase 6)**: after T004, T005, T010 and T012, so no moved file is deleted before it lands; the binding order inside the phase is T025, T026, T027, then T028.
- **Polish (Phase 7)**: after all stories; T033 last of the gate tasks, T034 closes the ticket.

### Patron Q10 ordering (binding)

1. T003 — DEV-601 merged + generated contract check
2. Phase 2 moves + Phase 3 explore feature and choices hook (T004–T024)
3. Phase 6 For You removal (T025, T026, T027)
4. T028 app route/nav — Phase 6, after T027
5. T007 header-link test and T029 e2e moves
6. T030 `specs/PRODUCT.md` line 16
7. T031 screenshots + T032 web gates + T033 .NET gate verdicts + T034 axis reports

### Parallel Opportunities

- T002, T004, T006 can run together after the setup phase opens.
- All US1–US3 test tasks marked `[P]` can run in parallel once their target file exists.
- T029 and T030 are independent of each other and of the story order.

---

## Implementation Strategy

### MVP First

1. Phase 1 + Phase 2 (T002–T006).
2. Phase 3 (T007–T012): `ExplorePage` renders picks, both empty states and pagination.
3. **STOP and VALIDATE**: run the US1 component tests; the header-link test in T007 completes once T028 lands.

### Incremental Delivery

US1 → US2 → US3 → US4, each validated at its checkpoint, then Phase 7 gates and evidence. Two remediation rounds, up to two fix commits each, are the cap; after that the ticket is blocked with remaining findings on the PR (Patron Q11).

## Notes

- Commit format: `DEV-602 - {subject}`. Do not commit from this drafting step.
- No explanatory code comments beyond the three exemptions in `AGENTS.md`.
- Any file outside the ticket-named set needs a fresh Patron ruling before it is touched.

## Remediation Phase R1 (round 1)

- [x] R1.1 [Low/risk, findings-DEV-602-Sentry F2] Handle malformed absolute URL in `exploreQuery.ts` `toSearchParams` so parsing returns defaults; cover malformed and valid absolute strings in `exploreQuery.test.ts`.
- [x] R1.2 [Low/standards, findings-DEV-602-Ledger F1] Delete explanatory comments from `ExplorePage.css` and `ExploreFilterRail.css`.
- [x] R1.3 [Low/standards, findings-DEV-602-Ledger F2] Use bare `// act` / `// assert` headers on the two changed lines in `web/e2e/zz-dev561-outside-library.e2e.ts`.
- [x] R1.4 Run `scripts/run-web-gates.ps1` and commit round 1 fixes.
