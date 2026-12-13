# DEV-602 grill conclusions

Grill closed with Patron on 2026-12-12 at `424e225f3fd9eea3a95c816081c578542325c160` on `feature/602-spec`. Size M, `ui: none`. Q1–Q10 were answered in one Patron ruling; Q11 ruled the closing bar and round cap. Basis key from Patron: T=DEV-602 ticket, T601=DEV-601 ticket, T600=DEV-600 ticket, P=specs/PRODUCT.md, S=sound practice.

---

## Q1 of 12 — Frozen scope / non-scope

**Patron's ruling**

> [from Patron] Q1 Frozen scope / non-scope
> Verdict: Scope frozen to T Wanted 1–7 + Done-when.
> - In: /explore route+nav; Library-like filter rail, toolbar, grid/list, Pagination (20/page); card-choice move to a hook; For You removal; 4 named e2e moved; PRODUCT.md line 16.
> - Out (T Out-of-scope + Needs): For You rows feed; Play/details/Wanted on Explore; genre filters; any backend endpoint work (owned by DEV-601); new admission/ranking rules.
> - Basis: T Wanted/Out-of-scope; T601 Wanted 1, Out-of-scope.

**Disposition**

Recorded verbatim in `brief.md` under Frozen scope. Nothing outside the ticket's Wanted 1–7 and Done-when is in this PR; anything else discovered is a follow-up ticket, not a finding in this round.

---

## Q2 of 12 — /explore route, nav, label; For You removal completeness

**Patron's ruling**

> [from Patron] Q2 /explore route, nav, label; For You removal completeness
> Verdict: Add /explore in App.tsx and header link labelled Explore immediately after For you; mark it current (aria-current) on /explore; hide shell search on /explore as on /for-you. For You removal is complete: no Not in your library yet heading/section, no Show different picks button, no batch label, no OutsideLibrarySection import/render left in ForYouPage.
> - Basis: T Wanted 1, 5 and Done-when (header reaches /explore and is marked current; For you has no section).

**Disposition**

Quill maps this to the route/nav requirement and to the For You removal requirement. `App.tsx` is the route and nav surface (recon: `web/src/App.tsx:23,214,335-339,390`); `ForYouPage.tsx:8,71,369` is where the import and render are removed.

---

## Q3 of 12 — OutsideLibrarySection + api/urls/css/tests disposition

**Patron's ruling**

> [from Patron] Q3 OutsideLibrarySection + api/urls/css/tests disposition
> Verdict: Move, do not duplicate. Create web/src/features/explore/ (T Where-it-lands) holding page, rail, card, and the choices hook; move card-choice logic out of OutsideLibrarySection into that hook. Move outsideLibraryApi.ts, outsideLibraryUrls.ts and the section CSS into explore/ (rename CSS to the Explore page/card only if Keel keeps names parallel; no content redesign), move/rename their tests with them, update ForYouPage.test.tsx to assert the section is absent. Delete the for-you originals in the same PR; no re-export shim left in features/for-you/.
> - Basis: T Wanted 4–5, Where-it-lands table names these files as Moved into the Explore feature or removed; dead code orphaned by the ticket change is deleted in the same PR.

**Disposition**

Existing files to move (recon lines 18–19): `web/src/features/for-you/outsideLibraryApi.ts`, `outsideLibraryUrls.ts`, `OutsideLibrarySection.css`, and tests `OutsideLibrarySection.test.tsx`, `outsideLibraryApi.test.ts`, `outsideLibraryUrls.test.ts`. CSS rename is allowed only to keep names parallel with the Explore page/card; no content redesign. No re-export shim survives in `features/for-you/`.

---

## Q4 of 12 — Rail / toolbar / grid / pagination composition

**Patron's ruling**

> [from Patron] Q4 Rail / toolbar / grid / pagination composition
> Verdict: Reuse LibraryResultsToolbar and Pagination; widen their props only if needed (T Where-it-lands). Rail: Because you liked (seed facets) and Decade checkbox lists with counts, collapsible like the Library rail. Selection is multi-select within a group (OR), AND across groups; URL repeats seed/decade params. Toolbar: {N} picks from TMDB from totalCount; sorts Best match=match (default), Title (A-Z)=title, Year (newest)=year (T601 Wanted 4); Grid/List toggle, default Grid, List reuses the Library list row with the same fields (T Open-points default — accepted). Pagination 20/page with Showing x-y of z. Page, sort and filters live in the URL and restore from it; changing sort/filter resets page to 1; invalid URL values fall back to page 1, match, no filters. Grid/List view state is local, not URL. [assumed: view state local only]
> - Keel: record in the DEV-602 spec, as an explicit DEV-601 dependency requirement, that the endpoint must accept repeated seed/decade params for multi-select; see Q6 if the merged DEV-601 contract differs.
> - Basis: T Wanted 2–3, Open-points default; T601 Wanted 1, 4–5; S for reset/fallback.

**Disposition**

- Shared controls: `web/src/library/LibraryResultsToolbar.tsx:21,35,47,117` and `web/src/library/Pagination.tsx:1,8,21` (recon line 20); props widened only if needed.
- DEV-601 dependency requirement, explicit: `GET /api/recommendations/not-in-library` must accept **repeated** `seed` and `decade` query parameters so multi-select within a group reaches the server. If the merged DEV-601 contract does not accept repeats, Q6 applies: DEV-602 follows the merged generated contract only, Keel re-checks this Q4 mapping, and a material mismatch returns to Patron before implementation.
- View-state-locality recorded in `ASSUMPTIONS.md`.

---

## Q5 of 12 — Card choice parity, TMDB attribution, empty/loading/error

**Patron's ruling**

> [from Patron] Q5 Card choice parity, TMDB attribution, empty/loading/error
> Verdict: Exact parity with today: TMDB page link, Liked it / Watched it / Not interested, 10-second Undo (restores the card), choice PUT/DELETE unchanged; after a choice, refetch the current page (no auto page-back). Move the existing loading and error rendering with the component unchanged. Keep the TMDB attribution exactly as today. Empty states are distinct per T Done-when. [assumed taste copy: no titles at all = No picks yet — like or watch more films in your library, then check back.; no titles for chosen filters = No picks match these filters — clear a filter to see more.]
> - Basis: T Wanted 4 (DEV-581 attribution; refetch current page), Done-when (Undo within 10 seconds; two empty states); T601 Wanted 7.

**Disposition**

Current behaviour lives in `web/src/features/for-you/OutsideLibrarySection.tsx` (recon line 18: TMDB page link at lines 151–153, attribution at 504). Loading and error rendering move unchanged. Both empty-state strings recorded in `ASSUMPTIONS.md` as taste rulings.

---

## Q6 of 12 — DEV-600 #611 / DEV-601 #612 dependency and sequencing

**Patron's ruling**

> [from Patron] Q6 DEV-600 #611 / DEV-601 #612 dependency and sequencing
> Verdict: DEV-602 consumes a contract from DEV-601 only: GET /api/recommendations/not-in-library?page&pageSize&sort=match|title|year&seed&decade returning items{tmdbId,title,releaseYear,posterPath,reason,seeds[{key,title}]}, page, pageSize, totalCount, facets{seeds,decades}, plus the unchanged choice PUT/DELETE; consumed only via regenerated web/src/api/openapi.json -> web/src/api/types.ts (contract chain; never hand-roll types). DEV-600 consumes/provides nothing to DEV-602: its rows endpoint is for the separate For You page follow-up, so DEV-602 does not wait for DEV-600 and must not touch the rows feed. Spec and plan proceed NOW on the T601 contract above; implementation tasks that call the endpoint are ordered after DEV-601 merges and its contract is regenerated. If merged DEV-601 differs (params, repeated seed/decade, response, facets), DEV-602 follows the merged generated contract only, Keel re-checks the Q4 mapping, and any material mismatch returns to Patron before implementation — it does not silently invent an endpoint in DEV-602.
> - Basis: T Needs (paged endpoint comes from the dependency ticket); T601 Wanted 1–8, Contract; T600 Out-of-scope (Not-in-library/Explore excluded).

**Disposition — dependency and sequencing**

- **DEV-601 PR #612 is the sole contract dependency.** Spec and plan proceed now against the Q6 contract; any implementation task that calls the endpoint is ordered after DEV-601 merges and `web/src/api/openapi.json` → `web/src/api/types.ts` are regenerated. Types are consumed from generation only; no hand-rolled duplicates.
- **DEV-600 PR #611 is not a DEV-602 dependency and is not waited on.** Its rows endpoint belongs to the separate For You page follow-up (T600 Out-of-scope excludes Not-in-library/Explore); DEV-602 must not touch the rows feed.
- Material mismatch rule: if merged DEV-601 differs in params, repeated seed/decade, response, or facets, DEV-602 follows the merged generated contract only, Keel re-checks the Q4 mapping, and a material mismatch returns to Patron before implementation.

---

## Q7 of 12 — Charter §2.3 care items

**Patron's ruling**

> [from Patron] Q7 Charter 2.3 care items — each ruled, none escalated
> - New NuGet/npm dependency: NONE. No new dependency; reuse existing controls. Basis: T names reuse only; recon found no dependency request.
> - New project / top-level folder / layer: web/src/features/explore/ only, and it is ticket-named, so already approved — cite T Where-it-lands and move on. No backend project, repository/mediator/services layer, or state library.
> - DB schema beyond ticket tables: NONE. DEV-602 has no tables; schema, if any, belongs to DEV-601. Basis: T/T601 Where-it-lands.
> - Public API shape not in spec: NONE in DEV-602. The only API shape is T601 Wanted 1, owned by DEV-601; DEV-602 defines no route, DTO, or status code.
> - Features:LocalPlay / secrets / Process.Start: NONE touched. Basis: recon scan; T has no local-playback execution.
> - Deleting/rewriting unnamed tracked files: NONE beyond ticket-named files. The for-you OutsideLibrary* files, ForYouPage.tsx, App.tsx, appNavigation.ts, LibraryResultsToolbar.tsx/Pagination.tsx (props widened only if needed), the 4 named e2e specs, and PRODUCT.md are all named in T Where-it-lands/Wanted, so their edit/move/deletion is in scope; any other tracked file needed later needs a new Patron ruling first.

**Disposition — §2.3 outcome: all six items ruled, none escalated**

| §2.3 item | Ruling |
| --- | --- |
| New NuGet/npm dependency | None. Reuse existing controls. |
| New project / top-level folder / layer | `web/src/features/explore/` only; ticket-named, already approved. No backend project, repository/mediator/services layer, state library. |
| DB schema beyond ticket tables | None in DEV-602; schema belongs to DEV-601. |
| Public API shape not in spec | None in DEV-602; the only shape is T601 Wanted 1, owned by DEV-601. |
| Features:LocalPlay / secrets / Process.Start | None touched. |
| Deleting/rewriting unnamed tracked files | None beyond ticket-named files; any additional tracked file needs a fresh Patron ruling first. |

---

## Q8 of 12 — blocked: structural

**Patron's ruling**

> [from Patron] Q8 blocked: structural
> Verdict: none. The supersession of DEV-590 web half and DEV-538 no-new-route is stated in the ticket itself (T Open points), so ticket text is authoritative and not a contradiction; no constitution departure is needed.

**Disposition**

No structural escalation. No user checkbox is opened on the PR for DEV-602 by this grill.

---

## Q9 of 12 — PRODUCT.md line 16 exact replacement intent

**Patron's ruling**

> [from Patron] Q9 PRODUCT.md line 16 exact replacement intent
> Verdict: Replace the Not in your library yet under For You sentence so line 16 states: For You and Related remain library-only recommendation surfaces; Explore is the separate discovery-only surface for titles not in the library (ranked locally from TMDb recommendation links contributed by liked or watched library movies), where a user may record one local choice per title — Liked it, Watched it, or Not interested — and Explore has no Play, library details, requests, or Wanted-list behaviour. Keep the ADR 0049 (amended by ADR 0057) citation.
> - Basis: T Wanted 7 (For you rows library only; Explore discovery only, no Play/details/Wanted); P line 16 current text and ADR citations retained.

**Disposition**

Current text at `specs/PRODUCT.md:16` still describes a "Not in your library yet" section under For You and cites DEV-588/DEV-589 (recon line 22). Replacement keeps the ADR 0049 / ADR 0057 citations; the sentence's *intent* is fixed by this ruling, and Quill words it to that intent without dropping the citations.

---

## Q10 of 12 — Test strategy, e2e migration, gates, ordering

**Patron's ruling**

> [from Patron] Q10 Test strategy, e2e migration, gates, ordering
> Verdict: Component tests per T Done-when: rail filters and counts, each of the 3 sorts, Grid/List, paging + Showing x-y of z, URL restore of page/sort/filters; choice tests: each of Liked/Watched/Not interested refetches the current page, Undo within 10 seconds restores the card; both empty states with their own text; header link reaches /explore and is marked current; For You shows no Not in your library yet section. Move the existing unit tests with Q3 files (no coverage dropped). Move exactly the 4 named e2e specs (dev588, dev589, zz-dev561, zz-dev571) from /for-you to /explore, adapting navigation/assertions only. Clarification: the four named e2e specs are adapted to the paged DEV-601 contract in navigation, request fixtures and assertions; no case is deleted without the replacement named in T029, and no other e2e spec is changed. Attach before/after screenshots at desktop and phone width to the PR (T Done-when). Ordering: (1) DEV-601 merged + generated contract check, (2) explore feature + choices hook move, (3) For You removal, (4) App route/nav, (5) unit + e2e moves, (6) PRODUCT.md line 16, (7) screenshots + web gates. Gates: run web gates for /web; .NET analyzer/mutation gates are SKIPPED scope-empty if no .cs changes — report as SKIPPED, never PASS.
> - Basis: T Done-when, Wanted 6; harness gate exit-code rules in AGENTS.md.

**Disposition**

- The 4 e2e files and their current `/for-you` navigation (recon line 21): `web/e2e/dev588-outside-library-choice.e2e.ts`, `web/e2e/dev589-marked-title-seed.e2e.ts`, `web/e2e/zz-dev561-outside-library.e2e.ts`, `web/e2e/zz-dev571-outside-library.e2e.ts`. Exactly these move; navigation and assertions only are adapted. Clarification: the four named e2e specs are adapted to the paged DEV-601 contract in navigation, request fixtures and assertions; no case is deleted without the replacement named in T029, and no other e2e spec is changed.
- Ordering is a task-dependency constraint in `tasks.md`, not a suggestion.
- Gates: web gates green; .NET analyzer/complexity/mutation reported `SKIPPED (scope-empty)` when no `.cs` changed, never PASS; if any `.cs` is touched they must run and pass.

---

## Q11 of 12 — Closing bar and round cap

**Patron's ruling**

> [from Patron] Q11 Closing bar and round cap for DEV-602 (size:M) — record verbatim in specs/DEV-602/brief.md.
> Verdict: Keel recommendation CONFIRMED with one correction on gate wording.
> - Closing bar: DEV-602 is closed only when (a) zero open in-scope findings at any severity (Critical/High/Medium/Low) remain — each finding is closed with evidence (test, gate output, or diff citation) or carries an explicit Patron-allowed disposition recorded in CONCLUSIONS.md; (b) all required web gates are green (unit/component tests, typecheck/lint, the four moved e2e specs, and before/after desktop+phone screenshots attached to the PR per ticket Done-when); (c) .NET analyzer/complexity/mutation gates are reported SKIPPED (scope-empty) when no .cs changed — never folded into PASS; if any .cs is touched, those gates must run and pass instead; (d) the three axis reports (Sentry/Ledger/Compass) are filed and adjudicated by Keel for this size:M ticket. Basis: ticket Done-when test/screenshot list; AGENTS.md rule that SKIPPED/SKIP/Could-not-run is never PASS; harness severity practice that a surviving finding at any severity is an open item, not a pass.
> - Round cap: Two remediation rounds, up to two fix commits per round. After the cap, the ticket is blocked: remaining findings are listed on the PR for user review, and any third-round (new) findings also go to user review on the PR rather than opening a third remediation round silently. Basis: size:M scope (single web feature move, no backend) does not justify open-ended rounds; two rounds bounds rework while the PR remains the review record, and escalation to the user at the cap is a status report, not a §2.3 structural escalation.
> - This is the standing closing-bar/round-cap ruling for DEV-602 only; it does not reopen Q1–Q10.

**Disposition**

Closing bar and round cap recorded verbatim in `brief.md` (Closing bar, Round cap sections) and apply unchanged to Phase 4 review and remediation.

---

## Cross-cutting rulings summary

- **§2.3 disposition:** all six charter items ruled by Patron in Q7, none escalated; no user checkbox opened (Q8 has no structural blocker).
- **Contract dependency:** DEV-601 PR #612 only; consumes `GET /api/recommendations/not-in-library` plus the unchanged choice PUT/DELETE through regenerated `openapi.json` → `types.ts`. Contract must accept repeated `seed`/`decade` (Q4).
- **Not a dependency:** DEV-600 PR #611 is not waited on; its rows feed is untouched (Q6, T600 Out-of-scope).
- **Assumptions filed:** Grid/List view state is local (Q4); both Explore empty-state strings (Q5). See `ASSUMPTIONS.md`.

---

## Plan-challenge adjudication (Keel) — technical decisions only

Adjudicated the three Phase 2 step 6 axis reports (Sentry 2, Ledger 8, Compass 0) plus two Keel-raised items. No item reopens Q1–Q11. Full table and the numbered fix list for Quill: `C:/Users/lamun/AppData/Local/Temp/keel-dev602-challenge-fixes.md`.

**D1 — List view is a presentation reuse, not the `MovieListRow` component.** Ledger H1 accepted. `web/src/library/MovieListRow.tsx:14-22` takes `MovieCardProps` (`id`, `enrichmentStatus`, `posterUrl`, `imdbRating`, `onRetry`, `feedbackClients`) and renders `MovieFeedbackActions`, so importing it would pull library Play/feedback affordances into Explore, which the ticket puts out of scope, and would widen a file the ticket does not name (Q7). The Explore List view therefore renders `ExploreCard`'s own list variant with the same four fields using the existing `movie-row*` classes from `web/src/library/library.css`. This is the Q4 ruling's "same fields" read as presentation; no library file is edited and no new file leaves the ticket-named folder. Patron confirmation requested (non-blocking for drafting).

**D2 — Rail styling comes from importing `web/src/features/library/filterPanel.css` read-only.** Ledger M2 accepted. The stylesheet exposes top-level `.lamu-filter-panel`, `.lamu-filter-group`, `.lamu-filter-legend`, `.lamu-filter-options`, `.lamu-filter-option` and `.lamu-filter-row-count`, which is exactly a collapsible checkbox list with counts; importing it is not editing an unnamed file. Explore-only additions go in a new `web/src/features/explore/ExploreFilterRail.css`; the moved `ExplorePage.css` keeps its content unchanged per Q3.

**D3 — Toolbar widening is required, not conditional.** Ledger M1 accepted. `web/src/library/LibraryResultsToolbar.tsx:2-16` keys its sort labels on `sort|direction` and rejects anything absent from that map, so `match`/`title`/`year` cannot render unchanged: an optional `sortOptions` prop is required, with Library's list as the default. `Pagination.tsx` already renders `Showing start–end of total` and stays unchanged.

**Open — Patron taste ruling.** All four named e2e specs anchor on `getByRole('region', { name: 'Not in your library yet' })` (`dev588:27,57,86,115`; `dev589:40,65`; `zz-dev561:74,131`; `zz-dev571:34,57,64,216,242`), and T012 retires that copy with no Explore replacement. The Explore page landmark's accessible name is taste copy, so it is Patron's; T012 and T029 wait on that answer and Quill invents no copy. It does not change what the ticket delivers, so it is not a user escalation.

## Q12 of 12 — Explore page landmark accessible name

> Verdict: (a) — `/explore` has a results landmark named `Explore picks`; the retired `Not in your library yet` region assertion is retargeted to it, not dropped.

- Exact copy: a visible `h2` reading `Explore picks`; the results area (toolbar, grid/list, pagination, empty state) is `role="region"` with `aria-labelledby` on that `h2`, so `getByRole('region', { name: 'Explore picks' })` resolves. The name is distinct from the `Explore` header link, so the nav query in T007 is unaffected. Recorded as `[assumed]` in `ASSUMPTIONS.md`.
- Basis: `spec.md` FR-017/SC-005 keep all four named e2e specs running against `/explore` with no case deleted, and `tasks.md` line 70 names an Explore page heading as the Patron taste ruling that would restore the assertion; a landmark is also the screen-reader entry point to the results, and it costs the smallest e2e diff.
- T012 keeps a region-name assertion on `Explore picks`; T029 retargets `sectionName` in `dev588`, `dev589`, `zz-dev561` and `zz-dev571` to it. No other e2e spec changes.

## Q13 of 12 — List view reuse (confirms D1)

> Verdict: confirmed — D1 stands as written.

- `web/src/library/MovieListRow.tsx` takes `MovieCardProps` and renders `MovieFeedbackActions`, so reusing it would import library Play/feedback affordances that `spec.md` FR-018 and PRODUCT line 16 exclude from Explore, and would widen a file the ticket's Where-it-lands set does not name (Q7).
- The List view is `ExploreCard`'s own list variant with the four Explore fields (`title`, `releaseYear`, `posterPath`, `reason`) using the existing `movie-row*` classes from `web/src/library/library.css`; no `MovieListRow` import and no library file edit, so no §2.3 ruling is required.

---

## Phase 3 T003 ruling — DEV-601 merged contract mismatch (scalar vs repeatable `seed`/`decade`)

> Verdict: Option A — pause DEV-602 on a separate DEV-601 backend follow-up ticket restoring repeatable `seed` and `decade`; Charter §2.3 owner escalation: NO.

- **Option A chosen (Options B and C rejected):** Merged DEV-601 (`#618`) exposes scalar `seed?: string` and `decade?: number` (`web/src/api/types.ts:1811-1812`) and rejects repeated `seed`/`decade` with HTTP 400 (`RecommendationEndpoints.cs:318,335,357`), breaking the multi-select OR-within-group / AND-across-groups contract required by `spec.md:58-59,115-116,132` (`US2`, `FR-003`, `FR-004`, merged in Spec PR `#613`), `plan.md:117-125`, `tasks.md:42`, and `CONCLUSIONS.md` Q4/Q6 (`T Wanted 2-3`, `T601 Wanted 1, 4-5`). Option B is rejected because scalar-only drops `FR-004`/`US2` multi-select checkbox behavior; Option C is rejected because backend `.cs`/API edits violate `DEV-602` frozen scope (`CONCLUSIONS.md` Q1/Q6/Q7 citing `T Out-of-scope + Needs`).
- **Charter §2.3 owner escalation — NO:** Option A preserves `DEV-602`'s approved scope, acceptance criteria, and constitution contract chain (`C# DTO -> openapi.json -> types.ts`), and remedies an out-of-scope High/broken-contract gap via a follow-up ticket under Patron §2.3 authority (whereas Options B or C would require §2.3(a) escalation; verbatim ticket text not found in `<F:/Dev/LamuFlix.worktrees/DEV-602, note DEV-602, note recon-DEV-602>`).
- **Instruction for DEV-602 & follow-up:** Keep `T003` open, `T005` (and Phases 3–7) blocked on `T003`, and defer `T006` (and `T004`) until a separate backend follow-up ticket under parent `DEV-490` (`Type: Task`, `size:S`, estimate `2h`, filed/folded via Rigger after checking open `DEV-490` tickets) restores repeatable `seed`/`decade` (OR within group, AND across groups) on `GET /api/recommendations/not-in-library` and merges, after which `feature/DEV-602` rebases onto `origin/main` and re-runs `T003`.
