# Implementation Plan: For You rows — one fetched composed feed, revealed locally at Library card size

**Branch**: `feature/603-spec` | **Date**: 2026-12-12 | **Spec**: `F:/Dev/LamuFlix.worktrees/feature-603-spec/specs/DEV-603/spec.md`

**Input**: Feature specification at `F:/Dev/LamuFlix.worktrees/feature-603-spec/specs/DEV-603/spec.md`, grounded in `specs/DEV-603/brief.md` (Plan decisions 1–9, Files touched, Test strategy, Gate expectations), `specs/DEV-603/CONCLUSIONS.md` (Q1–Q12), `specs/DEV-603/ASSUMPTIONS.md` (A1–A5), the `DEV-603` and `recon-DEV-603` notes, and `specs/PRODUCT.md`.

## Summary

Replace the paged, client-grouped For You page with one fetched composed feed. `ForYouPage` calls `GET /api/recommendations/rows` once per mount under `['forYouRows']` with `staleTime: Infinity`, `refetchOnWindowFocus: false` and `refetchOnMount: 'always'`, and renders the server's rows in order, revealing them locally: `INITIAL_ROW_COUNT = 8`, then `REVEAL_STEP = 6` per sentinel reveal at `SENTINEL_MARGIN_PX = 600`, served by one idempotent reveal path shared by an `IntersectionObserver` (`rootMargin: '0px 0px 600px 0px'`) and a `SCROLL_THROTTLE_MS = 200` throttled-scroll fallback, re-armed after each reveal while unrevealed rows remain and stopped at exhaustion, with one `aria-hidden` skeleton row and an end marker carrying `You've reached the end of your rows.` and an `Explore` link. Each row renders an `h2` from one exhaustive `formatRowTitle` over the contract's twelve kinds, a `Rewatch` pill when `row.rewatch`, and `See all {count} →` when `seeAll` is non-null, whose href comes from the existing Library URL helper. `MovieCarousel` gains only `variant?: 'default' | 'row'`: row mode hides an arrow that cannot page, sizes items at `var(--library-grid-min)` and omits its own `<section>`, while default mode keeps today's disabled arrows byte-identically. `MovieCard` gains the grilled watched flag and the sibling `evidenceLine?: string | null` single evidence line, both absent by default, with its existing array-valued `evidence` prop untouched (`brief.md` Ruling R1). Card actions stay the Library card's existing watched and review mutations (`markWatched`, `unmarkWatched`, `like`, `dislike`, `clearReview`, plus the failed-save `retry`); on a confirmed `outcome.ok === true` the store emits `MovieFeedbackFlags` `{ isWatched, review }` through the opt-in `onFeedbackSaved` callback, and the page — which passes a per-occurrence `feedbackScopeKey` of `(row.key, item.movie.id)` — patches only `{ isWatched, review }` on that one `items[].movie` in the `['forYouRows']` cache, issuing zero rows invalidations or refetches and leaving the legacy `['browseMovies']`/`['forYou']`/details/related invalidations untouched (`CONCLUSIONS.md` Q9 amendment). DEV-538's loading, error, retry and both empty strings stay verbatim, and `groupForYou`, `MORE_FOR_YOU_LABEL`, Load more, Replace, `fetchForYouSlice`, `useForYou` and `forYouGrouping.ts` are removed. No route, DTO, status code or generated artifact changes; no dependency, layer, schema, `Features:LocalPlay`, secret or `Process.Start` change.

## Technical Context

**Language/Version**: TypeScript with React 19 and Vite for `web/`; Vitest and React Testing Library for unit and component tests; the existing `web/e2e` Playwright suite for the assembled check. No C# enters this diff (`brief.md` Gate expectations).

**Primary Dependencies**: none added and none swapped. TanStack Query, `openapi-fetch` and the existing UI primitives are used as they are (`CONCLUSIONS.md` Q2 item 1).

**Storage**: none. No schema, migration, backend or persistence change (`CONCLUSIONS.md` Q2 item 3).

**Testing**: `web/src/features/for-you/ForYouPage.test.tsx`, `web/src/features/for-you/forYouApi.test.ts`, a new colocated reveal-module test and a new colocated row-title test, `web/src/library/MovieCard.test.tsx`, `web/src/library/MovieFeedbackActions.test.tsx`, `web/src/library/movieFeedbackStore.test.tsx`, `web/src/ui/MovieCarousel.test.tsx`, and `web/e2e/for-you-review.e2e.ts`. The repository's single assertion and rendering stack is kept; no second testing or mocking library is introduced (`AGENTS.md` Non-negotiables).

**SMOKE mapping**: SMOKE-001 (reveal to the end marker plus its `Explore` link), SMOKE-002 (every `becauseYouLiked` card whose item carries a non-null `evidence` shows exactly one line placed under its title, a card whose item carries `null` shows none, cards of the other row show none, and the `Watched` badge) and SMOKE-003 (a card action changes only that card, with no reload and no rows refetch) all run as cases in the ticket-named `web/e2e/for-you-review.e2e.ts` against the assembled app. No new e2e project, dependency or production file is introduced (`CONCLUSIONS.md` Q12).

**Target Platform**: the existing React SPA served by the existing API host; no new host, worker or surface.

**Performance Goals**: none stated by the ticket beyond the reveal behaviour itself — one rows request per mount, no refetch on focus or scroll, and no request on a card action.

**Constraints**: 8 / 6 / 600 are ticket-fixed and imported from `forYouReveal.ts` in tests; only the 200 ms throttle is `[assumed]` (`ASSUMPTIONS.md` A1). Row cards are Library-sized through the existing `--library-grid-min` custom property, so `web/src/index.css` and `web/src/library/library.css` are not edited (`CONCLUSIONS.md` Q6). The file envelope is the ticket's `Where it lands` table plus orphaned tests and imports, plus the one `vocabulary-check.json` entry Q7's amendment authorizes and the four Q9-amendment files `web/src/library/MovieFeedbackActions.tsx`, `MovieFeedbackActions.test.tsx`, `movieFeedbackStore.ts` and `movieFeedbackStore.test.tsx`; `web/src/App.tsx`, `web/src/mocks/handlers.ts`, `web/src/library/movieFeedback.ts`, `movieFeedback.test.ts` and `OutsideLibrarySection.*` are untouched (`CONCLUSIONS.md` Q2 item 6, Q9 amendment). Every new string passes `check:vocabulary`.

**Scale/Scope**: one page, its API module, one new constants module, one new formatter module, two shared components with their CSS, their tests, and one updated e2e file.

## Constitution Check

- **Principle I (ports and adapters, feature-organised core)**: no C# project, folder, port or adapter is touched. On the web side the work stays inside the existing `web/src/features/for-you/`, `web/src/library/` and `web/src/ui/` folders, so no new layer or top-level folder appears (`CONCLUSIONS.md` Q2 item 2).
- **Principle II (explicit handlers, no mediator)**: no backend change; the shape of the rows endpoint is DEV-600's.
- **Principle III (typed query model)**: no filter model change. The `See all` href is produced by the existing Library helper (`toUrlQuery`), not by a second query-string builder.
- **Principle V (validated inputs, consistent errors)**: no route, request shape or status code changes; the page keeps one error state with one `Retry` and no partial feed (`spec.md` FR-019).
- **Principle VI (observability)**: no telemetry change, and none is asked for by the ticket.
- **Principle VII (configuration isolation, deterministic time)**: no secret, no `Features:LocalPlay`, no `Process.Start`, no options record. The web uses no wall-clock-dependent logic beyond the reveal throttle, which the ticket fixes as a 200 ms constant (`ASSUMPTIONS.md` A1).
- **Principle VIII (ubiquitous language in English)**: one new web vocabulary — the twelve row-kind titles — enters through `formatRowTitle` and `GENRE_PLURALS`, and every string passes `check:vocabulary`. Row kinds are the server's own contract terms (`brief.md` Dependencies 1); no term is invented.
- **Principle IX (test pyramid with real infrastructure)**: unit and component tests cover the reveal, titles, links, badge, evidence, in-place updates, semantics and default-mode parity; the assembled check runs in the existing `web/e2e` suite against a real Compose stack. No data-access driver is mocked, because no data access changes.
- **API and contract rules**: consumer-only. `openapi.json` and `types.ts` are generated from DEV-600's C# DTO on `main` and are read, never edited; a hand-rolled web row type is a defect (`CONCLUSIONS.md` Q2 item 4).
- **Coding conventions (comments)**: no explanatory comments; only the three exemptions (AAA test headers, intentional empty-block justifications, narrowly scoped suppressions) (`AGENTS.md` Non-negotiables; `spec.md` FR-031).
- **Documentation rules**: one ADR is required for this size L decision and it is [ADR 0060 — Render the For You feed as one composed rows request with client-side reveal](../../docs/adr/0060-for-you-rows-client-reveal.md), drafted by Keel under the number the Conductor claimed; Quill does not draft it and this plan does not edit it (`CONCLUSIONS.md` Q12; `brief.md` Ruling R1; `spec.md` FR-029). `README.md` is not touched and no `CHANGELOG.md` is created.
- **Static-analysis and PR gates**: the `web-implement` envelope only — `npm run lint` (`check:vocabulary`, `check:api`, ESLint `--max-warnings 0`, Prettier), `npm test`, the web build, the updated e2e. No .NET analyzer, mutation or property gate applies to a web-only diff; a C# file entering the diff is a drift check, not a planned gate.
- No constitution departure is identified in the brief or in Q1–Q12, and no owner checkbox arose from the grill.

## Project Structure

### Documentation

```text
F:/Dev/LamuFlix.worktrees/feature-603-spec/specs/DEV-603/
├── spec.md
├── plan.md
├── tasks.md
├── checklists/
│   ├── requirements.md
│   └── for-you-rows.md
├── brief.md
├── CONCLUSIONS.md
├── ASSUMPTIONS.md
├── grill-questions-round1.md
└── DRAFTING_RECEIPT.md
```

### Source Code (approved envelope)

```text
web/src/features/for-you/
├── ForYouPage.tsx                 # one rows query, local reveal, row chrome, states, end marker
├── ForYouPage.css                 # row spacing, row chrome, skeleton row, card badge and .movie-card-evidence-line styles
├── ForYouPage.test.tsx            # reveal, titles, links, semantics, in-place updates, preserved copy
├── forYouApi.ts                   # rows fetch and hook under ['forYouRows']; slice fetch and unused hook removed
├── forYouApi.test.ts              # one call per mount, lifecycle options, typed envelope, no retry surprises
├── forYouReveal.ts                # new: constants and the one reveal path
├── forYouReveal.test.ts           # new
├── forYouRowTitle.ts              # new: formatRowTitle + GENRE_PLURALS
├── forYouRowTitle.test.ts         # new
├── forYouGrouping.ts              # DELETED (ticket *Wanted 7*)
└── forYouGrouping.test.ts         # DELETED with its imports

web/src/library/MovieCard.tsx      # + watched, + evidenceLine?, + feedbackScopeKey?, + onFeedbackSaved?; array evidence prop untouched
web/src/library/MovieCard.test.tsx # + the new additions and existing-output parity
web/src/library/MovieFeedbackActions.tsx      # + forwards the two optional feedback props to the store; default keying unchanged
web/src/library/MovieFeedbackActions.test.tsx # + forwarding and default-caller parity
web/src/library/movieFeedbackStore.ts         # + per-feedbackScopeKey Map scoping and confirmed MovieFeedbackFlags emission on outcome.ok === true
web/src/library/movieFeedbackStore.test.tsx   # + scope isolation, confirmed-only emission, failed save and retryRefresh silence
web/src/ui/MovieCarousel.tsx       # + variant?: 'default' | 'row'
web/src/ui/MovieCarousel.css       # + row-mode item width
web/src/ui/MovieCarousel.test.tsx  # + row mode, default-mode parity
web/e2e/for-you-review.e2e.ts      # reveal to the end marker; Load more and Replace journeys deleted
```

Read-only surfaces (read at pickup, never edited):

```text
web/src/api/types.ts               # generated; rows schema arrives with DEV-600
web/src/api/openapi.json           # generated
web/src/App.tsx                    # /for-you route and nav, unchanged
web/src/index.css                  # --library-grid-min 10.5rem / 9rem, unchanged
web/src/library/library.css        # unchanged
web/src/mocks/handlers.ts          # unchanged
web/src/features/for-you/OutsideLibrarySection.*   # DEV-602 owns its removal
web/src/features/library/filterQuery.ts            # toUrlQuery (:560), reused for See all
web/src/features/movie-details/RelatedMovies.tsx   # array evidence consumer, untouched by Ruling R1
web/src/features/movie-details/RelatedMovies.css   # .movie-card-evidence rule, untouched
```

**Ruling R1 — card evidence prop**: `MovieCard` keeps `evidence?: ReadonlyArray<RecommendationEvidence>` exactly as declared at `web/src/library/MovieCard.tsx:40`, with its current rendering (`:89`, `:175-181`, `EVIDENCE_LIMIT = 2`). The row item's single string arrives as the sibling optional `evidenceLine?: string | null`, rendering nothing for `undefined`, `null` or an empty string, in one clamped line under the title with a full-text `title`, styled by a new `.movie-card-evidence-line` rule in `ForYouPage.css`. `ForYouPage` passes `evidenceLine={item.evidence}` and stops passing the array `evidence` prop it passes today at `ForYouPage.tsx:335`, because that ranked-slice page is removed. The union type, a wrapper element rendered by `ForYouPage`, and a one-element array reuse are all rejected (`brief.md` Ruling R1; `docs/adr/0060-for-you-rows-client-reveal.md`).

**Structure Decision**: extend the existing feature folder rather than adding a layer. Today `ForYouPage.tsx` fetches a ranked slice through `forYouApi.ts` and groups it with `groupForYou` from `forYouGrouping.ts` (`recon-DEV-603:10`), renders each group as a `<section>` around `MovieCarousel` and shared `MovieCard`s, and offers Load more and Replace (`:15`). The rows feed removes the grouping and the paging, so the page keeps one query, one reveal reducer in a new constants module, one pure title formatter in a second new module, and the two shared components gain only optional additions. Row and card visuals live in `ForYouPage.css` because the envelope forbids `library.css` and `index.css`, and only the For You page passes the new card props (`CONCLUSIONS.md` Q2 item 6, Q6).

**Feedback handoff (Q9 amendment)**: `MovieCard` gains the two optional feedback props and `MovieFeedbackActions` forwards them to `useMovieFeedback` in `movieFeedbackStore.ts`. The store keys its per-card `Map` state by `feedbackScopeKey` when supplied (default `String(movieId)`) while still sending `movieId` for HTTP calls and the legacy `refreshTargets`, so a film repeated across rows keeps independent pressed, pending and error state. On `outcome.ok === true` — the initial click or a failed-save `retry`, never an optimistic pending dispatch, a failed save or `retryRefresh` — it emits `MovieFeedbackFlags` `{ isWatched, review }` to `onFeedbackSaved`, and `ForYouPage` locates `(row.key, item.movie.id)` in `['forYouRows']`, skips the write when absent, and patches only those two fields. The feedback save request and the legacy `['browseMovies']`/`['forYou']`/details/related invalidations remain as they are and are never rows requests (`CONCLUSIONS.md` Q8 amendment, Q9 amendment; `recon-DEV-603` §§1–4).

## Implementation Sequence

Nothing starts before owner Gate 1, and implementation starts only after DEV-600 has merged with regenerated `openapi.json` and `types.ts` on `main` and DEV-602 has landed `/explore` (`CONCLUSIONS.md` Q3, Q4). Work is red–green by behaviour inside one web code phase: each slice's failing regression is observed red first and committed together with the implementation that turns it green, so no committed red test and no skipped placeholder is published. The mandatory `/refactor` pass follows the code phases; no `/architect` (mutation/coverage) handoff applies to a web-only diff (`spec.md` FR-026), before the gates are reported (`task-pipeline` Phase 3 steps 3–6).

1. **Pickup and drift check.** Confirm on `main` that PR 611 merged, that `web/src/api/types.ts` carries the rows envelope, row and item schemas, and that `web/src/api/openapi.json` matches. Diff the landed shape against `specs/DEV-600/contracts/recommendation-rows.md` as quoted in `brief.md` Dependencies 1: `hasSeeds`, `rows[]`, `key`, the twelve `kind` values, `rewatch`, `subject`, `seeAll`, `items[]`, `movie`, `evidence`. Then confirm DEV-602's `/explore` route is on the rebase base and that `OutsideLibrarySection` removal is DEV-602's, not this branch's. Record the landed DEV-600 ADR path and number alongside the contract and commit evidence, so the dependency provenance is on record and the verified pointer can be routed to Keel, who owns ADR authorship. Record the commits, the commands and the observed schema names. A contract change is a drift check; it becomes `blocked: structural` only if it would alter this delivery (`CONCLUSIONS.md` Q3).
2. **Baseline and inventory.** Capture the current `main` For You page at desktop and phone width for the PR's before shots, and inventory the existing coverage that the removals delete: the grouping cases, the paging and exhaustion cases, the Replace and rollback cases, and the e2e Load more and Replace journeys (`recon-DEV-603:14–15`). Each deleted case is recorded with the behaviour it covered, so coverage is repaired rather than silently dropped.
3. **Code phase — reveal and query lifecycle.** Add `forYouReveal.ts` with the four constants and the single idempotent reveal path, with tests importing the constants and covering the observer margin, the throttled fallback, one reveal per trigger, re-arming, and the under-eight case. Rework `forYouApi.ts` to fetch the rows envelope once under `['forYouRows']` with the lifecycle options, delete `fetchForYouSlice` and `useForYou`, and keep the typed envelope assertions.
4. **Code phase — row rendering.** Add `forYouRowTitle.ts` with the exhaustive twelve-kind formatter and `GENRE_PLURALS`, then render rows in `ForYouPage.tsx`: one region per row named by its `h2`, the `Rewatch` pill, `See all {count} →` from the Library helper, the row-mode carousel, the skeleton row, the end marker and the preserved DEV-538 states. The page renders the shared `MovieCard` without the new props at this step: `MovieCard` gains them in step 5 (T013) and the page passes them in step 6 (T015), so no task passes a prop before it exists. Styles for rows, the skeleton, the badge and the evidence line land in `ForYouPage.css`.
5. **Code phase — shared components and card evidence.** Add `variant?: 'default' | 'row'` to `MovieCarousel` with hide-at-end arrows, `var(--library-grid-min)` item width and no `<section>` in row mode, plus row-mode keyboard paging that focuses the first newly visible card. Add the two optional `MovieCard` additions under Ruling R1: the watched `✓` (`role="img"`, `aria-label="Watched"`) and the sibling `evidenceLine?: string | null` rendered as one clamped line with its full-text `title`, leaving the array `evidence` prop and its rendering untouched. Both components keep their default-mode output byte-identical, proven by their existing suites.
6. **Code phase — feedback handoff.** Add `feedbackScopeKey?: string` and `onFeedbackSaved?: (flags: MovieFeedbackFlags) => void` to `MovieCard`, forward both through `MovieFeedbackActions` to `useMovieFeedback`, and key the store's per-card `Map` state by the scope key (default `String(movieId)`, `movieId` still used for HTTP calls and legacy `refreshTargets`). Emit `MovieFeedbackFlags` `{ isWatched, review }` only on `outcome.ok === true`, never on optimistic pending dispatch, failed save or `retryRefresh`. Wire `ForYouPage` to pass `(row.key, item.movie.id)`, `watched` and `evidenceLine={item.evidence}`, and to patch only `{ isWatched, review }` on the matching occurrence in `['forYouRows']`, skipping when it is absent, with zero invalidations or refetches of that key. Prove in `movieFeedbackStore.test.tsx`, `MovieFeedbackActions.test.tsx` and `ForYouPage.test.tsx` that every existing caller is unchanged, that the same movie ID under two row keys changes only the triggered occurrence (later occurrence triggered, earlier one, order, count, positions and item evidence stable), that zero extra rows requests occur on every path, and that a fresh visit renders the recomposed feed, with each named path asserted separately as the table in Verification lists (`CONCLUSIONS.md` Q8 amendment, Q9 amendment; ticket *Wanted 5* and *Done when*).
7. **Removals.** Delete `forYouGrouping.ts` and its tests, remove `groupForYou`, `MORE_FOR_YOU_LABEL`, Load more, Replace and their imports and styles, and delete the tests and e2e journeys that covered them, recording each deleted case from step 2's inventory.
8. **End to end.** Rewrite `web/e2e/for-you-review.e2e.ts` so it opens `/for-you`, proves eight rows first, reveals by scrolling at the 600 px margin to the end marker, follows the `Explore` link, and asserts the data-driven evidence rule (a line exactly where the item's `evidence` is non-null and non-empty, placed under its title) and the in-place action. The three SMOKE cases are its tests.
9. **Refactor, gates, screenshots and closing bar.** Run the mandatory `/refactor` pass on the new modules and the page: record an inspection of the changed TypeScript and React for duplication, needless abstraction and preserved component defaults, fix what it finds, then run the existing gates unchanged — `npm run lint` (including ESLint `--max-warnings 0`), `npm test`, the web build and the e2e — keeping the existing gate vocabulary and thresholds and adding no abstraction. Then the after shots at both widths, then the closing bar: three axis reports, at most two remediation rounds of up to two fix commits each.

## Verification

- Gates, exactly the `web-implement` envelope and nothing wider: `npm run lint` (`check:vocabulary`, `check:api`, ESLint `--max-warnings 0`, Prettier), `npm test`, the web build, and `npm run e2e` for the updated `web/e2e/for-you-review.e2e.ts`. Record each command and its exit code; a scope-empty result is reported with the pipeline's skip vocabulary and never as a pass; a gate that could not run has not passed. No .NET gate is claimed for a web-only diff, and a C# file appearing in the diff is a drift check (`CONCLUSIONS.md` Q12).
- Vocabulary exception: the ticket-fixed `{genre plural} to watch` heading is made `check:vocabulary` clean by exactly one `vocabulary-check.json` exception under the banned `Watch` entry, with `file` `web/src/features/for-you/forYouRowTitle.ts`, `phrase` `to watch` and the reason Q7's amendment records. That entry is the only config edit in the envelope, which is otherwise the ticket's `Where it lands` table plus orphaned tests and imports and the four Q9 files, the heading copy is unchanged, and no other exception, config edit or copy change is authorized (`CONCLUSIONS.md` Q7 amendment; ticket *Wanted 4*).
- Reveal coverage: 8 first, +6 per reveal, the observer's `rootMargin '0px 0px 600px 0px'`, the throttled-scroll fallback, one reveal per pair of triggers, re-arming while unrevealed rows remain and stopping at exhaustion, under-eight with no skeleton, exactly-eight, the skeleton row's `aria-hidden` and its disappearance at exhaustion, and the end marker only when exhausted.
- Request coverage: one rows request per mount, zero on reveal, zero on focus, zero on a card action, and a fresh mount refetching because of `refetchOnMount: 'always'`.
- Title coverage: all twelve mappings, the plural map, the `{name}s` fallback, an untruncated long name, and `check:vocabulary` clean.
- Row chrome coverage: `Rewatch` only on rewatch rows; `See all {count} →` only when `seeAll` is non-null, with the href equal to the Library helper's output for the contract's filter fields.
- Geometry and semantics coverage: row item width `var(--library-grid-min)`, hide-at-end arrows in row mode, disabled arrows preserved in default mode, one region per row named by its `h2`, no second landmark from the row-mode carousel, viewport still `role="group"`.
- Card coverage: the `✓` badge with `role="img"` and `aria-label="Watched"`; `evidenceLine` rendering one clamped line placed under the title with its full-text `title` only where the server sends a non-null, non-empty value and nothing for `undefined`, `null` or the empty string; the array `evidence` prop and `.movie-card-evidence` rendering unchanged; and parity for every existing card call shape (`brief.md` Ruling R1).
- Feedback-handoff coverage: the two optional feedback props default to `undefined`, so every existing `MovieCard`, `MovieFeedbackActions` and store caller keeps identical keying and behaviour; `MovieFeedbackFlags` `{ isWatched, review }` emit only on `outcome.ok === true` and never on optimistic pending dispatch, a failed save, or `retryRefresh`; the store isolates `Map` state per `feedbackScopeKey` and defaults to `String(movieId)` while still sending `movieId`; and the same movie ID under two row keys changes only the triggered occurrence, with the other occurrence, the composed order, count, positions and item evidence stable (`CONCLUSIONS.md` Q8 amendment, Q9 amendment).
- Feedback evidence-path coverage: each path is asserted separately, with zero extra `['forYouRows']` requests and no rows invalidation on every one (`CONCLUSIONS.md` Q9 amendment):

  | Path | Expected |
  |---|---|
  | A watched action (`markWatched`/`unmarkWatched`) resolving `outcome.ok === true` | flags emitted once, one occurrence patched, badge updated in place |
  | A review action (`like`, `dislike`, `clearReview`) resolving `outcome.ok === true` | flags emitted once, `review` patched on that occurrence only |
  | A failed save, then a successful failed-save `retry` | no emission on the failure, one emission on the retry success, one occurrence patched |
  | A confirmed save whose legacy refresh reports a warning | flags still emitted, one occurrence patched, the warning does not become a rows request |
  | A failed save | cache and badge keep their pre-action state, no emission, the existing error and `retry` remain |
  | An optimistic pending dispatch | no emission |
  | A `retryRefresh` (refresh-only retry) resolving | no emission |
  | A confirmed save for an occurrence no longer in the cache | write skipped, no request, no invalidation |
- In-place coverage: a watched or review action patches only that occurrence's `isWatched` and `review`, adds the badge where applicable, issues no rows request, keeps order, keeps the card count, keeps the row position, keeps every other occurrence and item evidence, and never calls `invalidateQueries` or refetches `['forYouRows']`; a fresh visit renders the recomposed feed.
- Preserved-copy coverage: `Loading recommendations`; `Could not load recommendations.` plus `Retry` with no partial feed; both empty strings verbatim; `Browse the library` retained; no `Explore` link in either empty state.
- Removal coverage: no reference to `groupForYou`, `MORE_FOR_YOU_LABEL`, `fetchForYouSlice` or `useForYou` remains, `forYouGrouping.ts` is absent, and `App.tsx`, `index.css`, `library.css`, `mocks/handlers.ts` and `OutsideLibrarySection.*` are unedited in the diff.
- Assembled coverage: the three SMOKE cases in `web/e2e/for-you-review.e2e.ts` run against the Compose stack, and the desktop and phone before/after screenshots are attached to the PR.
- ADR: [ADR 0060](../../docs/adr/0060-for-you-rows-client-reveal.md) records the decision under the Conductor-assigned number; Quill does not draft it, this plan does not edit it, and 0059 is not assumed (`CONCLUSIONS.md` Q12; `brief.md` Ruling R1).
- Refactor coverage: the `/refactor` pass is recorded as an inspection of the changed TypeScript and React for duplication, needless abstraction and preserved component defaults, with its findings fixed, followed by the unchanged lint (including ESLint `--max-warnings 0`), unit, build and e2e gates at their existing thresholds.
- Ruling R1 is settled and nothing in this plan depends on a further prop-shape decision: the array `evidence` prop stays as declared, `evidenceLine` is additive, and only the For You page passes it (`brief.md` Ruling R1).
- The Q8 and Q9 amendments are settled the same way: the feedback props are additive and optional, the confirmed signal is `MovieFeedbackFlags` rather than a movie, the action set is the existing watched and review mutations, and the only files they authorize beyond the ticket's table are the four `movieFeedback*` and `MovieFeedbackActions*` files (`CONCLUSIONS.md` Q8 amendment, Q9 amendment).

## Complexity Tracking

No constitution violations and no justified complexity exceptions.
