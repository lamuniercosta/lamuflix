# DEV-603 Phase A brief

**Ticket:** DEV-603 — For You rows: endless feed of rows at Library card size. Size **L**, parent DEV-490, tags `size:L` only, **no `ui` tag** (Patron Q12: no Palette `design.md`). Branch `feature/603-spec`, worktree `F:/Dev/LamuFlix.worktrees/feature-603-spec`, baseline `424e225f3fd9eea3a95c816081c578542325c160`.
**Grill closed at Q12 of 12 with zero unresolved structural checkboxes.** Rulings verbatim in `CONCLUSIONS.md`; taste items in `ASSUMPTIONS.md`. Sources: ticket text, `specs/PRODUCT.md`, `lamuflix-team-charter`, `recon-DEV-603`, DEV-600's frozen contract note.

## Frozen scope

Exactly ticket *Wanted 1–7*, *Done when*, *Out of scope*, *Where it lands*. `ForYouPage` fetches `GET /api/recommendations/rows` once under the query key `['forYouRows']` and reveals it locally (8 rows, then 6 per sentinel reveal at a 600 px margin). Row titles are formatted in the web from `kind` + `subject`; cards gain a watched badge and, where the server sends a row item's `evidence`, one evidence line; card actions update in place. DEV-538's state copy is preserved. `groupForYou`, Load more, Replace, `fetchForYouSlice` and the unused `useForYou` are removed.

Out: row composition rules (DEV-600), the Explore page (DEV-602), removing `/api/recommendations/for-you`, Library watched/liked filters, and removal of `OutsideLibrarySection` (DEV-602 *Wanted 5* owns it).

## Charter §2.3 outcome

- Items 1, 2, 3, 5: **closed at zero** — no dependency, project/folder/layer/state-library, schema/backend, `Features:LocalPlay`/secret/`Process.Start` change.
- Item 4: **consumer-only** — no route, DTO field or status code added; types come from generated `web/src/api/types.ts`. A hand-rolled web DTO is a defect.
- Item 6: authorized envelope = the ticket's *Where it lands* files plus tests and imports orphaned by those named changes. Deleting `forYouGrouping.ts` is authorized by *Wanted 7*. The Q7 and Q9 amendments authorize the specific exceptions in Files touched. **Do not edit** `web/src/App.tsx`, `web/src/index.css`, `web/src/library/library.css`, `web/src/mocks/handlers.ts`, `OutsideLibrarySection.*`.
- Zero owner checkboxes. No `blocked: structural`.

## Dependencies and ordering

1. **PR 611 / DEV-600 (rows endpoint)** — contract frozen at `specs/DEV-600/contracts/recommendation-rows.md`: no parameters, `200 OK`, `{ hasSeeds, rows[] }`; row `{ key, kind, rewatch, subject|null, seeAll|null, items[] }`; item `{ movie: MovieSummaryResponse, evidence: string|null }`; 12 camelCase kinds. DEV-603 is consumer-only against it. **Implementation starts only after DEV-600 merges** and `openapi.json` + `types.ts` are regenerated on `main`. At Phase B pickup, verify the landed contract and commit, record the landed DEV-600 ADR path and number, and route the verified pointer to Keel to link from ADR 0060. A contract change is a Phase B pickup drift check; `blocked: structural` only if it would alter this ticket's delivery.
2. **PR 613 / DEV-602 (Explore page)** — the end marker links to `/explore` unconditionally, no flag, no 404 fallback. DEV-602 merges **before** DEV-603 implementation; both edit `ForYouPage.tsx`, so the builds are serialised and the drift check is re-run after rebasing on merged DEV-602.
3. PR 612 / DEV-601 (Explore endpoint) has no direct surface here; it matters only through DEV-602.

## Plan decisions

1. `web/src/features/for-you/forYouReveal.ts` (new, constants + reveal reducer): `INITIAL_ROW_COUNT = 8`, `REVEAL_STEP = 6`, `SENTINEL_MARGIN_PX = 600`, `SCROLL_THROTTLE_MS = 200` `[assumed]`. One shared idempotent reveal path for the IntersectionObserver (`rootMargin '0px 0px 600px 0px'`) and the throttled scroll fallback; the observer re-arms after each reveal while unrevealed rows remain; under 8 rows everything shows with no skeleton.
2. Query lifecycle: `staleTime: Infinity`, `refetchOnWindowFocus: false`, `refetchOnMount: 'always'` — no focus or mid-scroll refetch, and a fresh mount is the ticket's "next visit". Reveal is local state and never refetches.
3. `MovieCarousel`: add only `variant?: 'default' | 'row'` (default `'default'`). Row mode renders an arrow only while that direction can page (hidden at the end) and gives items `width: var(--library-grid-min)`; default mode keeps today's disabled arrows so the details page is unchanged. Row mode omits the carousel's own `<section>`, so the For You row is the sole `role="region"` `aria-labelledby` its `h2`, and the viewport stays `role="group"`.
4. `ForYouPage`: one row per server row — `h2` title, `Rewatch` pill when `rewatch`, `See all {count} →` when `seeAll` is non-null with its href built by the existing Library URL helper from the contract's filter fields, then the row carousel. Rows 2.25rem apart, spacing in `ForYouPage.css`. One `aria-hidden` skeleton row with no heading text while `visibleCount < rows.length`. End marker `You've reached the end of your rows.` + `Explore` link only after at least one row and only when exhausted.
5. `formatRowTitle(row)`: exhaustive over the 12 kinds with the Q7 mappings; one `GENRE_PLURALS` map with a `{name}s` fallback `[assumed]`; a long subject name wraps rather than truncating `[assumed]`; all copy passes `check:vocabulary`.
6. `MovieCard` adds the optional display props `watched?: boolean` and `evidenceLine?: string | null`. Badge is a top-right `✓` with `role="img"` and `aria-label="Watched"`. Evidence is one clamped line under the title with a full-text `title` `[assumed]`, rendered when supplied and non-empty. Ruling R1 preserves the existing array-valued `evidence` prop.
7. The Patron Q8/Q9 amendment routes confirmed watched and review flags to the For You occurrence that initiated the save. The page preserves the composed feed until the next visit (Q5). See the amendment below.
8. Preserved DEV-538 copy, verbatim: `Loading recommendations`; `Could not load recommendations.` with `Retry` and no partial feed; empty `No recommendations yet. Mark movies as watched or liked to get some.`; empty `No recommendations closely match the movies you have liked, watched, or added to your watchlist yet.` with the existing `Browse the library` link. No Explore link in either empty state.
9. Keyboard: in row mode ArrowLeft/ArrowRight page the carousel and focus the first card that becomes fully visible in that direction; if none does, focus stays. No roving `tabindex`, no new shortcut, no focus trap. Skeletons stay out of the tab order; each row's `h2` names its region.

## Ruling R1 — `MovieCard` evidence prop contract (post-drafting, closes Quill's `needs decision:`)

Quill reported that `movie-card` already declares an array evidence prop used by `RelatedMovies`, which is outside the envelope, so Q8's literal `evidence?: string | null` cannot coexist with it. Ruling:

1. **Keep** `evidence?: ReadonlyArray<RecommendationEvidence>` exactly as declared at `web/src/library/MovieCard.tsx:40`, with its current rendering (`:89`, `:175-181`, `EVIDENCE_LIMIT = 2`). `web/src/features/movie-details/RelatedMovies.tsx:103` and `RelatedMovies.css:73-86` stay untouched — charter §2.3 item 6, they are outside the ticket's *Where it lands* envelope.
2. **Add** a sibling optional prop `evidenceLine?: string | null`, absent by default (`undefined`), rendering nothing for `undefined`, `null` or an empty string. One clamped line under the title with a full-text `title`, styled by a new `.movie-card-evidence-line` rule that T009 already places in `ForYouPage.css`; `.movie-card-evidence` (the array `ul` rule in `RelatedMovies.css`) is not edited or reused.
3. **For You call site**: `ForYouPage` passes `evidenceLine={item.evidence}` from the rows contract's `RowItem.evidence`, and stops passing the array `evidence` prop it passes today at `ForYouPage.tsx:335`, because the ranked-slice page is removed. `watched?: boolean` is unchanged from Q8.
4. **Rejected**: widening `evidence` to `ReadonlyArray<...> | string | null` — it forces runtime narrowing inside the card, puts two renderings behind one prop, and makes the declared type stop stating what renders, breaking the "every existing call site remains unchanged" clause it was meant to satisfy. **Rejected**: a wrapper element rendered by `ForYouPage` around each card — the line must sit under the card's title inside its `<article>`, and styling it would need `library.css`, which Q2 forbids. **Rejected**: reusing the array prop with a one-element array — it would have to invent `criterion` and `matchedNames` the rows contract does not send, and would hit the `EVIDENCE_LIMIT` and mobile `nth-child` rules.
5. **Scope of the amendment**: only the declared TypeScript shape in Q8's first bullet. Q8's accessibility correction stands verbatim — top-right `✓`, `role="img"`, `aria-label="Watched"`, one clamped line under the title, full text in `title`, absent by default. Not a structural escalation: no ticket text names a prop name, the enum of exposed behaviour is unchanged, and no file outside the envelope is edited.

`Q8`'s first bullet is read as satisfied by R1. `spec.md` FR-015, `plan.md` and `tasks.md` T013 cite R1 instead of carrying an open `needs decision:`.

## Patron Q8/Q9 amendment

- The Library card keeps its watched and review mutations (`markWatched`, `unmarkWatched`, `like`, `dislike`, `clearReview`) and failed-save `retry`. The existing refresh retry remains available for legacy refresh failures. Watchlist and not-interested are outside this feedback action set. (Ticket *Wanted 5* and *Done when*, `recon-DEV-603` §§1, 5.)
- `ForYouPage.tsx` passes `feedbackScopeKey?: string` and `onFeedbackSaved?: (flags: MovieFeedbackFlags) => void` through `MovieCard.tsx` and `MovieFeedbackActions.tsx` to `useMovieFeedback` in `movieFeedbackStore.ts`. Both props are optional and absent by default. For You keys store state by the rendered pair `(row.key, item.movie.id)`, isolating watched/review flags, pressed, pending and error state across rows that repeat the same movie. Other callers default to `String(movieId)`. HTTP saves and legacy refresh targets continue to use `movieId`. (Q8/R1, `recon-DEV-603` §§1, 3.)
- The store emits `MovieFeedbackFlags` with `isWatched: boolean` and `review: ReviewState` (`'none' | 'liked' | 'disliked'`) only when the save helper resolves `outcome.ok === true`, on either the initial attempt or failed-save retry. The helper returns `{ ok: boolean; status: number }`. Optimistic dispatch, failed saves and `retryRefresh` emit no confirmation. A legacy refresh warning after a successful save still leaves the save confirmed. A failed save preserves the cached movie and watched badge and keeps the ordinary error and retry behavior. (`recon-DEV-603` §§1–2, 4.)
- The callback captures the rendered row's stable key and movie ID. At confirmation the page finds both in the current `['forYouRows']` cache, skips the write if that occurrence is absent, and patches only `isWatched` and `review` on its existing typed `items[].movie`. Row order, membership, positions, item evidence and every other occurrence stay as composed until the next visit. Feedback saves and legacy `['browseMovies']`, `['forYou']`, details and related refreshes result in zero `['forYouRows']` invalidations or refetches. (Q5, Q9, ticket *Wanted 5* and *Done when*, `recon-DEV-603` §§2–5.)

## Files touched

`web/src/features/for-you/` — `ForYouPage.tsx`, `ForYouPage.css`, `ForYouPage.test.tsx`, `forYouApi.ts`, `forYouApi.test.ts`, new `forYouReveal.ts` (+ test), new row-title formatter (+ test), `forYouGrouping.ts` **deleted** with its tests and imports.
`web/src/library/MovieCard.tsx` + its tests. `web/src/ui/MovieCarousel.tsx`, `MovieCarousel.css` + their tests. `web/e2e/for-you-review.e2e.ts`.
Charter §2.3 item 6 authorizes five exceptions outside *Where it lands*:

- Q7 authorizes one `vocabulary-check.json` exception under the banned `Watch` entry, with `file` `web/src/features/for-you/forYouRowTitle.ts`, `phrase` `to watch`, and `reason` `Ticket-fixed genreToWatch heading uses watch as recommendation intent, not Playback; preserves ticket Wanted 4.`. See FR-024, SC-010, plan Verification and T008 / T018 / T021.
- Q9 authorizes `web/src/library/MovieFeedbackActions.tsx`, `web/src/library/MovieFeedbackActions.test.tsx`, `web/src/library/movieFeedbackStore.ts` and `web/src/library/movieFeedbackStore.test.tsx` solely for optional occurrence scoping and the confirmed-save handoff required by *Wanted 5* and *Done when*. `web/src/library/movieFeedback.ts`, `web/src/library/movieFeedback.test.ts` and the Q2 read-only surfaces remain outside the envelope.

Any C# file or any file beyond the approved envelope triggers a pickup drift check. The Q8/Q9 amendment has zero owner escalations.

## Test strategy

- Vitest + React Testing Library component tests: 8 rows first, then 6 per sentinel reveal up to the end marker and its `Explore` link; the throttled scroll fallback reveals rows when the observer does not fire; one reveal per trigger.
- Titles per kind, the `Rewatch` pill, `See all {count} →` with the right Library URL and count, the watched badge and its accessible name, one evidence line wherever an item's `evidence` is non-null and non-empty and none where it is not, with the `becauseYouLiked`-only expectation carried as fixture data.
- Region/heading semantics, arrow-key paging and focus move, skeletons `aria-hidden`.
- Component and store tests cover the optional scope and callback, watched and review mutations, pending and failed saves, failed-save retry, and a successful save with a legacy refresh warning followed by `retryRefresh`. Verify confirmation fires only for successful saves and shared card callers retain default behavior.
- Page regression uses the same movie ID in two distinct row keys and acts on the later occurrence. Assert that only its cached movie and visible card update, including the watched badge or pressed state, and that order, counts, positions, membership, evidence and the first occurrence stay stable. Check that pending and error state stay local, a failed save preserves cache and badge and offers retry, and confirmation skips the write if the target occurrence has disappeared.
- Count rows requests for watched and review success, failure and retry, including the legacy refresh warning path. Assert zero extra rows requests during these actions and recomposition on a fresh visit under Q5.
- `MovieCard` and `MovieCarousel` tests prove untouched default-mode output.
- `web/e2e/for-you-review.e2e.ts` scrolls to the end marker. Desktop and phone before/after screenshots attached to the PR.

## Gate expectations

`web-implement` envelope only: `npm run lint` (`check:vocabulary`, `check:api`, eslint `--max-warnings 0`, prettier), `npm test`, the web build, the updated e2e. No .NET gate applies to a web-only diff; a C# file in the diff triggers a drift check. Scope-empty `SKIPPED` is never reported as PASS.

## Closing bar

- Grill closed at Q12 with zero unresolved structural checkboxes and no owner checkbox. Quill drafts `spec.md`, `plan.md`, `tasks.md` from this brief; Keel then runs read-only `/speckit-analyze` and checks `plan.md`/`tasks.md` against this brief.
- One ADR is required for this size:L decision — one unpaged composed feed, client-side reveal, web-formatted titles, superseding DEV-538's layout while server composition stays DEV-600's. The Conductor claimed 0060. DEV-600's composition proposal carries 0059 on PR 611 at this baseline.
- Review capped at two rounds and remediation at two fix commits per round; a third fix commit in one round blocks, and new third-round findings go to owner review on the PR.
- Delivery requires all three axis reports (Sentry, Ledger, Compass) on this size:L ticket; every verified in-scope finding needs fix evidence or an allowed disposition with rationale.
- Implementation is blocked until DEV-600's build merges and DEV-602 has landed `/explore`. Report `blocked: dependency` rather than building against a hand-written shape.
