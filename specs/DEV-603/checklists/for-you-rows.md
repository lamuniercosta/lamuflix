# For You rows Checklist: one fetched composed feed, revealed locally at Library card size

**Purpose**: Judgment items for the For You rows delivery — what a reviewer must be able to answer from the diff and the PR evidence before merge
**Created**: 2026-12-12
**Feature**: [specs/DEV-603/spec.md](../spec.md), [plan.md](../plan.md), [tasks.md](../tasks.md)

**Readiness vs runtime**: these items are **acceptance judgments** made on the delivery head, not claims made while drafting.

## Reveal

- [ ] CHK001 `forYouReveal.ts` exists with `INITIAL_ROW_COUNT = 8`, `REVEAL_STEP = 6`, `SENTINEL_MARGIN_PX = 600` and `SCROLL_THROTTLE_MS = 200`, and no test uses a bare literal for any of them.
- [ ] CHK002 A twenty-row response renders 8 rows, then 14, then 20 with the end marker and no skeleton already present; a further trigger adds nothing; each trigger produces exactly one reveal.
- [ ] CHK003 The observer uses `rootMargin '0px 0px 600px 0px'` and re-arms after each reveal; the throttled-scroll fallback reaches the same single reveal path.
- [ ] CHK004 A response shorter than 8 rows renders every row with no skeleton and the end marker immediately; exactly 8 behaves the same.
- [ ] CHK005 Exactly one `aria-hidden` skeleton row with no heading text renders while unrevealed rows remain, disappears once the feed is exhausted, and is out of the tab order; the observer's re-arming stops at the same point.

## Requests

- [ ] CHK006 One rows request per mount, and zero requests on reveal, on window focus and on any card action.
- [ ] CHK007 The query carries `staleTime: Infinity`, `refetchOnWindowFocus: false` and `refetchOnMount: 'always'`, and a fresh mount is the only refetch.
- [ ] CHK008 No hand-rolled row, item or envelope type exists anywhere in `web/`; everything is typed from `web/src/api/types.ts`.

## Titles and row chrome

- [ ] CHK009 Every one of the twelve kinds renders its Q7 title, both `{subject.name}` and `{subject.id}` forms included.
- [ ] CHK010 The plural map covers the mapped genres, an unmapped genre renders `{name}s`, and a long subject name wraps without truncation.
- [ ] CHK011 `Rewatch` renders exactly in rows whose `rewatch` is true.
- [ ] CHK012 `See all {count} →` renders exactly when `seeAll` is non-null, and its href equals the existing Library helper's output for the contract's filter fields — no assembled query string.
- [ ] CHK013 Every new string passes `check:vocabulary` without weakening the checker, the single Q7-amendment `vocabulary-check.json` exception aside; the banned list and every other entry are unchanged.

## Geometry and semantics

- [ ] CHK014 Row items measure `var(--library-grid-min)` and neither `index.css` nor `library.css` is in the diff.
- [ ] CHK015 In row mode an arrow is absent at an end it cannot page past, and its default-mode counterpart still renders disabled at both ends with unchanged output.
- [ ] CHK016 Each row is one region named by its `h2`, the row-mode carousel adds no second landmark, and its viewport keeps `role="group"`.
- [ ] CHK017 `ArrowRight` then `ArrowLeft` page the row and move focus to a card that newly becomes fully visible; when none does, focus stays.

## Cards

- [ ] CHK018 The watched badge renders top right as a `✓` with `role="img"` and `aria-label="Watched"`, verified through its accessible name.
- [ ] CHK019 `evidenceLine` renders as exactly one clamped line whose `title` carries the full text, renders nothing for `undefined`, `null` or an empty string on any row, and is styled by a new `.movie-card-evidence-line` rule in `ForYouPage.css`; the assertion is data-driven, never a read of `row.kind`, with `becauseYouLiked`-only expectations living in fixture data.
- [ ] CHK020 The array-valued `evidence` prop and its `.movie-card-evidence` rendering are unchanged, the Library grid and the details page Related row render as before, and `RelatedMovies.tsx` and `RelatedMovies.css` are absent from the diff (`brief.md` Ruling R1).
- [ ] CHK021 Every pre-existing `MovieCard` call shape renders unchanged, proven by parity assertions in `MovieCard.test.tsx`.
- [ ] CHK022 The rejected shapes did not reappear: no union on `evidence`, no wrapper element rendered by `ForYouPage`, and no one-element array reuse of the array prop (`brief.md` Ruling R1).

## In-place actions

- [ ] CHK023 The card offers only `markWatched`, `unmarkWatched`, `like`, `dislike`, `clearReview` and the failed-save `retry` — no watchlist or not-interested control — and on `outcome.ok === true` the store emits `MovieFeedbackFlags` `{ isWatched, review }` through `onFeedbackSaved`, patching only those two fields on the one `(row.key, item.movie.id)` occurrence in the `['forYouRows']` cache. Each path is asserted on its own, never as one generic success case: a watched action success, a review action success, a failed save then a successful `retry`, a confirmed save whose legacy refresh reports a warning, and a failed save that keeps cache and badge and offers `retry`; and no flags emit on an optimistic pending dispatch, on a failed save, or on `retryRefresh`.
- [ ] CHK024 No `invalidateQueries` or refetch of `['forYouRows']`, no reorder, no row removal and no recomposition occurs on any action; a watched action adds the badge in place; a failed save keeps the cached card and badge with the existing error and `retry`; each named path — watched success, review success, failed-save retry success, confirmed save with a legacy refresh warning, failed save — records zero extra rows requests and no rows invalidation of its own; a confirmed save for an occurrence no longer in the cache skips the write with no request; and the same movie ID under two row keys changes only the triggered occurrence, with the later occurrence's pressed, pending and error state scoping the change, the other occurrence, order, count, positions and item evidence stable, and a fresh visit rendering the recomposed feed.

## Preserved copy and removals

- [ ] CHK025 `Loading recommendations` and `Could not load recommendations.` with `Retry` and no partial feed render verbatim.
- [ ] CHK026 Both DEV-538 empty messages render verbatim, `Browse the library` is retained, and neither empty state carries an `Explore` link.
- [ ] CHK027 The end marker carries `You've reached the end of your rows.` and an `Explore` link to `/explore` only when exhausted, with no flag or 404 fallback.
- [ ] CHK028 `groupForYou`, `MORE_FOR_YOU_LABEL`, Load more, Replace, `fetchForYouSlice` and `useForYou` are absent, `forYouGrouping.ts` is deleted, and every deleted test case is recorded against the behaviour it covered.

## Envelope and contract

- [ ] CHK029 The diff contains no file outside the ticket's `Where it lands` table plus orphaned tests and imports, the two exceptions being the single `vocabulary-check.json` entry `spec.md` SC-010 and FR-024 authorize (scoped to `forYouRowTitle.ts`, phrase `to watch`, Q7-amendment reason, changing no copy) and the four Q9-amendment files `MovieFeedbackActions.tsx`, `MovieFeedbackActions.test.tsx`, `movieFeedbackStore.ts` and `movieFeedbackStore.test.tsx` (optional scoping props and the confirmed-save handoff only); `App.tsx`, `index.css`, `library.css`, `mocks/handlers.ts`, `movieFeedback.ts`, `movieFeedback.test.ts` and `OutsideLibrarySection.*` are untouched.
- [ ] CHK030 `web/src/api/openapi.json` and `web/src/api/types.ts` are unedited, and the landed rows shape matches the DEV-600 frozen contract as re-verified at pickup.
- [ ] CHK031 No dependency, project, layer, state library, schema, route, DTO field, status code, `Features:LocalPlay`, secret or `Process.Start` change appears.

## Evidence and closing bar

- [ ] CHK032 `npm run lint`, `npm test`, the web build and `npm run e2e` each pass with the command and exit code recorded, and any scope-empty or unrunnable gate is reported with the pipeline's vocabulary rather than as pass.
- [ ] CHK033 The three SMOKE cases run in `web/e2e/for-you-review.e2e.ts` against the assembled app, and the Load more and Replace journeys are gone with their controls.
- [ ] CHK034 Desktop and phone before/after screenshots are attached to the PR, and [ADR 0060](../../../docs/adr/0060-for-you-rows-client-reveal.md) records the decision with the Conductor-assigned number.
- [ ] CHK035 Every in-scope Critical, High, Medium and Low finding is closed with evidence or an allowed disposition with rationale, within two review rounds and two fix commits per round.

## Notes

- Items are numbered for reference; a `-` in the PR body records an allowed disposition with its rationale rather than a silent skip.
- Drafting iteration 2 (2026-12-12): the card Items group now reflects **Ruling R1** — sibling `evidenceLine` prop, array `evidence` untouched, `RelatedMovies` outside the diff — and cites [ADR 0060](../../../docs/adr/0060-for-you-rows-client-reveal.md).
- Challenge-fix iteration 3 (2026-12-12): CHK023/CHK024 now reflect the **Q8/Q9 amendments** (confirmed `MovieFeedbackFlags`, the watched and review action set, per-occurrence `feedbackScopeKey`, the duplicate-film regression, the failed-save and retry paths), CHK005 and CHK029 carry the agreed wording and envelope, and every item cites `CONCLUSIONS.md` Q8 amendment / Q9 amendment.
- Challenge-fix iteration 4 (2026-12-12): CHK023/CHK024 now name the per-path matrix (watched success, review success, failed-save retry success, confirmed save with a legacy refresh warning, failed save, and the three silent paths), the absent-occurrence skip and the scoped pressed/pending/error assertion for the later duplicate, all under `CONCLUSIONS.md` Q8 amendment / Q9 amendment.
- This checklist judges acceptance only; drafting readiness is `checklists/requirements.md`.
