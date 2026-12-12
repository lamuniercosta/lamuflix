# DEV-602 Phase 2 brief

Grill closed with Patron on 2026-12-12 at `424e225f3fd9eea3a95c816081c578542325c160` on `feature/602-spec`. Size M, `ui: none`. Grill used 11 of 12 questions (Q1-Q10 in one Patron ruling, Q11 closing bar). Quill drafts spec, plan, and tasks from this brief. Full Patron rulings are in `CONCLUSIONS.md`; taste rulings are also tagged `[assumed]` in `ASSUMPTIONS.md`. Basis key from Patron: T=DEV-602 ticket, T601=DEV-601 ticket, T600=DEV-600 ticket, P=specs/PRODUCT.md, S=sound practice.

## Closing bar

DEV-602 is closed only when (a) zero open in-scope findings at any severity (Critical/High/Medium/Low) remain — each finding is closed with evidence (test, gate output, or diff citation) or carries an explicit Patron-allowed disposition recorded in CONCLUSIONS.md; (b) all required web gates are green (unit/component tests, typecheck/lint, the four moved e2e specs, and before/after desktop+phone screenshots attached to the PR per ticket Done-when); (c) .NET analyzer/complexity/mutation gates are reported SKIPPED (scope-empty) when no .cs changed — never folded into PASS; if any .cs is touched, those gates must run and pass instead; (d) the three axis reports (Sentry/Ledger/Compass) are filed and adjudicated by Keel for this size:M ticket. Basis: ticket Done-when test/screenshot list; AGENTS.md rule that SKIPPED/SKIP/Could-not-run is never PASS; harness severity practice that a surviving finding at any severity is an open item, not a pass. [Patron Q11]

## Round cap

Two remediation rounds, up to two fix commits per round. After the cap, the ticket is blocked: remaining findings are listed on the PR for user review, and any third-round (new) findings also go to user review on the PR rather than opening a third remediation round silently. Basis: size:M scope (single web feature move, no backend) does not justify open-ended rounds; two rounds bounds rework while the PR remains the review record, and escalation to the user at the cap is a status report, not a §2.3 structural escalation. [Patron Q11]

## Frozen scope

Scope frozen to T Wanted 1-7 + Done-when. In: /explore route+nav; Library-like filter rail, toolbar, grid/list, Pagination (20/page); card-choice move to a hook; For You removal; 4 named e2e moved; PRODUCT.md line 16. Out (T Out-of-scope + Needs): For You rows feed; Play/details/Wanted on Explore; genre filters; any backend endpoint work (owned by DEV-601); new admission/ranking rules. Basis: T Wanted/Out-of-scope; T601 Wanted 1, Out-of-scope. [Patron Q1]

## Grill answers

### Q1 Frozen scope / non-scope

Verdict: Scope frozen to T Wanted 1-7 + Done-when, as in Frozen scope above. Basis: T Wanted/Out-of-scope; T601 Wanted 1, Out-of-scope.

### Q2 /explore route, nav, label; For You removal completeness

Verdict: Add /explore in App.tsx and header link labelled Explore immediately after For you; mark it current (aria-current) on /explore; hide shell search on /explore as on /for-you. For You removal is complete: no Not in your library yet heading/section, no Show different picks button, no batch label, no OutsideLibrarySection import/render left in ForYouPage. Basis: T Wanted 1, 5 and Done-when (header reaches /explore and is marked current; For you has no section).

### Q3 OutsideLibrarySection + api/urls/css/tests disposition

Verdict: Move, do not duplicate. Create web/src/features/explore/ (T Where-it-lands) holding page, rail, card, and the choices hook; move card-choice logic out of OutsideLibrarySection into that hook. Move outsideLibraryApi.ts, outsideLibraryUrls.ts and the section CSS into explore/ (rename CSS to the Explore page/card only if Keel keeps names parallel; no content redesign), move/rename their tests with them, update ForYouPage.test.tsx to assert the section is absent. Delete the for-you originals in the same PR; no re-export shim left in features/for-you/. Basis: T Wanted 4-5, Where-it-lands table names these files as Moved into the Explore feature or removed; dead code orphaned by the ticket change is deleted in the same PR.

### Q4 Rail / toolbar / grid / pagination composition

Verdict: Reuse LibraryResultsToolbar and Pagination; widen their props only if needed (T Where-it-lands). Rail: Because you liked (seed facets) and Decade checkbox lists with counts, collapsible like the Library rail. Selection is multi-select within a group (OR), AND across groups; URL repeats seed/decade params. Toolbar: {N} picks from TMDB from totalCount; sorts Best match=match (default), Title (A-Z)=title, Year (newest)=year (T601 Wanted 4); Grid/List toggle, default Grid, List reuses the Library list row with the same fields (T Open-points default — accepted). Pagination 20/page with Showing x-y of z. Page, sort and filters live in the URL and restore from it; changing sort/filter resets page to 1; invalid URL values fall back to page 1, match, no filters. Grid/List view state is local, not URL. [assumed: view state local only] Keel: record in the DEV-602 spec, as an explicit DEV-601 dependency requirement, that the endpoint must accept repeated seed/decade params for multi-select; see Q6 if the merged DEV-601 contract differs. Basis: T Wanted 2-3, Open-points default; T601 Wanted 1, 4-5; S for reset/fallback.

### Q5 Card choice parity, TMDB attribution, empty/loading/error

Verdict: Exact parity with today: TMDB page link, Liked it / Watched it / Not interested, 10-second Undo (restores the card), choice PUT/DELETE unchanged; after a choice, refetch the current page (no auto page-back). Move the existing loading and error rendering with the component unchanged. Keep the TMDB attribution exactly as today. Empty states are distinct per T Done-when. [assumed taste copy: no titles at all = No picks yet — like or watch more films in your library, then check back.; no titles for chosen filters = No picks match these filters — clear a filter to see more.] Basis: T Wanted 4 (DEV-581 attribution; refetch current page), Done-when (Undo within 10 seconds; two empty states); T601 Wanted 7.

### Q6 DEV-600 #611 / DEV-601 #612 dependency and sequencing

Verdict: DEV-602 consumes a contract from DEV-601 only: GET /api/recommendations/not-in-library?page&pageSize&sort=match|title|year&seed&decade returning items{tmdbId,title,releaseYear,posterPath,reason,seeds[{key,title}]}, page, pageSize, totalCount, facets{seeds,decades}, plus the unchanged choice PUT/DELETE; consumed only via regenerated web/src/api/openapi.json -> web/src/api/types.ts (contract chain; never hand-roll types). DEV-600 consumes/provides nothing to DEV-602: its rows endpoint is for the separate For You page follow-up, so DEV-602 does not wait for DEV-600 and must not touch the rows feed. Spec and plan proceed NOW on the T601 contract above; implementation tasks that call the endpoint are ordered after DEV-601 merges and its contract is regenerated. If merged DEV-601 differs (params, repeated seed/decade, response, facets), DEV-602 follows the merged generated contract only, Keel re-checks the Q4 mapping, and any material mismatch returns to Patron before implementation — it does not silently invent an endpoint in DEV-602. Basis: T Needs (paged endpoint comes from the dependency ticket); T601 Wanted 1-8, Contract; T600 Out-of-scope (Not-in-library/Explore excluded).

Disposition: DEV-600 PR #611 is not a DEV-602 dependency and is not waited on. DEV-601 PR #612 is the sole contract dependency; spec/plan proceed now, implementation after its merge and contract regeneration.

### Q7 Charter 2.3 care items

Each item ruled in CONCLUSIONS.md, none escalated. No new NuGet/npm dependency; web/src/features/explore/ only and ticket-named; no DB schema in DEV-602; no public API shape in DEV-602; no Features:LocalPlay, secrets, or Process.Start; no deleting/rewriting beyond ticket-named files.

### Q8 blocked: structural

Verdict: none. The supersession of DEV-590 web half and DEV-538 no-new-route is stated in the ticket itself (T Open points), so ticket text is authoritative and not a contradiction; no constitution departure is needed.

### Q9 PRODUCT.md line 16 exact replacement intent

Verdict: Replace the Not in your library yet under For You sentence so line 16 states: For You and Related remain library-only recommendation surfaces; Explore is the separate discovery-only surface for titles not in the library (ranked locally from TMDb recommendation links contributed by liked or watched library movies), where a user may record one local choice per title — Liked it, Watched it, or Not interested — and Explore has no Play, library details, requests, or Wanted-list behaviour. Keep the ADR 0049 (amended by ADR 0057) citation. Basis: T Wanted 7 (For you rows library only; Explore discovery only, no Play/details/Wanted); P line 16 current text and ADR citations retained.

### Q10 Test strategy, e2e migration, gates, ordering

Verdict: Component tests per T Done-when: rail filters and counts, each of the 3 sorts, Grid/List, paging + Showing x-y of z, URL restore of page/sort/filters; choice tests: each of Liked/Watched/Not interested refetches the current page, Undo within 10 seconds restores the card; both empty states with their own text; header link reaches /explore and is marked current; For You shows no Not in your library yet section. Move the existing unit tests with Q3 files (no coverage dropped). Move exactly the 4 named e2e specs (dev588, dev589, zz-dev561, zz-dev571) from /for-you to /explore, adapting navigation/assertions only. Attach before/after screenshots at desktop and phone width to the PR (T Done-when). Ordering: (1) DEV-601 merged + generated contract check, (2) explore feature + choices hook move, (3) For You removal, (4) App route/nav, (5) unit + e2e moves, (6) PRODUCT.md line 16, (7) screenshots + web gates. Gates: run web gates for /web; .NET analyzer/mutation gates are SKIPPED scope-empty if no .cs changes — report as SKIPPED, never PASS. Basis: T Done-when, Wanted 6; harness gate exit-code rules in AGENTS.md.

### Q11 Closing bar and round cap

Verdict: Confirmed as in Closing bar and Round cap above, with gate wording correction in Q11. This ruling does not reopen Q1-Q10.

## Plan decisions

Approach: Move, do not duplicate, the outside-library discovery UI from For You to a new ticket-named web/src/features/explore/ feature; extract card-choice logic into an Explore choices hook; reuse LibraryResultsToolbar and Pagination, widening props only if needed; consume DEV-601 only through regenerated web/src/api/openapi.json -> web/src/api/types.ts; remove the section completely from For You; add /explore route and Explore header link after For you with aria-current and shell search hidden as on /for-you.

Files touched (ticket-named only; any other tracked file needs a new Patron ruling first): web/src/features/explore/ (new page, rail, card, choices hook; moved outsideLibraryApi.ts, outsideLibraryUrls.ts, section CSS and their tests, renamed only as in Q3); web/src/features/for-you/OutsideLibrarySection and related for-you originals (deleted in same PR, no shim); web/src/features/for-you/ForYouPage.tsx and ForYouPage.test.tsx; web/src/App.tsx; appNavigation.ts; web/src/library/LibraryResultsToolbar.tsx and Pagination.tsx (props widened only if needed); the 4 named e2e specs dev588, dev589, zz-dev561, zz-dev571; specs/PRODUCT.md line 16. No backend endpoint work in DEV-602.

Test strategy: As Q10. Component and choice tests, URL restore, both empty states, header current marking, For You absence assertion, moved unit tests with no coverage dropped, exactly 4 e2e specs moved from /for-you to /explore, before/after desktop and phone screenshots on the PR.

Gate expectations: Web gates green. .NET analyzer, complexity, and mutation gates reported SKIPPED (scope-empty) when no .cs changes, never PASS; if any .cs is touched they must run and pass. [Patron Q10, Q11]

Task-ordering constraints: (1) DEV-601 (#612) merged + generated contract check — spec and plan proceed now on the T601 contract in Q6, implementation tasks that call the endpoint wait for that merge; DEV-600 (#611) is not waited on and its rows feed is not touched; if the merged DEV-601 contract materially differs, Keel re-checks Q4 mapping and returns to Patron before implementation. Then (2) explore feature + choices hook move, (3) For You removal, (4) App route/nav, (5) unit + e2e moves, (6) PRODUCT.md line 16, (7) screenshots + web gates.

Structural blocker: none. [Patron Q8]
