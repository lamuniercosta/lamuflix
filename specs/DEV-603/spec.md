# Feature Specification: For You rows — one fetched composed feed, revealed locally at Library card size

**Feature Branch**: `feature/603-spec`

**Created**: 2026-12-12

**Status**: gate1: provisional

**Input**: Ticket DEV-603 (size **L**, parent DEV-490, tags `size:L` only, no `ui` tag); grill-closed `specs/DEV-603/brief.md` (Q1–Q12); `specs/DEV-603/CONCLUSIONS.md`; `specs/DEV-603/ASSUMPTIONS.md` (A1–A5); Maestri notes `DEV-603` and `recon-DEV-603`; `specs/PRODUCT.md`. Quill invents no decision beyond the brief.

**Citation convention**: `CONCLUSIONS.md` Q*n* and `brief.md` Q*n* are the ruling authority. `recon-DEV-603` is cited by note-line anchors: For You page and API `:10`, endpoint `:11`, caller/navigation `:12`, card sizing `:13`, existing tests `:14`, behaviour to remove `:15`, charter touch assessment `:17–19`, ADR maximums `:21–25`, `specs/PRODUCT.md` check `:27–28` — every one a note-line anchor into the intake note. The step 6 recon note `recon-DEV-603` is cited by section wherever the feedback producer chain matters: §1 feedback producer call chain, outcomes and callback files; §2 confirmed change fields and response types; §3 duplicate movie ID and occurrence-local behaviour; §4 query invalidation; §5 verbatim ticket wording. Ticket text is quoted only through the grill questions in `specs/DEV-603/grill-questions-round1.md` (Q1–Q12) and Patron's rulings; where a ruling and the ticket differ, the ticket governs (`specs/PRODUCT.md` §3) and no such conflict exists here.

## Owner question — Gate 1

None. The grill closed at Q12 of 12 with zero unresolved structural checkboxes and no owner checkbox (`brief.md` Grill closed; `CONCLUSIONS.md` Q1, Q12). Charter §2.3 items 1, 2, 3 and 5 are closed at zero; item 4 is consumer-only; item 6's envelope is the ticket's *Where it lands* table plus tests and imports orphaned by those named changes, the one `vocabulary-check.json` entry Q7's amendment authorizes, and the four feedback-prop and handoff files the Q9 amendment authorizes (`CONCLUSIONS.md` Q2, Q7 amendment, Q9 amendment). Ordinary owner Gate 1 remains **pending** until the user merges the Spec Kit PR.

## Clarifications

### Session 2026-12-12

- Q: Interactive `/speckit-clarify` after grill closure — any remaining critical ambiguity for drafting? → A: None for drafting. The single-fetch feed and local reveal (Q5), row geometry and the `variant` prop (Q6), the twelve title mappings and `See all` link rule (Q7), the card additions (Q8), in-place card updates (Q9), the preserved DEV-538 copy and end marker (Q10), keyboard paging and focus (Q11) and the verification envelope, `ui`-tag and ADR rulings (Q12) are settled in `brief.md` and `CONCLUSIONS.md`. Presentation taste items are logged `[assumed]` in `ASSUMPTIONS.md` A1–A5. No `[NEEDS CLARIFICATION]` marker appears in this spec. The one drafting item that was escalated — the declared TypeScript shape that lets the existing `MovieCard` array-valued `evidence` prop keep serving its current call sites while carrying the row item's single evidence string — is closed by **Ruling R1** (`brief.md` Ruling R1): a sibling optional `evidenceLine?: string | null` prop, the array `evidence` prop untouched, and `ForYouPage` passing `evidenceLine`. No open `needs decision:` remains.

### Session 2026-12-12 — Patron Q8/Q9 amendments (Phase 2 step 6)

- The challenge round's open Patron item — the feedback success handoff and its file boundary — is ruled and recorded verbatim in `CONCLUSIONS.md` as the **Q8 amendment** and the **Q9 amendment**, both copied from Patron's ruling. The card's confirmed change signal is `MovieFeedbackFlags` (`{ isWatched, review }`), never a full movie response; the card action set is the Library card's existing `markWatched`, `unmarkWatched`, `like`, `dislike`, `clearReview` plus the failed-save `retry`, with `watchlist` and `not-interested` dropped; the per-occurrence `feedbackScopeKey` is `(row.key, item.movie.id)`; and four files outside the ticket's *Where it lands* table — `web/src/library/MovieFeedbackActions.tsx`, `MovieFeedbackActions.test.tsx`, `movieFeedbackStore.ts`, `movieFeedbackStore.test.tsx` — are authorized under charter §2.3 item 6 alongside the Q7-amendment `vocabulary-check.json` entry. Zero §2.3(a)/(b) owner escalations apply. This spec, the plan, the tasks, both checklists and `DRAFTING_RECEIPT.md` carry the ruling; `brief.md` and ADR 0060 are Keel's and are not edited here (`CONCLUSIONS.md` Q8 amendment, Q9 amendment; ticket *Wanted 5*, *Done when*; `recon-DEV-603` §§1–4).

## What the User Will See *(mandatory)*

- **Where**: the For You page (`/for-you`), replacing today's grouped reason rows and its Load more and Replace controls.
- **What the user sees or does**: the page arrives as a stack of titled rows of movie cards at Library card size — eight rows first, and six more each time the reader scrolls toward the bottom, until the last row. Each row heading is a sentence in the page's own words ("Next in a series", "Because you liked Alien", "1980s favourites"), a `Rewatch` pill marks a rewatch row, and a row the server can show more of gains a `See all {count} →` link into the Library filtered to that row. Cards carry a small `✓` watched badge and, wherever the server sends a row item's `evidence`, one line of it. Liking, watching or reviewing a card updates that card in place; nothing reorders or disappears mid-scroll. After the last row the page closes with "You've reached the end of your rows." and a link to Explore.
- **What it needs to show up**: the default Compose stack, the For You rows endpoint from DEV-600 merged and its OpenAPI and generated TypeScript regenerated on `main`, the Explore page from DEV-602 landed for the end-marker link to lead anywhere, and a library holding at least one watched, liked or watchlisted movie for any row to be composed. With no positive signal the page shows its existing empty copy.

### Smoke Test *(mandatory when something is visible)*

- **SMOKE-001**: **Given** a library with at least one liked movie so the rows endpoint returns several composed rows, **When** the reader opens `/for-you` and scrolls to the bottom of the page, **Then** eight rows are shown first, six more appear each time the scroll reaches within 600 px of the last visible row, titles are the formatted sentence per row kind, and after the last row the page shows `You've reached the end of your rows.` with an `Explore` link to `/explore`.
- **SMOKE-002**: **Given** a composed row of the kind `becauseYouLiked` and a second row of any other kind, **When** the reader looks at their cards, **Then** every card of the first row whose item carries a non-null `evidence` shows exactly one line of evidence under its title, a card whose item carries `null` shows none, cards of the other row show none, and a card whose movie is watched shows the `✓` badge with the accessible name `Watched`.
- **SMOKE-003**: **Given** a For You page already scrolled past its first reveal, **When** the reader activates a watched or liked action on one card, **Then** that card alone changes, its row keeps its order and card count, the page does not reload and the feed is not refetched.
- **SMOKE mapping**: all three checks run as cases in the existing `web/e2e/for-you-review.e2e.ts` file, which the ticket names, against the assembled app; the file's current Load more and Replace journeys are deleted with the controls they test (`brief.md` Files touched, Test strategy; `CONCLUSIONS.md` Q12).

## Scope

**In scope** (`brief.md` Frozen scope; `CONCLUSIONS.md` Q1, Q5–Q11; ticket *Wanted 1–7* and *Done when*):

1. **One fetch, local reveal**: `ForYouPage` fetches `GET /api/recommendations/rows` once per mount under the query key `['forYouRows']` and reveals the feed locally — `INITIAL_ROW_COUNT = 8` rows, then `REVEAL_STEP = 6` per sentinel reveal at a `SENTINEL_MARGIN_PX = 600` root margin, with a `SCROLL_THROTTLE_MS = 200` throttled-scroll fallback (`CONCLUSIONS.md` Q5; `ASSUMPTIONS.md` A1 for the throttle only).
2. **Row chrome**: one `h2` heading per row, a `Rewatch` pill when `row.rewatch` is true, `See all {count} →` only when the contract's `seeAll` is non-null with its href built from the existing Library URL helper, rows spaced 2.25 rem apart in `ForYouPage.css`, one `aria-hidden` skeleton row while rows remain, and the end marker with its `Explore` link (`CONCLUSIONS.md` Q7, Q10).
3. **Titles in the web**: one exhaustive `formatRowTitle(row)` over the contract's twelve `kind` values with the Q7 mappings, one web `GENRE_PLURALS` map with a `{name}s` fallback, an untruncated long subject name, and all copy through `check:vocabulary` (`CONCLUSIONS.md` Q7; `ASSUMPTIONS.md` A2, A3).
4. **Library card size and row arrows**: `MovieCarousel` gains only `variant?: 'default' | 'row'`; row mode hides an arrow when that direction cannot page, gives items `width: var(--library-grid-min)`, and omits its own `<section>` so the row is the sole region; default mode keeps today's disabled arrows (`CONCLUSIONS.md` Q6).
5. **Cards and in-place feedback**: a `✓` watched badge with an exposed accessible name and one clamped evidence line with a full-text `title`, both optional and absent by default so every existing call site is unchanged — the single line carried by the sibling `evidenceLine` prop, with the existing array `evidence` prop untouched (`brief.md` Ruling R1). `MovieCard` adds only two further optional props, `feedbackScopeKey?: string` and `onFeedbackSaved?: (flags: MovieFeedbackFlags) => void`, forwarded through `MovieFeedbackActions` to `movieFeedbackStore`, both `undefined` by default (`CONCLUSIONS.md` Q8 amendment). The card action set stays the Library card's existing watched and review mutations — `markWatched`, `unmarkWatched`, `like`, `dislike`, `clearReview` and the failed-save `retry` — and no new control is added (`CONCLUSIONS.md` Q9 amendment; `recon-DEV-603` §§1, 2). On a confirmed success (`outcome.ok === true`, never on optimistic pending dispatch, failed save or `retryRefresh`) the store emits `MovieFeedbackFlags` `{ isWatched, review }`; `ForYouPage` passes a per-occurrence `feedbackScopeKey` of `(row.key, item.movie.id)` and patches only `{ isWatched, review }` on that occurrence's `items[].movie` in `['forYouRows']`, skipping the write when the occurrence is no longer in the cache, with zero invalidations or refetches of the rows query while the legacy `['browseMovies']`, `['forYou']`, details and related invalidations stay untouched (`CONCLUSIONS.md` Q9 amendment; `ASSUMPTIONS.md` A4).
6. **Preserved states and removals**: DEV-538's loading, error, retry and both empty messages stay verbatim with the existing `Browse the library` link and no Explore link; `groupForYou`, `MORE_FOR_YOU_LABEL`, Load more, Replace, `fetchForYouSlice` and the unused `useForYou` are removed, and `forYouGrouping.ts` with its tests and imports is deleted (`CONCLUSIONS.md` Q1, Q10; `recon-DEV-603:15`).
7. **Evidence**: the Vitest and React Testing Library suite, the updated `web/e2e/for-you-review.e2e.ts`, desktop and phone before/after screenshots, the `web-implement` gates, and one ADR for this size L decision — [ADR 0060](../../docs/adr/0060-for-you-rows-client-reveal.md) (`CONCLUSIONS.md` Q12; `brief.md` Ruling R1).

**Out of scope**:

- Row composition rules, ranking and the rows endpoint itself: DEV-600 (`brief.md` Dependencies 1).
- The Explore page and its endpoint: DEV-602 and DEV-601; DEV-603 links to `/explore` and builds no page (`brief.md` Dependencies 2–3; `CONCLUSIONS.md` Q4).
- Removing `GET /api/recommendations/for-you`, `OutsideLibrarySection` and its removal, and the Library watched/liked filters (`brief.md` Frozen scope; `CONCLUSIONS.md` Q4).
- Any route, DTO field set, status code, `web/src/api/openapi.json` or `web/src/api/types.ts` change, any hand-rolled web row type, any new npm or NuGet dependency, project, folder, architectural layer or state library, any database schema change, and anything touching `Features:LocalPlay`, secrets or `Process.Start` (`CONCLUSIONS.md` Q2).
- Any edit to `web/src/App.tsx`, `web/src/index.css`, `web/src/library/library.css`, `web/src/mocks/handlers.ts` or `OutsideLibrarySection.*` (`CONCLUSIONS.md` Q2; `brief.md` Files touched).
- A `ui` tag, a Palette `design.md` or a design gate (`CONCLUSIONS.md` Q12).
- Anything else is a follow-up, not a finding in this round.

**Precedence**: the ticket's *Scope & Technical Design* is approved authority (`specs/PRODUCT.md` §3); `brief.md` and `CONCLUSIONS.md` govern plan boundaries. Quill invents no decisions. The Spec Kit PR remains `specs/**` only.

**Dependencies**:

1. **PR 611 / DEV-600** freezes `GET /api/recommendations/rows`: no parameters, `200 OK`, `{ hasSeeds, rows[] }`; row `{ key, kind, rewatch, subject|null, seeAll|null, items[] }`; item `{ movie: MovieSummaryResponse, evidence: string|null }`; twelve camelCase kinds. DEV-603 is consumer-only and its implementation starts only after DEV-600 merges and `web/src/api/openapi.json` plus `web/src/api/types.ts` are regenerated on `main` (`brief.md` Dependencies 1; `CONCLUSIONS.md` Q3).
2. **PR 613 / DEV-602** lands `/explore` and also edits `ForYouPage.tsx`; DEV-602 merges before DEV-603 implementation, the builds are serialised, and the drift check is rerun after rebasing on merged DEV-602 (`brief.md` Dependencies 2; `CONCLUSIONS.md` Q4).
3. PR 612 / DEV-601 has no direct surface here; it matters only through DEV-602.

## Domain vocabulary *(spec-local restatement of ticket and brief meanings only)*

**Rows feed**
The single `GET /api/recommendations/rows` response: `hasSeeds` plus an ordered `rows[]`, where each row already carries its `kind`, its optional `subject`, its optional `seeAll` filter fields and its ordered `items[]`. Composition happens on the server; the web never composes, reorders or re-ranks rows.
_Avoid_: a paged slice; a client-side grouping of one ranked list; a second request per row

**Reveal**
The local, one-way growth of the rendered row count: 8 rows on first paint, then 6 per reveal, driven by a sentinel observer with a throttled-scroll fallback, idempotent while in flight and re-armed after each reveal while rows remain. It is page state and never a refetch.
_Avoid_: paging the server; Load more; a Replace swap; a refetch on focus or mid-scroll

**Composed row**
One server row rendered as its own region: an `h2` naming it, an optional `Rewatch` pill, an optional `See all {count} →` link, and a row-mode carousel of cards at Library card size.
_Avoid_: a client-grouped reason row; a single "More for you" bucket

**Row title**
The sentence the web formats from `kind` and `subject` for a composed row's `h2`. Twelve kinds, one exhaustive formatter, no server-side title field.
_Avoid_: a title invented per row instance; a truncated subject name; a plural the vocabulary check rejects

**Watched badge**
The `✓` glyph on a card whose movie is watched, exposed to assistive technology as an image named `Watched`.
_Avoid_: a bare decorative glyph; a status word that replaces the action set; a badge on every card

**Evidence line**
One clamped line under a card's title carrying the row item's `evidence` string through the sibling `evidenceLine` prop, with the full text in its `title`, rendered only where the server sends a non-null, non-empty value.
_Avoid_: the array-valued `evidence` prop, which stays as declared for the details page; a second evidence row; a web-side kind check; a value inferred when the server sends none

**Card action**
A watched or review mutation on a For You card — `markWatched`, `unmarkWatched`, `like`, `dislike` or `clearReview`, plus the failed-save `retry` — whose confirmed success (`outcome.ok === true`) emits `MovieFeedbackFlags` `{ isWatched, review }` and updates only the affected `(row.key, item.movie.id)` occurrence's `items[].movie` in the `['forYouRows']` cache, leaving order, membership, item evidence and every other card and occurrence untouched.
_Avoid_: invalidating the rows query; refetching the feed; recomposing rows mid-scroll; a full movie response as the change signal; a watchlist or not-interested control on this card

**Feedback scope key**
The deterministic per-occurrence identity `ForYouPage` passes as `feedbackScopeKey` — `(row.key, item.movie.id)` — so a film repeated across rows keeps independent pressed, pending and error state per rendered occurrence; when omitted the store keys by `String(movieId)` and still sends `movieId` for HTTP calls and legacy invalidations.
_Avoid_: keying card feedback by `movieId` alone inside a feed that may repeat a film; a random or index-derived key

**Next visit**
A fresh `ForYouPage` mount, which refetches (`refetchOnMount: 'always'`). It is not a focus refetch and not a re-render.
_Avoid_: a background refetch while the reader is on the page; a persisted cache across a reload

**Library URL helper**
The existing query builder in `web/src/features/library/filterQuery.ts` (`toUrlQuery`, `:560`) that turns filter fields into the Library's canonical query string; `See all` hrefs come from it, never from a hand-assembled string.
_Avoid_: a template-built `/…?genreIds=1` string in the feature folder

## User Scenarios & Testing *(mandatory)*

### User Story 1 - The feed arrives in one fetch and grows as the reader scrolls (Priority: P1) 🎯 MVP

The reader opens For You and sees eight rows; scrolling toward the bottom brings six more at a time, ending with the end marker rather than a Load more button.

**Why this priority**: It is the ticket's headline — one fetched composed feed revealed client-side (`CONCLUSIONS.md` Q5; ticket *Wanted 1–2*).

**Independent Test**: `ForYouPage.test.tsx` stubs the rows response and asserts one request per mount, 8 rows first, +6 per reveal, the observer's `rootMargin`, the throttled-scroll fallback, one reveal per trigger, all rows under 8 with no skeleton, the skeleton row's `aria-hidden`, and the end marker appearing only when exhausted.

**Acceptance Scenarios**:

1. **Given** a rows response carrying twenty rows, **When** the page first paints, **Then** exactly `INITIAL_ROW_COUNT` (8) rows render and the rows endpoint has been called once.
2. **Given** the first eight rows, **When** the sentinel observer fires, **Then** six more rows render and the observer re-arms while rows remain.
3. **Given** the observer does not fire, **When** the throttled scroll listener sees the last visible row within `SENTINEL_MARGIN_PX` of the viewport, **Then** the same single reveal runs.
4. **Given** one reveal in flight, **When** both triggers fire, **Then** only one reveal happens.
5. **Given** a response with fewer than `INITIAL_ROW_COUNT` rows, **When** the page paints, **Then** every row renders, no skeleton renders, and the end marker follows the last row.
6. **Given** rows remain unrevealed, **When** the page renders, **Then** one `aria-hidden` skeleton row with no heading text follows the last visible row and stays out of the tab order.
7. **Given** every row revealed, **When** the page re-renders, **Then** the end marker shows `You've reached the end of your rows.` with an `Explore` link to `/explore`, and no skeleton row remains.
8. **Given** a mounted page, **When** the reader reveals rows or the window regains focus, **Then** no further rows request is issued, and a fresh mount is the only refetch.

---

### User Story 2 - Every row is titled, sized and paged like a Library row (Priority: P2)

Rows arrive named in the page's own words, cards are Library-sized, arrows page the row and hide at its ends, and a row the server can expand offers a filtered Library link.

**Why this priority**: It is the ticket's presentation contract — titles, card size, arrow behaviour, the `Rewatch` pill and `See all` (`CONCLUSIONS.md` Q6, Q7).

**Independent Test**: A formatter suite covers all twelve kinds, the plural map and its fallback; `MovieCarousel.test.tsx` proves row mode hides arrows at each end, sets the item width and omits its `<section>`, and that default mode is byte-identical; `ForYouPage.test.tsx` proves each heading, the pill, the `See all` href and count, region naming and arrow-key focus movement.

**Acceptance Scenarios**:

1. **Given** a row of each of the twelve kinds, **When** it renders, **Then** its `h2` reads the Q7 mapping for that kind with `{subject.name}` or `{subject.id}` filled from the contract.
2. **Given** an unmapped genre name, **When** a `genreToWatch` or `genreLoved` row renders, **Then** the title uses the `{name}s` fallback, and mapped genres use the plural map.
3. **Given** a long `subject.name`, **When** the heading renders, **Then** it wraps and is not truncated.
4. **Given** `row.rewatch` true, **When** the row renders, **Then** a `Rewatch` pill appears in that row and in no other.
5. **Given** `seeAll` non-null with a count and filter fields, **When** the row renders, **Then** `See all {count} →` links to the Library with a query built by the existing Library URL helper from those fields.
6. **Given** `seeAll` null, **When** the row renders, **Then** no `See all` link renders.
7. **Given** a row-mode carousel scrolled to its start, **When** it renders, **Then** only the forward arrow is present, and each item is `var(--library-grid-min)` wide.
8. **Given** a default-mode carousel, **When** it renders at either end, **Then** both arrows render and are disabled exactly as today.
9. **Given** a row region, **When** assistive technology reads the page, **Then** the row is one region named by its `h2`, the row-mode carousel contributes no second landmark, and its viewport stays `role="group"`.

---

### User Story 3 - Cards carry the badge and the evidence, and actions update in place (Priority: P3)

Cards show a watched `✓` and, where the server sends evidence, one clamped evidence line; acting on a card changes that card alone.

**Why this priority**: It is the ticket's card contract and its "updates in place, recomposed on the next visit" rule (`CONCLUSIONS.md` Q8, Q9).

**Independent Test**: `MovieCard.test.tsx` proves the two optional card additions, their accessible names, the clamped line and the unchanged output of every existing call shape; `MovieFeedbackActions.test.tsx` and `movieFeedbackStore.test.tsx` prove the two optional forwarding props, the default keying and that confirmed flags emit only on `outcome.ok === true`; `ForYouPage.test.tsx` proves the cache-write path leaves order, membership, item evidence, other occurrences and the request count untouched. The confirmed-save paths are named cases, not one generic assertion: a watched action success, a review action success, a failed save followed by a successful `retry`, a confirmed save whose legacy refresh reports a warning, a failed save that keeps cache and badge and offers `retry`, and the three silent paths (optimistic pending dispatch, failed save, `retryRefresh`).

**Acceptance Scenarios**:

1. **Given** a watched movie in a row, **When** its card renders, **Then** a top-right `✓` badge carries `role="img"` and `aria-label="Watched"`.
2. **Given** a non-becauseYouLiked row whose items carry no evidence, **When** its cards render, **Then** no evidence line renders on any of them.
3. **Given** a becauseYouLiked item whose server evidence is non-null, **When** its card renders, **Then** the evidence renders as one clamped line whose `title` holds the full text.
4. **Given** a card in a revealed row, **When** a watched action resolves with `outcome.ok === true`, **Then** `MovieFeedbackFlags` reach the page, only that `(row.key, item.movie.id)` occurrence's `items[].movie` is patched with `{ isWatched, review }` in the `['forYouRows']` cache, the badge may appear, and the row keeps its order, its card count and its position; **And Given** the same starting point, **When** a review action (`like`, `dislike` or `clearReview`) resolves with `outcome.ok === true`, **Then** the same single-occurrence patch and order hold with the review field changed. A confirmed save whose legacy refresh reports a warning still emits the flags and still patches only that occurrence, and the legacy refresh stays distinct from the rows query.
5. **Given** any card action, **When** it completes, **Then** no rows request is issued, no `invalidateQueries` or refetch of `['forYouRows']` runs, and no row is removed or recomposed; the legacy `['browseMovies']`, `['forYou']`, details and related invalidations still run as they do today.
6. **Given** a card action whose save fails, **When** the failure resolves, **Then** the row cache and the badge keep their pre-action state, no `MovieFeedbackFlags` emit, and the card's existing error and `retry` behaviour is unchanged; a `retry` that then succeeds emits the flags once and patches the one occurrence, and a refresh-only retry that resolves does not emit.
7. **Given** the Library grid and the details page Related row, **When** they render cards, **Then** their output is unchanged by these additions.

---

### User Story 4 - Nothing that already works regresses, and the old paging is gone (Priority: P2)

Loading, error, retry and both empty states keep DEV-538's words; the old grouping, Load more, Replace, slice fetch and unused hook are gone; the page keeps its navigation.

**Why this priority**: The ticket's *Wanted 6–7* preserve the state copy and remove the old paging, and Q10 overruled any new wording (`CONCLUSIONS.md` Q10).

**Independent Test**: The existing For You and navigation suites run as regressions, with the grouping, paging and replacement cases deleted alongside the code they covered; a copy assertion pins each preserved string.

**Acceptance Scenarios**:

1. **Given** a pending first request, **When** the page renders, **Then** it shows `Loading recommendations` exactly.
2. **Given** a failed request, **When** the page renders, **Then** it shows `Could not load recommendations.` with a `Retry` control and no partial feed.
3. **Given** `hasSeeds` false, **When** the request succeeds with no rows, **Then** the page shows `No recommendations yet. Mark movies as watched or liked to get some.` and no end marker or `Explore` link.
4. **Given** `hasSeeds` true and no rows, **When** the request succeeds, **Then** the page shows `No recommendations closely match the movies you have liked, watched, or added to your watchlist yet.` with the existing `Browse the library` link and no `Explore` link.
5. **Given** the delivered page, **When** the code and tests are inspected, **Then** `groupForYou`, `MORE_FOR_YOU_LABEL`, Load more, Replace, `fetchForYouSlice` and `useForYou` are absent, `forYouGrouping.ts` is deleted with its tests and imports, and `ForYouPage.tsx` still imports no removed API.
6. **Given** the For You navigation entry, **When** the reader uses it, **Then** it behaves as it does today and `App.tsx` is unedited.

### Edge Cases

- **Fewer than 8 rows**: every row shows, no skeleton, and the end marker follows immediately.
- **Exactly 8 rows**: no skeleton, end marker on first paint.
- **Zero rows with `hasSeeds` false**: the "no recommendations yet" copy, no end marker, no `Explore` link.
- **Zero rows with `hasSeeds` true**: the "no closely matching movies" copy plus the existing `Browse the library` link, no end marker, no `Explore` link.
- **Fetch error**: one error line, one `Retry`, no partial feed.
- **Reveal at the last row**: the sentinel observer stops re-arming and the skeleton row unmounts.
- **Both reveal triggers in one frame**: one reveal, never two.
- **`seeAll` null**: no link, so no empty query string.
- **Unmapped genre**: `{name}s` fallback, and the copy still passes the vocabulary check.
- **Very long `subject.name`**: the heading wraps; nothing truncates it.
- **Subject-interpolating kind**: the frozen contract supplies a non-null subject for the kinds whose title reads `{subject.name}` or `{subject.id}` (`brief.md` Dependencies 1); the formatter introduces no fallback copy for a null subject, since that would be a contract defect rather than a web state and no such copy is ruled.
- **Watched action on an already-visible card**: the badge appears in place; the row neither moves nor drops the card.
- **Failed save**: the cached row and the badge keep their pre-action state, no confirmed flags emit, and the card's existing error and `retry` remain; a `retry` that then succeeds emits the flags once and patches only that occurrence.
- **A film appearing in two rows**: pressing an action on the later occurrence leaves the earlier occurrence's movie fields and shared feedback state untouched in this feed, and changes only the triggered occurrence's `isWatched` and `review`.
- **Action on an occurrence that is no longer in the cache**: the write is skipped, and no request, invalidation or recomposition follows.
- **Focus at the end of a row after a page step**: if no new card becomes fully visible, focus stays where it was.
- **Reduced motion**: nothing changes; no animation is added (`CONCLUSIONS.md` Q5).

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: `ForYouPage` MUST fetch `GET /api/recommendations/rows` exactly once per mount, under the query key `['forYouRows']`, and MUST consume the generated TypeScript types from `web/src/api/types.ts`. A hand-rolled row, item or envelope type in web code is a defect (`CONCLUSIONS.md` Q2, Q3).
- **FR-002**: The rows query MUST use `staleTime: Infinity`, `refetchOnWindowFocus: false` and `refetchOnMount: 'always'`, so no focus or mid-scroll refetch occurs and a fresh mount is the ticket's "next visit" (`CONCLUSIONS.md` Q5, Q9).
- **FR-003**: `web/src/features/for-you/forYouReveal.ts` MUST carry `INITIAL_ROW_COUNT = 8`, `REVEAL_STEP = 6`, `SENTINEL_MARGIN_PX = 600` and `SCROLL_THROTTLE_MS = 200`, and tests MUST import those constants rather than literals. The 8, 6 and 600 values are ticket-fixed; only the throttle is `[assumed]` (`CONCLUSIONS.md` Q5; `ASSUMPTIONS.md` A1).
- **FR-004**: One idempotent reveal path MUST serve both the sentinel `IntersectionObserver` with `rootMargin: '0px 0px 600px 0px'` and the throttled-scroll fallback that compares the sentinel position against the viewport plus the margin, and the observer MUST re-arm after each reveal while unrevealed rows remain (`CONCLUSIONS.md` Q5).
- **FR-005**: Under eight rows the page MUST render every row with no skeleton and the end marker immediately when the feed is exhausted (`CONCLUSIONS.md` Q5).
- **FR-006**: Exactly one skeleton row, `aria-hidden`, carrying no heading text, MUST render below the last revealed row only while unrevealed rows remain, MUST disappear once the feed is exhausted, and MUST stay out of the tab order (`CONCLUSIONS.md` Q5, Q11).
- **FR-007**: The reveal MUST be local page state and MUST NEVER issue a request; no reveal, focus or card action may refetch the feed (`CONCLUSIONS.md` Q5, Q9).
- **FR-008**: The page MUST render one region per server row, named by its `h2`, in server order, with rows 2.25 rem apart and that spacing declared in `web/src/features/for-you/ForYouPage.css` (`CONCLUSIONS.md` Q6).
- **FR-009**: One exhaustive `formatRowTitle(row)` MUST map the twelve kinds: `series` → "Next in a series"; `becauseYouLiked` → "Because you liked {subject.name}"; `recent` → "Recently added"; `short` → "Under 100 minutes"; `genreToWatch` → "{genre plural} to watch"; `highlyRated` → "Highly rated, not seen yet"; `romcomsLoved` → "Rom-coms you loved"; `genreLoved` → "{genre plural} you loved"; `director` → "More from {subject.name}"; `actor` → "{subject.name} films"; `highestRated` → "Your highest rated"; `decadeLoved` → "{subject.id}s favourites" (`CONCLUSIONS.md` Q7).
- **FR-010**: Genre plurals MUST come from one web `GENRE_PLURALS` map, with `{name}s` used only for an unmapped genre; a long `subject.name` MUST wrap and MUST NOT be truncated; all new copy MUST pass `check:vocabulary` (`CONCLUSIONS.md` Q7; `ASSUMPTIONS.md` A2, A3).
- **FR-011**: A `Rewatch` pill MUST render in a row exactly when `row.rewatch` is true (`CONCLUSIONS.md` Q7).
- **FR-012**: `See all {count} →` MUST render only when the contract's `seeAll` is non-null, where `{count}` is the contract's `seeAll.count`, and its href MUST be built by the existing Library URL helper in `web/src/features/library/filterQuery.ts` (`toUrlQuery`) from the `seeAll` filter fields the contract carries. No hand-assembled query string may be introduced (`CONCLUSIONS.md` Q7).
- **FR-013**: `MovieCarousel` MUST gain only `variant?: 'default' | 'row'`, defaulting to `'default'`. In `'row'` mode an arrow MUST render only while that direction can page and MUST be absent at that end; in `'default'` mode both arrows MUST render and stay disabled at each end exactly as today (`CONCLUSIONS.md` Q6).
- **FR-014**: In `'row'` mode the carousel MUST omit its own `<section>`, so the For You row is the sole region named by its `h2`, while the carousel viewport keeps `role="group"` and MUST NOT name a second landmark. Row items MUST take `width: var(--library-grid-min)`. `web/src/index.css` and `web/src/library/library.css` MUST NOT be edited (`CONCLUSIONS.md` Q6).
- **FR-015**: `MovieCard` MUST gain exactly four optional props in two distinct pairs, each pair absent by default. The display pair is the grill's own two additions — `watched?: boolean` (from the item movie's `isWatched`) and the sibling `evidenceLine?: string | null` fed by the row item's `evidence` string — and it renders the badge and the evidence line. The feedback pair is the Q8 amendment's two props, `feedbackScopeKey?: string` and `onFeedbackSaved?: (flags: MovieFeedbackFlags) => void`, forwarded through `MovieFeedbackActions` to `movieFeedbackStore`, `undefined` by default so every existing call site keeps identical keying and behaviour. Both pairs are additive, so the Library grid, the details page Related row and every existing card call shape render unchanged, and the envelope is only the ticket's `Where it lands` table plus the tests and imports its named changes orphan, the single Q7 `vocabulary-check.json` exception and the four Q9 files (`spec.md` FR-024, SC-010). The existing array-valued `evidence?: ReadonlyArray<RecommendationEvidence>` prop (`web/src/library/MovieCard.tsx:40`) and its rendering MUST stay exactly as declared, and `web/src/features/movie-details/RelatedMovies.tsx` plus its stylesheet MUST NOT be edited. Ruling R1 supersedes the literal prop name in `CONCLUSIONS.md` Q8's first bullet while keeping that bullet's intent, and it rejects widening `evidence` into a union, wrapping the card from `ForYouPage`, and reusing the array prop for the single string (`brief.md` Ruling R1; `CONCLUSIONS.md` Q8; `docs/adr/0060-for-you-rows-client-reveal.md`). The feedback pair is the only addition the Q8 amendment authorizes, and `web/src/library/movieFeedback.ts` stays untouched (`CONCLUSIONS.md` Q8 amendment, Q9 amendment).
- **FR-016**: The watched badge MUST render top right over the poster as a `✓` glyph with `role="img"` and `aria-label="Watched"`, so the name is exposed; a bare generic element with an `aria-label` is insufficient (`CONCLUSIONS.md` Q8).
- **FR-017**: `evidenceLine` MUST render as one clamped line under the card title with a `title` attribute carrying the full text, styled by a new `.movie-card-evidence-line` rule in `web/src/features/for-you/ForYouPage.css`, and MUST render only where the server supplies a non-null, non-empty value — nothing for `undefined`, `null` or the empty string. The array prop's `.movie-card-evidence` rule MUST NOT be edited or reused, and no web-side kind check or invented value may be introduced (`brief.md` Ruling R1; `CONCLUSIONS.md` Q8; `ASSUMPTIONS.md` A4).
- **FR-018**: A For You card MUST offer only the Library card's existing watched and review mutations — `markWatched`, `unmarkWatched`, `like`, `dislike`, `clearReview` and the failed-save `retry` — and `watchlist` and `not-interested` MUST NOT appear as card feedback actions, with no new control added (`CONCLUSIONS.md` Q9 amendment; `recon-DEV-603` §§1, 2). Three baselines are distinct and MUST NOT be conflated: `movieFeedback.ts` already returns `{ ok, status }` outcomes for the save itself (`recon-DEV-603` §1); the store already reconciles after a successful save by clearing pending and error, keeping the optimistic flags and triggering its legacy refresh (`:231-243`), and returns `void` from its UI callbacks; and the opt-in confirmed-save notification to the page is new work delivered by `tasks.md` T013 and T014. `movieFeedbackStore` MUST emit confirmed `MovieFeedbackFlags` (`{ isWatched: boolean, review: 'none' | 'liked' | 'disliked' }`, matching `MovieSummaryResponse.isWatched` and `MovieSummaryResponse.review`) through `onFeedbackSaved` **only** after `movieFeedback.ts` resolves `outcome.ok === true` — an initial click or a failed-save `retry` — and MUST NOT emit on an optimistic pending dispatch, on a failed save, or on `retryRefresh`. `ForYouPage` MUST pass a deterministic per-occurrence `feedbackScopeKey` of `(row.key, item.movie.id)`, and the store MUST key its per-card state by it while still using `movieId` for HTTP requests and the legacy `refreshTargets` (`CONCLUSIONS.md` Q9 amendment). On confirmed success the page MUST patch only `{ isWatched, review }` on the matching occurrence's `items[].movie` in the `['forYouRows']` cache and skip the write when that occurrence is absent; no `invalidateQueries` or refetch of `['forYouRows']`, no reorder, no row removal and no recomposition may occur; a watched action MAY add the badge in place; a failed save MUST preserve the cached row entry and the badge and keep the card's existing error and `retry` behaviour; and the legacy `['browseMovies']`, `['forYou']`, details and related invalidations and the feedback save request itself remain untouched and are never counted as rows requests (`CONCLUSIONS.md` Q9 amendment).
- **FR-019**: The page MUST keep DEV-538's copy verbatim: loading `Loading recommendations`; error `Could not load recommendations.` with `Retry` and no partial feed; empty `No recommendations yet. Mark movies as watched or liked to get some.`; empty `No recommendations closely match the movies you have liked, watched, or added to your watchlist yet.` with the existing `Browse the library` link. Neither empty state may carry an `Explore` link (`CONCLUSIONS.md` Q10).
- **FR-020**: The end marker MUST show `You've reached the end of your rows.` plus an `Explore` link to `/explore`, unconditionally and with no flag or 404 fallback, only after at least one row has rendered and only when the feed is exhausted, and it MUST stay in normal tab order (`CONCLUSIONS.md` Q4, Q10; `ASSUMPTIONS.md` A5 for the link label only).
- **FR-021**: In row mode `ArrowLeft`/`ArrowRight` MUST page the carousel and then move focus to the first card that becomes fully visible in that direction; if no new card becomes fully visible, focus MUST NOT move. No roving `tabindex`, no new keyboard shortcut and no focus trap may be added (`CONCLUSIONS.md` Q11).
- **FR-022**: `groupForYou`, `MORE_FOR_YOU_LABEL`, Load more, Replace, `fetchForYouSlice` and the unused `useForYou` MUST be removed, and `web/src/features/for-you/forYouGrouping.ts` MUST be deleted together with its tests and the imports it orphaned. Deletion is authorized by ticket *Wanted 7* (`CONCLUSIONS.md` Q2, Q1).
- **FR-023**: No route, DTO field set, HTTP status code, `web/src/api/openapi.json` or `web/src/api/types.ts` change may appear in the diff; the ticket is consumer-only (`CONCLUSIONS.md` Q2, Q3).
- **FR-024**: No new npm or NuGet dependency, project, top-level folder, architectural layer or state-management library, database schema change, `Features:LocalPlay` change, secret handling or `Process.Start` use may be introduced, and `web/src/App.tsx`, `web/src/index.css`, `web/src/library/library.css`, `web/src/mocks/handlers.ts` and `OutsideLibrarySection.*` MUST NOT be edited (`CONCLUSIONS.md` Q2). One envelope governs the whole diff: the ticket's `Where it lands` table, the tests and imports orphaned by the changes that table names, the single `vocabulary-check.json` exception Q7's amendment authorizes, and the four Q9 files limited to occurrence scoping and the confirmed-save handoff. The vocabulary exception is the only config edit: one entry under the banned `Watch` entry, scoped to `web/src/features/for-you/forYouRowTitle.ts` with the phrase `to watch` and the reason Q7's amendment records, changing no copy (`CONCLUSIONS.md` Q7 amendment; ticket *Wanted 4*). The four Q9 files are `web/src/library/MovieFeedbackActions.tsx`, `web/src/library/MovieFeedbackActions.test.tsx`, `web/src/library/movieFeedbackStore.ts` and `web/src/library/movieFeedbackStore.test.tsx`, authorized by charter §2.3 item 6 strictly for the optional scoping props and the confirmed-save handoff and for nothing else. `web/src/library/movieFeedback.ts`, `web/src/library/movieFeedback.test.ts` and every Q2 read-only surface MUST remain untouched (`CONCLUSIONS.md` Q9 amendment; ticket *Wanted 5* and *Done when*).
- **FR-025**: Production work MUST NOT begin before DEV-600 merges and `web/src/api/openapi.json` and `web/src/api/types.ts` are regenerated on `main`, nor before DEV-602 has landed `/explore` and this branch has rebased on it. At pickup both MUST be re-verified against the frozen contract; a changed DEV-600 wire contract is a drift check, and it becomes `blocked: structural` only if it would alter this ticket's delivery (`CONCLUSIONS.md` Q3, Q4).
- **FR-026**: Verification MUST be the `web-implement` envelope only: `npm run lint` (`check:vocabulary`, `check:api`, ESLint `--max-warnings 0`, Prettier), `npm test`, the web build, and the updated `web/e2e/for-you-review.e2e.ts`. No .NET gate applies to a web-only diff; a C# file in the diff is a drift check. A scope-empty `SKIPPED` is never reported as PASS (`CONCLUSIONS.md` Q12).
- **FR-027**: `web/e2e/for-you-review.e2e.ts` MUST cover the reveal to the end marker and its `Explore` link, and its Load more and Replace journeys MUST be deleted with the controls they exercise (`brief.md` Files touched; `CONCLUSIONS.md` Q12).
- **FR-028**: Desktop and phone before/after screenshots from the built app MUST be captured and attached to the delivery PR; they are delivery evidence, not a design gate (`CONCLUSIONS.md` Q12).
- **FR-029**: Exactly one ADR MUST record this size L decision — one unpaged composed feed, client-side reveal, web-formatted titles, superseding DEV-538's page layout while composition stays DEV-600's. That ADR is [ADR 0060 — Render the For You feed as one composed rows request with client-side reveal](../../docs/adr/0060-for-you-rows-client-reveal.md), drafted by Keel under the number the Conductor claimed. `docs/adr/0060-for-you-rows-client-reveal.md` is the delivery's decision record and MUST NOT be edited by this ticket's implementation; 0059 MUST NOT be assumed (`CONCLUSIONS.md` Q12; `brief.md` Ruling R1; `recon-DEV-603:21–25`).
- **FR-030**: The review MUST be capped at two rounds with up to two fix commits per round; a third fix commit in one round blocks, and new third-round findings go to owner review on the PR. Delivery requires all three axis reports (Sentry, Ledger, Compass), and every verified in-scope finding needs fix evidence or an allowed disposition with rationale (`CONCLUSIONS.md` Q1; `brief.md` Closing bar).
- **FR-031**: No explanatory comment may be introduced; only the three repository exemptions apply — AAA test headers, intentional empty-block justifications, and narrowly scoped warning suppressions (`AGENTS.md` Non-negotiables).

### Key Entities *(include if feature involves data)*

- **Rows envelope**: `hasSeeds` plus an ordered `rows[]` from DEV-600; the page's only data source.
- **Composed row**: `key`, one of twelve `kind` values, `rewatch`, optional `subject`, optional `seeAll` filter fields, ordered `items[]`.
- **Row item**: one `movie` (the existing `MovieSummaryResponse`) plus an optional `evidence` string.
- **Reveal state**: the revealed row count derived from the constants and the number of reveals, plus the in-flight guard and the observer's armed state.
- **Card action result**: the confirmed `MovieFeedbackFlags` the store emits for one occurrence once the save resolves `outcome.ok === true`, which patch only `isWatched` and `review` on that occurrence's `items[].movie`.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: A twenty-row response renders 8 rows on first paint, 14 after one reveal, and 20 after two, with the end marker `You've reached the end of your rows.` and no skeleton row present from that point on; a further trigger reveals nothing new and each trigger produces exactly one reveal.
- **SC-002**: Exactly one rows request is issued per mount; revealing rows, restoring window focus and completing a card action each issue zero additional rows requests, and the feedback save request plus the legacy refreshes are neither rows requests nor a rows invalidation or refetch.
- **SC-003**: Every one of the twelve kinds renders its Q7 title, an unmapped genre renders `{name}s`, and a long subject name renders without truncation.
- **SC-004**: `Rewatch` appears only in rewatch rows; `See all {count} →` appears only when `seeAll` is non-null and its href equals the Library helper's output for those filter fields.
- **SC-005**: Row cards measure `var(--library-grid-min)`; a row-mode arrow is absent at an end it cannot page past, and a default-mode carousel keeps both arrows disabled at both ends.
- **SC-006**: A watched card exposes a `✓` image named `Watched`; evidence renders as one clamped line with the full text in its `title` exactly where the item carries a non-null, non-empty `evidence`, and nothing where it does not.
- **SC-007**: After any card action the affected occurrence alone changes — only its `isWatched` and `review` are patched — while the row's order, card count and position, its item evidence and any other occurrence of the same film are unchanged, a failed save leaves the cached card and badge as they were, and no rows request or rows invalidation is issued. The same film present under two row keys changes only the occurrence the action was triggered on, and a fresh visit renders the recomposed feed.
- **SC-008**: Each row is one region named by its `h2`, the row-mode carousel contributes no second landmark, skeletons are `aria-hidden`, and `ArrowRight` then `ArrowLeft` page the row and move focus to a newly visible card when one exists.
- **SC-009**: The preserved loading, error, retry and both empty strings render verbatim, neither empty state carries an `Explore` link, and the end marker carries it only when exhausted.
- **SC-010**: `groupForYou`, `MORE_FOR_YOU_LABEL`, Load more, Replace, `fetchForYouSlice` and `useForYou` are absent from the delivery head, `forYouGrouping.ts` is deleted, and the diff matches one envelope: the ticket's `Where it lands` table plus the tests and imports those named changes orphan, the single `vocabulary-check.json` entry Q7's amendment names (scoped to `web/src/features/for-you/forYouRowTitle.ts`, phrase `to watch`, no copy change) and the four Q9 files `web/src/library/MovieFeedbackActions.tsx`, `web/src/library/MovieFeedbackActions.test.tsx`, `web/src/library/movieFeedbackStore.ts` and `web/src/library/movieFeedbackStore.test.tsx`, limited to occurrence scoping and the confirmed-save handoff (`CONCLUSIONS.md` Q7 amendment, Q9 amendment). `movieFeedback.ts` and `movieFeedback.test.ts` are absent from the diff.
- **SC-011**: `npm run lint`, `npm test`, the web build and the updated e2e pass on the delivery head, with each command and exit code recorded; any scope-empty result is reported with the pipeline's skip vocabulary and never as a pass.
- **SC-012**: Desktop and phone before/after screenshots are attached to the PR, and ADR 0060 records the decision with the Conductor-assigned number.
- **SC-013**: At the closing bar there are zero open in-scope Critical, High, Medium or Low findings, each closed with evidence or an allowed disposition with rationale, with the three axis reports present.

## Assumptions

- Presentation taste items are exactly `ASSUMPTIONS.md` A1–A5: the 200 ms scroll throttle; the concrete `GENRE_PLURALS` entries with the `{name}s` fallback; the untruncated heading; the single-line clamp plus `title` attribute; the `Explore` link label. Ticket-fixed values carry no `[assumed]` tag (`CONCLUSIONS.md` Q5, Q7, Q8, Q10).
- Baseline facts observed at `424e225f3fd9eea3a95c816081c578542325c160` and carried as given, not assumed: `web/src/library/movieFeedback.ts:17-20` returns `{ ok: boolean; status: number }` rather than a movie; `web/src/library/movieFeedbackStore.ts:185-211` dispatches optimistically and marks the card pending before awaiting the save, `:231-243` reconciles a successful save by clearing pending and error while keeping the optimistic flags and triggering the legacy refresh, and its UI callbacks return `void`. The existing outcome/status response, the current store reconciliation and the new opt-in `onFeedbackSaved` notification are three distinct things, and the notification is new work in `tasks.md` T013–T014, which is why the handoff carries `MovieFeedbackFlags` instead of a full response (`CONCLUSIONS.md` Q9 amendment; `recon-DEV-603` §§1, 2). `ForYouPage.tsx` fetches a ranked slice and groups it (`recon-DEV-603:10`); `web/src/ui/MovieCarousel.tsx` renders `<section aria-label>` around a focusable `role="group"` viewport and disables its arrows at each end (`:116`, `:131-146`); `web/src/library/MovieCard.tsx` already carries an array-valued `evidence` prop (`:40`) used by `web/src/features/movie-details/RelatedMovies.tsx:103`; `web/src/features/library/filterQuery.ts:560` exports the `toUrlQuery` Library helper; `web/e2e/for-you-review.e2e.ts` today asserts the grouped rows, Load more and Replace journeys. `web/src/mocks/handlers.ts:49` mocks the retired `for-you` route and is not edited.
- The card's single evidence line is the sibling `evidenceLine?: string | null` prop and the existing array `evidence` prop is untouched, per **Ruling R1** (`brief.md` Ruling R1; ADR 0060). `spec.md`, `plan.md`, `tasks.md` and the checklists cite R1 instead of carrying the `needs decision:` this drafting round raised; the rejected alternatives in R1 are recorded in FR-015 so the shape is not re-litigated at review.
- Standing gate semantics are preserved: a gate that could not run has not passed, and `SKIPPED` / `SKIP` / `Could not run` are never folded into a green verdict.
