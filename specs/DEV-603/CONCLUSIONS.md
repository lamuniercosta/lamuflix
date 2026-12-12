# DEV-603 grill conclusions

Rulings recorded verbatim from Patron, Phase 2 grill round 1 (2026). Decision record per charter §2.3 and `specs/PRODUCT.md` §§3-5; `.specify/feature.json` pins `specs/DEV-603`. Taste items are logged `[assumed]` in `ASSUMPTIONS.md`.

## Q1 — APPROVE

- Record rulings in `specs/DEV-603/CONCLUSIONS.md` and taste rulings in `specs/DEV-603/ASSUMPTIONS.md`; `.specify/feature.json` pins `specs/DEV-603` (charter §2.3; `specs/PRODUCT.md` §§3–5).
- Close the grill at Q12 only with zero unresolved structural checkboxes; cap review at two rounds and remediation at two fix commits per round. A third fix commit in one round blocks; new third-round findings go to owner review on the PR (charter §2.3).
- Frozen scope is exactly ticket DEV-603 *Wanted 1–7*, *Done when*, *Out of scope*, and *Where it lands*: render the one-fetch composed rows feed with local reveal, titles, badges/evidence, in-place card updates, preserved state copy, and removal of the named old grouping/Load more/Replace/slice-fetch/unused-hook code. No addition or drop.

## Q2 — APPROVE

- Charter §2.3 items 1, 2, 3, and 5 are closed at zero: no dependency change, project/folder/layer/state-library change, schema/backend change, or `Features:LocalPlay`/secret/`Process.Start` change (ticket *Where it lands*; `specs/PRODUCT.md`).
- Item 4 is consumer-only: DEV-603 adds no route, DTO field, or status code and consumes DEV-600's generated contract through `web/src/api/types.ts`; a hand-rolled web DTO is a defect (charter Contract chain; DEV-600 contract note *Contract chain*).
- Item 6's authorized envelope is the ticket *Where it lands* files plus tests/imports orphaned by those named changes. Deleting `forYouGrouping.ts` is authorized by *Wanted 7* and its *Removed* row. Do not edit `App.tsx`, `index.css`, `library.css`, `mocks/handlers.ts`, or `OutsideLibrarySection.*`; a gate-forced edit requires its cited gate and a pickup drift check.

## Q3 — APPROVE WITH THE §2.3 BOUNDARY

- Freeze DEV-603's consumer side against `specs/DEV-600/contracts/recommendation-rows.md` (*Operation*, *Envelope*, *Row*, *RowItem*, *Contract chain*); never hand-write row types or invent a mock shape.
- The spec may proceed now, but implementation starts only after DEV-600's build merges and `web/src/api/openapi.json` plus `web/src/api/types.ts` are regenerated on `main` (ticket *Needs*; charter Contract chain).
- A changed DEV-600 wire contract is a Phase B pickup drift check. It becomes `blocked: structural` only if the change would alter DEV-603's ticketed delivery, which is the charter §2.3(a) escalation boundary.

## Q4 — APPROVE

- Render the end-marker link to `/explore` unconditionally, with no feature flag or 404 fallback; this is ticket *Wanted 2* and *Needs*.
- Merge DEV-602 before DEV-603 implementation so `/explore` exists; serialize the builds because both edit `ForYouPage.tsx`, and rerun the drift check after rebasing on merged DEV-602.
- DEV-603 does not remove `OutsideLibrarySection`; DEV-602 *Wanted 5* owns that removal. Leaving it untouched is correct, not a gap.

## Q5 — APPROVE WITH ONE QUERY-LIFECYCLE CORRECTION

- Ratify `web/src/features/for-you/forYouReveal.ts` with `INITIAL_ROW_COUNT = 8`, `REVEAL_STEP = 6`, `SENTINEL_MARGIN_PX = 600`, and `SCROLL_THROTTLE_MS = 200`; tests import the constants. Ratify the idempotent shared reveal path, observer re-arming, 600 px throttled-scroll fallback, all rows shown under 8, and no reduced-motion special case (ticket *Wanted 2* and *Open points*).
- Ratify one `aria-hidden` skeleton row without heading text only while `visibleCount < rows.length`; none renders when exhausted. Reveal remains local state and never refetches.
- Correct the query policy to `staleTime: Infinity`, `refetchOnWindowFocus: false`, and `refetchOnMount: 'always'`. This prevents focus/mid-scroll refetches while making a fresh mount the ticket's “next visit.” Log `SCROLL_THROTTLE_MS = 200` as `[assumed]`; the 8/6/600 values are ticket-fixed, not assumptions.

## Q6 — APPROVE

- Add only `variant?: 'default' | 'row'`, defaulting to `'default'`. In row mode, render each arrow only while that direction can page and hide it at that end; default mode retains today's disabled-arrow behavior so the details page is unchanged (ticket *Wanted 3* and *Where it lands*).
- In row mode, omit the carousel's own `<section>`; the For You row is the sole `role="region"` named by its `h2`, while the carousel viewport remains `role="group"`. Set row-card width from existing `--library-grid-min`; do not edit `index.css` or `library.css`.
- The shared-component surface is exactly `MovieCarousel.tsx`, `MovieCarousel.css`, and their tests; row spacing remains in `ForYouPage.css`.

## Q7 — APPROVE WITH THE EXACT LINK TEXT

- Use one exhaustive `formatRowTitle(row)` with these mappings: `series` → “Next in a series”; `becauseYouLiked` → “Because you liked {subject.name}”; `recent` → “Recently added”; `short` → “Under 100 minutes”; `genreToWatch` → “{genre plural} to watch”; `highlyRated` → “Highly rated, not seen yet”; `romcomsLoved` → “Rom-coms you loved”; `genreLoved` → “{genre plural} you loved”; `director` → “More from {subject.name}”; `actor` → “{subject.name} films”; `highestRated` → “Your highest rated”; `decadeLoved` → “{subject.id}s favourites” (ticket *Wanted 4*; DEV-600 contract *Row*).
- Keep one web `GENRE_PLURALS` map, pass all copy through `check:vocabulary`, and use `{name}s` only as the unmapped fallback. Do not truncate a long subject name; the `h2` wraps.
- Render `See all {count} →` only when `seeAll` is non-null, with its href built by the existing Library URL helper from the contract fields; render the `Rewatch` pill only when `row.rewatch` is true. Log the concrete plural-map entries, unmapped fallback, and untruncated heading as `[assumed]`; the title mappings and arrow are ticket-fixed.
- **Q7 amendment — vocabulary gate exception:** `web/src/features/for-you/forYouRowTitle.ts` is the sole file outside the ticket *Where it lands* envelope that MAY be named by one `vocabulary-check.json` exception under the banned `Watch` entry. Its `file` MUST be `web/src/features/for-you/forYouRowTitle.ts`, its `phrase` MUST be `to watch`, and its `reason` MUST be `Ticket-fixed genreToWatch heading uses watch as recommendation intent, not Playback; preserves ticket Wanted 4.` No other vocabulary exception, config edit, or copy change is authorized. This is a gate-forced §2.3 item 6 ruling: ticket *Wanted 4* fixes `{genre plural} to watch`, while `npm run lint` includes `check:vocabulary`, whose configured `Watch` → `Playback` rule rejects that exact heading (ticket *Wanted 4*; Q7; `web/scripts/check-vocabulary.mjs`; `vocabulary-check.json`).

## Q8 — APPROVE WITH AN ACCESSIBILITY CORRECTION

- Add only optional `watched?: boolean` and `evidence?: string | null` props, absent by default, with tests proving every existing call site remains unchanged; evidence is rendered only when the server supplies it (ticket *Wanted 5*; DEV-600 contract *RowItem*).
- Render the watched `✓` badge top-right with `role="img"` and `aria-label="Watched"` so the name is exposed; a bare generic element with `aria-label` is insufficient.
- Render evidence as one clamped line under the title with a `title` attribute containing the full text. Log the single-line clamp and `title` attribute as `[assumed]`; the `✓` glyph, position, and `Watched` label are ticket-fixed and must not be tagged assumed.
- **Q8 amendment — opt-in feedback handoff and occurrence scope props:** Alongside `watched?: boolean` and Ruling R1's sibling `evidenceLine?: string | null` (leaving the existing array `evidence` prop and `RelatedMovies.*` untouched), `web/src/library/MovieCard.tsx` MAY add only two optional feedback props forwarded through `MovieFeedbackActions.tsx` to `movieFeedbackStore.ts`: `feedbackScopeKey?: string` and `onFeedbackSaved?: (flags: MovieFeedbackFlags) => void`, both `undefined` by default so every existing call site retains identical keying and behavior (ticket *Wanted 5* and *Done when*; `recon-DEV-603` §§1, 3, 5).

## Q9 — APPROVE WITH THE Q5 LIFECYCLE CORRECTION

- Card actions update only the affected `items[].movie` in the `['forYouRows']` cache using the action's returned state; no `invalidateQueries`, refetch, reorder, row removal, or feed recomposition occurs (ticket *Wanted 5* and *Done when*).
- A watched action may add the badge in place, but never moves or drops its row.
- “Next visit” means a fresh `ForYouPage` mount with `refetchOnMount: 'always'`, not a focus refetch and not merely a browser reload. This aligns Q5 and Q9.
- **Q9 amendment — confirmed feedback signal, action set, occurrence scoping, and §2.3 item 6 producer envelope:** Reconcile the card action set strictly to the Library card's existing watched and review mutations (`markWatched`, `unmarkWatched`, `like`, `dislike`, `clearReview`, plus failed-save `retry`); `watchlist` and `not-interested` are not card feedback actions and no new controls are authorized (`recon-DEV-603` §§1, 5). Replace the full-movie return assumption with `movieFeedbackStore.ts` emitting confirmed `MovieFeedbackFlags` (`{ isWatched: boolean; review: ReviewState }`, `ReviewState = 'none' | 'liked' | 'disliked'`) via `onFeedbackSaved` **only** after `movieFeedback.ts` resolves `outcome.ok === true` (initial click or failed-save `retry`; never on optimistic pending dispatch, failed save, or `retryRefresh`). `ForYouPage.tsx` passes a deterministic per-occurrence `feedbackScopeKey` from `(row.key, item.movie.id)` so `movieFeedbackStore.ts` isolates `Map` state per rendered row occurrence when a film repeats across rows (defaulting to `String(movieId)` when omitted while keeping `movieId` for HTTP calls and legacy `['browseMovies']`/`['forYou']`/details/related invalidations), and on confirmed success patches only `{ isWatched, review }` on the matching `(row.key, item.movie.id)` `items[].movie` entry in `['forYouRows']` (skipping if absent), preserving failed-save cache/badge state, other occurrences, row order, membership, item evidence, and zero `['forYouRows']` invalidations or refetches. Under Charter §2.3 item 6 — forced by ticket *Wanted 5* and *Done when* — `web/src/library/MovieFeedbackActions.tsx`, `web/src/library/MovieFeedbackActions.test.tsx`, `web/src/library/movieFeedbackStore.ts`, and `web/src/library/movieFeedbackStore.test.tsx` are authorized alongside the Q7-amendment `vocabulary-check.json` entry strictly for this optional scoping and confirmed-save handoff; `web/src/library/movieFeedback.ts`, `web/src/library/movieFeedback.test.ts`, and all Q2 read-only surfaces remain untouched, and zero §2.3(a)/(b) owner escalations apply (charter §2.3; ticket *Wanted 5* and *Done when*; `CONCLUSIONS.md` Q2, Q7 amendment; `recon-DEV-603` §§1–5).

## Q10 — OVERRULE THE NEW INITIAL/EMPTY ADDITIONS; PRESERVE DEV-538 COPY

- Preserve the current loading text `Loading recommendations`; do not replace it with an unrequested initial eight-card skeleton. The ticket's skeleton row applies while revealing. Preserve the current error text `Could not load recommendations.` and `Retry`, with no partial feed (ticket *Wanted 6*).
- Preserve both current empty messages verbatim and the existing `Browse the library` link: `No recommendations yet. Mark movies as watched or liked to get some.` and `No recommendations closely match the movies you have liked, watched, or added to your watchlist yet.` Do not add an Explore link to either empty state; the ticket places that link only in the end marker.
- Render `You've reached the end of your rows.` plus the Explore link only after at least one rendered row and only when the feed is exhausted. Log the link's visible label `Explore` as `[assumed]`; the end-marker sentence is ticket-fixed, and loading/error/empty wording is existing DEV-538 copy, not new wording.

## Q11 — APPROVE

- In row mode, ArrowLeft/ArrowRight page the carousel and then focus the first card that becomes fully visible in that direction; if no new card becomes fully visible, leave focus where it is (ticket *Done when*).
- No roving `tabindex`, new shortcut, or focus trap is required.
- The end marker remains in normal tab order, reveal skeletons remain `aria-hidden`, and each row's `h2` names its region.

## Q12 — APPROVE

- No `ui` tag change: ticket *Wanted 2–5* and the supplied wireframe fix the visual parameters, so there is no open Palette decision; screenshots are delivery evidence, not a design gate.
- Write one short ADR for this size:L decision: one unpaged composed feed, client-side reveal, web-formatted titles, superseding DEV-538's layout while leaving server composition to DEV-600. Bernstein claims the next available ADR number immediately before drafting; do not assume 0059 while PR 611 is open.
- Verification is the `web-implement` envelope: `npm run lint`, `npm test`, web build, updated `web/e2e/for-you-review.e2e.ts` through the end marker, and desktop/phone before-and-after screenshots on the PR. No .NET gate applies to a web-only diff; any C# entering the diff is a pickup drift check.
