# DEV-603 Phase 2 grill — Keel's 12 questions (round 1)

Sources: ticket `DEV-603` text (YouTrack via `scripts/get-task.ps1`), `specs/PRODUCT.md`, `lamuflix-team-charter`, `recon-DEV-603`, the frozen rows contract `specs/DEV-600/contracts/recommendation-rows.md` (origin/feature/600-spec, PR 611), `specs/DEV-602/spec.md` (PR 613), and the current worktree at HEAD `424e225f`.
Ticket tags recorded: `size:L`, no `ui` tag. Parent DEV-490.

---

## Q1 of 12 — Decision record, closing bar, round cap, frozen scope

**Recommendation:** record rulings in `specs/DEV-603/CONCLUSIONS.md`, taste in `specs/DEV-603/ASSUMPTIONS.md` (`.specify/feature.json` pins `specs/DEV-603`). Closing bar: grill closes at Q12 with zero unresolved structural checkboxes; review capped at two rounds; remediation at two fix commits per round; a third fix commit in one round blocks and new third-round findings go to owner review on the PR. Frozen scope: render the composed `GET /api/recommendations/rows` feed in `ForYouPage` — one fetch, local reveal (8 then 6 at a 600 px sentinel margin), row titles formatted in the web, watched badge and one evidence line on cards, keep DEV-538 empty texts, remove `groupForYou`, Load more, Replace, `fetchForYouSlice` and `useForYou`. Out: row composition (DEV-600), the Explore page (DEV-602), removing `/api/recommendations/for-you`, Library watched/liked filters.

**Basis:** charter §2.3 and `specs/PRODUCT.md` §3/§4/§5; ticket *Wanted 1–7* and *Out of scope*.

**Question:** confirm the record path, this closing bar and round cap, and that the frozen scope is exactly the ticket's, with no addition or drop.

---

## Q2 of 12 — Charter §2.3 items 1–6 for this delivery

**Recommendation:**
- Item 1 (dependencies): **CLOSED, zero changes.** TanStack Query is already a chosen dependency and the ticket names it; no new npm package, no swap.
- Item 2 (project/folder/layer/state library): **CLOSED, zero changes.** No new top-level folder; the work stays inside `web/src/features/for-you/`, `web/src/library/`, `web/src/ui/`.
- Item 3 (schema): **CLOSED, zero changes.** No backend, no migration.
- Item 4 (API shape): **CLOSED as consumer-only.** This ticket adds no route, field or status code; it consumes the DEV-600 contract verbatim through generated `web/src/api/types.ts`. Any hand-rolled DTO in web code is a defect (charter Contract chain).
- Item 5 (`Features:LocalPlay`, secrets, `Process.Start`): **CLOSED, zero changes.** `MovieCard` actions are unchanged.
- Item 6 (file scope): **AUTHORIZED envelope** = the ticket *Where it lands* table — `web/src/features/for-you/ForYouPage.tsx`, `ForYouPage.css`, `ForYouPage.test.tsx`, `forYouApi.ts`, `forYouApi.test.ts`, deletion of `forYouGrouping.ts` (+ its tests/imports), `web/src/library/MovieCard.tsx` and its tests, `web/src/ui/MovieCarousel.tsx`, `MovieCarousel.css` and their tests, `web/e2e/for-you-review.e2e.ts`. Everything else is out of scope unless a gate forces it. Specifically **not** touched: `web/src/App.tsx`, `web/src/index.css` (the `--library-grid-min` values the ticket cites already exist at `index.css:83` = 10.5rem and `:691` = 9rem under `47.9375rem`), `web/src/library/library.css`, `web/src/mocks/handlers.ts`, `OutsideLibrarySection.*` (DEV-602 owns its removal).

**Question:** rule each item, and confirm the item 6 envelope — in particular that deleting `forYouGrouping.ts` is authorized by *Wanted 7* even though the *Where it lands* row reads "Removed", and that no CSS/index file outside the ticket's table may be edited.

---

## Q3 of 12 — Real contract dependency on PR 611 (DEV-600, rows endpoint)

**Facts:** PR 611 is open, unmerged, spec-only. Its contract note `specs/DEV-600/contracts/recommendation-rows.md` freezes `GET /api/recommendations/rows`: no parameters, `200 OK`, `{ hasSeeds, rows[] }`, row = `{ key, kind (12 camelCase strings), rewatch, subject|null, seeAll|null, items[] }`, item = `{ movie: MovieSummaryResponse, evidence: string|null }`. `web/src/api/types.ts` gains the `GetRecommendationRows` schema only when DEV-600's build lands and regenerates OpenAPI.

**Recommendation:** freeze DEV-603's consumer side against that contract note, and make the build ordering explicit: the DEV-603 spec proceeds now; its *implement* starts only after DEV-600's build PR merges and `web/src/api/{openapi.json,types.ts}` are regenerated on `main`. DEV-603 never hand-writes the row types and never mocks a shape of its own. If DEV-600's frozen wire shape changes before it merges, DEV-603's plan is re-checked at pickup (Phase B drift check).

**Question:** confirm the consumer freeze and that a changed DEV-600 contract is a pickup drift check, not a `blocked: structural`.

---

## Q4 of 12 — Dependencies on PR 612 (DEV-601) and 613 (DEV-602)

**Facts:** the end marker links to Explore; `/explore` exists only once DEV-602 lands (`web/src/App.tsx` route + nav). DEV-602 also removes `OutsideLibrarySection` from `ForYouPage.tsx`, so both tickets edit that file. PR 612/613 are open, unmerged.

**Recommendation:** the end marker renders a plain link to `/explore` unconditionally (*Wanted 2*), with no feature flag and no 404 fallback; DEV-602 merges before DEV-603's build so the target exists. DEV-603 does not remove `OutsideLibrarySection` — that is DEV-602's *Wanted 5* — and if DEV-602 has not merged at DEV-603 pickup, the DEV-603 branch rebases on the merged DEV-602 and re-runs the drift check. The two tickets touch the same file, so their builds are serialised, not parallel.

**Question:** confirm the hard link with no fallback, this ordering, and that leaving `OutsideLibrarySection` in place is correct rather than a gap.

---

## Q5 of 12 — Reveal mechanics

**Recommendation:**
- One constants module in the feature folder, `web/src/features/for-you/forYouReveal.ts` (the ticket's *Open points* default "yes"), exporting `INITIAL_ROW_COUNT = 8`, `REVEAL_STEP = 6`, `SENTINEL_MARGIN_PX = 600`, `SCROLL_THROTTLE_MS = 200`. Tests import the constants, never literals.
- Visible count is page state `min(rows.length, INITIAL + step * reveals)`; a reveal is idempotent while in flight, and the observer re-arms after each reveal while `visibleCount < rows.length`.
- A sentinel element sits after the last visible row with `rootMargin: '0px 0px 600px 0px'`; the throttled scroll listener is a fallback that compares the sentinel's `getBoundingClientRect().top` against `window.innerHeight + 600`. Both paths call the same reveal function.
- A skeleton row (`aria-hidden`, no heading text) renders below the last visible row while `visibleCount < rows.length`; none render when the feed is exhausted.
- Under 8 rows: show all of them, no skeleton, end marker immediately. Reduced motion changes nothing (no animation is added).
- The reveal is local state, never a refetch: the query has no `refetchOnWindowFocus`, and `staleTime` is `Infinity` for the visit.

**Question:** ratify these numbers, the constants file name, the skeleton/end-marker rules and the no-refetch policy; name any taste item to log `[assumed]`.

---

## Q6 of 12 — Shared `MovieCarousel` and row geometry

**Facts:** `web/src/ui/MovieCarousel.tsx` renders `<section aria-label>` around a control bar and a focusable `role="group"` viewport, and today **disables** (not hides) the arrows at each end (`:131-146`). It is also used on the details page. Its items are `flex: 0 0 auto` with no width, so the width comes from the child card (`MovieCarousel.css:32-35`).

**Recommendation:**
- Add one optional prop, `variant?: 'default' | 'row'` (default `'default'`). In `'row'` mode the arrows are **not rendered** at the ends (ticket *Wanted 3*: "Arrows hide at the ends") and the item gets `width: var(--library-grid-min)`; `'default'` keeps today's disabled-arrow behaviour, so the details page is unchanged (ticket *Where it lands* row 5).
- Do **not** change `index.css` or `library.css`; `--library-grid-min` already carries 10.5rem / 9rem.
- Region naming: in `'row'` mode the carousel renders no `<section>` of its own; the `ForYouPage` row is the single `role="region"` `aria-labelledby` its `h2`, and the carousel's viewport keeps `role="group"`. This satisfies "each row is a region with a name, its heading is an `h2`" without nested landmark regions, and leaves `'default'` output untouched.
- Row spacing 2.25rem is `ForYouPage.css`'s business only.

**Question:** ratify the single `variant` prop, hide-in-row/disable-by-default split, the no-section-in-row-mode rule, and that both named files plus their tests are the whole shared-component surface.

---

## Q7 of 12 — Row titles and See all links

**Recommendation:** a pure formatter `formatRowTitle(row)` in the feature folder, exhaustive over the 12 `kind` values, with these mappings (*Wanted 4*): `series` "Next in a series"; `becauseYouLiked` "Because you liked {subject.name}"; `recent` "Recently added"; `short` "Under 100 minutes"; `genreToWatch` "{genre plural} to watch"; `highlyRated` "Highly rated, not seen yet"; `romcomsLoved` "Rom-coms you loved"; `genreLoved` "{genre plural} you loved"; `director` "More from {subject.name}"; `actor` "{subject.name} films"; `highestRated` "Your highest rated"; `decadeLoved` "{subject.id}s favourites".
- Plurals are looked up from a single `GENRE_PLURALS` map in web copy (e.g. "Comedy" → "Comedies", "Romance" → "Romances"), falling back to `{name}s` for an unmapped genre; all new copy passes `check:vocabulary` (`web/scripts/check-vocabulary.mjs` + its config), and any new term the checker needs is added only through that config if the checker's own list demands it.
- A very long `subject.name` is not truncated in the heading; the `h2` wraps.
- "See all {count}" renders only when `seeAll` is non-null, and its `href` is built by the existing Library URL helper from `seeAll`'s filter fields (`genreIds`, `directorId`, `actorIds`, `sort: 'Added'`, `direction: 'Descending'`), never a hand-assembled string.
- The Rewatch pill reads "Rewatch" and renders when `row.rewatch` is true.

**Question:** ratify the mappings, the plural-lookup approach, the See all `href` rule, and log the unmapped-genre fallback and the untruncated heading as `[assumed]`.

---

## Q8 of 12 — `MovieCard` additions without touching the Library grid

**Facts:** `MovieCard` is shared with the Library grid and the details page.

**Recommendation:** two optional props, `watched?: boolean` and `evidence?: string | null`, both defaulting to absent, so every existing call site renders byte-identical output:
- `watched` renders a `V` glyph, top right over the poster, carrying `aria-label="Watched"` (ticket *Wanted 5*).
- `evidence` renders one line under the title, single line with ellipsis, `title` attribute carrying the full text.
- Card actions keep the Library card's action set; the For You page passes `watched` from `movie`, and `evidence` from `item.evidence`.
- Evidence appears only where the server sends it (`becauseYouLiked` items), so no web-side kind check is needed.

**Question:** ratify the two optional props and the "existing call sites unchanged" rule, and log the `V` glyph form, the single-line clamp and the `title` attribute as `[assumed]`.

---

## Q9 of 12 — Card action updates in place

**Ticket line:** "After an action the card updates in place; the feed is recomposed on the next visit, not mid-scroll."

**Recommendation:** the action mutates the `['forYouRows']` query cache entry in place (replace that one `items[].movie` with the response the action already returns, or flip the local watched/liked state the action reports) — no `invalidateQueries`, no refetch, no reordering, no row removal. A watched action adds the badge; it never moves or drops the row, because re-composition belongs to the next visit. On remount the query refetches fresh (the cache is not persisted across a reload).

**Question:** ratify the cache-write approach and the "no reorder, no drop, no refetch on action" rule; confirm that "next visit" means a fresh mount, not a focus refetch.

---

## Q10 of 12 — Empty, loading and error states

**Facts:** *Wanted 6* says keep DEV-538's texts; *Wanted 2* adds the end marker text "You've reached the end of your rows." plus the Explore link.

**Recommendation:**
- Loading (first visit): a skeleton row set of 8 skeleton cards, no heading text; the shell already renders the page.
- `hasSeeds: false` and `rows: []`: keep DEV-538's existing empty copies verbatim (the current `ForYouPage` strings), with no end marker and no Explore link.
- `rows: []` with `hasSeeds: true`: DEV-538's "no rows yet" copy plus the Explore link.
- Fetch error: the existing page error path, one retry action, no partial feed.
- End marker renders after the last row once the feed is exhausted, and only when at least one row rendered.

**Question:** ratify these states, confirm DEV-538's texts are the current `ForYouPage` strings to be carried over unedited, and log any new wording (loading/error/end-marker phrasing) as `[assumed]`.

---

## Q11 of 12 — Accessibility and keyboard

**Facts:** the carousel today handles `ArrowLeft`/`ArrowRight` on the viewport by paging the scroll (`MovieCarousel.tsx:109-115`); focus stays on the viewport.

**Recommendation:** keep paging as the arrow-key action and, in `'row'` mode, move focus to the first card that becomes fully visible after the page step, so a keyboard user can tab onward from there. No roving `tabindex` grid, no new keyboard shortcut, no focus trap. The end marker text is reachable by normal tab order after the last card; the skeleton rows are `aria-hidden`. Each row's `h2` is the region name.

**Question:** ratify "page the scroll, then focus the first newly visible card" as the reading of *Done when* "arrow keys move through a row", and confirm no roving tabindex is required.

---

## Q12 of 12 — `ui` tag, ADR, and the verification envelope

**`ui` tag — recommendation: NO.** Every visual parameter is already fixed by the ticket (8/6 reveal, 600 px margin, 2.25rem row gap, `--library-grid-min` 10.5rem/9rem, badge position, pill, end copy) and by the wireframe `F:\Dev\lamuflix-for-you-wireframe\for-you.html`; there is no open design decision for Palette to rule on, and ticket text is authoritative. The before/after screenshots are delivery evidence for the builder, not a design gate. Consequence: no `design.md`, no Palette wait, and the plan challenge proceeds on Keel's freeze.

**ADR — recommendation: YES, one short ADR.** This is a size:L ticket whose decision outlives the code: For You consumes one unpaged composed feed and reveals it client-side, with row titles formatted in the web, superseding DEV-538's four-row/six-card/Load-more page layout; ADR 0059 covers only the server composition. Conductor claims the number (highest on `main` is 0058; 0059 is on PR 611) and names it in the ask before Keel drafts.

**Verification envelope:** `web-implement` gates for `/web` — `npm run lint` (`check:vocabulary`, `check:api`, eslint, prettier), `npm test` (Vitest + RTL), the web build, and the updated `web/e2e/for-you-review.e2e.ts` scrolling to the end marker. No .NET build or analyzer gate applies unless a C# file enters the diff, in which case that is a drift check. Screenshots at desktop and phone width are captured from the built app and attached to the PR.

**Question:** rule on the `ui` tag, on whether an ADR is needed, and confirm the verification envelope, including that no .NET gate applies to a web-only diff.
