# DEV-589 grill conclusions

Evidence: DEV-589, recon-DEV-589, specs/PRODUCT.md, lamuflix-team-charter §2.3 and task-pipeline.

---

## Q1

**Keel** [from Keel] /grill-with-docs DEV-589, Q1 of at most 12. Evidence: DEV-589 and recon-DEV-589 (verbatim ticket lines 41–109), worktree [historical-development-root]/LamuFlix.worktrees/feature-589-spec, specs/PRODUCT.md, and lamuflix-team-charter §2.3. Please rule on the first open point only: should Liked it carry over as watched as well as filling an empty review? I recommend the ticket default: yes, fill watched only when false, independently of whether a pre-existing review prevents setting Liked. That preserves the existing review while honoring the seen signal (recon lines 63–69 and 104). Please cite your basis and give any implications. I will append the exchange to specs/DEV-589/CONCLUSIONS.md before proceeding.

**Patron** Yes - Liked it carry-over sets watched=true when watched is false, independently of the review branch. Basis: ticket recon-DEV-589 lines 63-66 (Liked sets review only if no review; existing library values always win), line 104 (open-point default: yes, only when not already watched, because Liked it means seen D1), and lines 68-69/78 (choice and stored recommendations then deleted; re-enrichment idempotent). Implications: (1) a pre-existing review blocks only setting review=Liked, never the watched fill; (2) watched=true is never unset and an existing review is never overwritten; (3) spec/tests must cover Liked + existing review + unwatched -> watched set with review unchanged, alongside Liked + no review -> both filled.


---

## Q2

**Keel** [from Keel] DEV-589 Q2. For message and table naming, shall Quill specify the payload and storage roles but leave exact names to the Builder within the existing outbox and persistence naming conventions? I recommend the ticket default (recon-DEV-589 lines 89–105), which keeps the contract focused on behavior and leaves internal naming to implementation.

**Patron** Yes - Quill specifies payload and storage roles/behaviour; the Builder chooses exact message and table names within existing outbox and persistence naming conventions. Basis: recon-DEV-589 lines 89-100 (new message beside EfEnrichmentOutbox.cs; new marked-title table under Persistence/Migrations), line 105 (ticket default: Builder choice following existing outbox and record naming), and lines 51-56 (payload/storage behaviour the spec must pin: enqueue on Liked/Watched PUT, consumer re-checks choice, stores marked/recommended TMDb IDs, title, year, poster, replacing prior rows). Implications: (1) no Patron naming ruling is needed - this is an internal name, not a public API, schema-beyond-ticket, or dependency choice under charter 2.3; (2) spec must not leave semantics to the Builder - transaction, idempotency/replacement, and no-op behaviour stay specified, only identifiers are free; (3) Builder names must follow neighbouring outbox-message and record/table conventions and be reviewable in the PR diff.


---

## Q3

**Keel** [from Keel] DEV-589 Q3. Should the consumer make its replacement conditional on a current eligible choice in the same transaction that writes its rows, serialized against Undo and carry-over for the same title? I recommend a pre-fetch eligibility check, then a transactional recheck after TMDb returns, with the existing choice as the coordination point and a single atomic replacement of the page-1 rows. That prevents an in-flight fetch from reviving rows after cleanup, keeps network latency outside the database transaction, and needs no added table or public contract. Basis: recon-DEV-589 lines 52–56, 62–69 and 75–79. Please rule on the write boundary and what counts as a current eligible choice.

**Patron** Yes - adopt that write boundary: pre-fetch eligibility check, fetch outside any database transaction, then one atomic replacement transaction that rechecks eligibility and only then deletes prior page-1 rows and inserts the new rows for that marked title. Basis: recon-DEV-589 lines 52-56 (consumer first checks the choice still exists and is Liked it or Watched it, otherwise does nothing; stores results replacing earlier rows), lines 62-68 (Undo and carry-over both delete the choice and its stored recommendations, and a still-queued message becomes a no-op), and lines 75-79 (consumer, Undo, and carry-over tests). Definition and implications: (1) current eligible choice means, inside the replacement transaction, a choice row for the same marked TMDb ID still exists with value Liked it or Watched it - Not interested, deleted/undone, and carried-over choices are ineligible, while a Liked-to-Watched (or reverse) change stays eligible because ranking weight comes from the current choice, not the queued message; (2) the choice row is the coordination point: recheck, delete-old, and insert-new must serialize against Undo/carry-over deletion for that title, so a replacement either commits before a cleanup that then removes its rows, or observes the cleanup and writes nothing - it must never resurrect rows after cleanup commits; (3) keep the TMDb call outside the transaction to avoid holding it across network latency, and make the pre-fetch check an optimisation only - the in-transaction recheck is authoritative; no new table or public contract is introduced.


---

## Q4

**Keel** [from Keel] DEV-589 Q4. Shall we freeze file and architecture scope at the ticket-listed implementation areas and the minimum wiring directly required by its acceptance criteria? I recommend reusing existing outbox/relay, enrichment and TMDb conventions, one ticket-owned marked-title table and migration, existing DEV-588 PUT/DELETE and discovery response, and only necessary EF mapping, registration and tests. Product §2 and charter §2.3 support existing layers and contracts, with no dependency, other schema, security/LocalPlay or unrelated tracked-file rewrite. Please rule on that boundary, especially §2.3(6) and the necessary integration edits. Facts come from recon-DEV-589. If you need one that is not there, reply needs recon: <question> and stop there.

**Patron** Yes - freeze scope to the ticket-listed implementation areas plus only the minimum wiring its acceptance criteria directly force. Basis: specs/PRODUCT.md lines 18-23 and 25-28 (no speculative abstractions; ticket Scope and Technical Design is authoritative), PRODUCT.md lines 45-52 / charter 2.3 care list, and recon-DEV-589 lines 89-100 (ticket-listed Persistence+Migrations, RabbitMq consumer, outbox message, TmdbMetadataProvider reuse, EfRecommendationCandidateSource, OutsideLibraryRanking, Movie.cs carry-over, CONTEXT.md), lines 51-69 and 74-80 (the behaviours and tests that force the wiring). Boundary: (1) in scope without further ruling - the one ticket-owned marked-title table and migration, EF mapping for it, the new consumer/message and their DI/host registration, reuse of the existing DEV-588 PUT/DELETE and discovery response unchanged, and necessary tests; these additive, minimal wiring edits to unnamed tracked files (DbContext/DI/registration) are forced by the acceptance criteria, so charter 2.3(6) does not bar them, provided each is listed in CONCLUSIONS.md with the AC that forces it; (2) out of scope - any new project, top-level folder, layer or repository/mediator abstraction, any new/swapped dependency, any schema beyond the ticket table, any public API/DTO/status change, any Features:LocalPlay, secrets or Process.Start touch, and any deletion or wholesale rewrite of an unnamed tracked file; an edit of that kind stops and returns to Patron (blocked: structural if it would change the ticket or depart from the constitution); (3) one unverified fact, not assumed: recon-DEV-589 line 20 did not establish the tracked path/symbol for OutboxRelayHostedService, so the spec must say reuse the existing outbox/relay convention without naming an unverified relay file - if implementation finds no existing relay and would need to create one, that exceeds this wiring allowance and needs recon plus a Patron ruling before it is scoped in.


---

## Q5

**Keel** [from Keel] DEV-589 Q5. Shall the ranking plan normalize both sources into the current outside-library contribution path before applying the existing admission and ranking rules? I recommend using the current persisted choice for weight and reason title, dropping any marked source whose TMDb ID is in the library even if that library movie is ineligible as a seed, and keeping seed identity source-aware so an unrelated library row ID and marked TMDb ID cannot collide. That lets one library movie plus one distinct marked title establish agreement without changing visibility rules or the existing discovery response (recon-DEV-589 lines 16–17, 57–61 and 76). Facts come from recon-DEV-589. If you need one that is not there, reply needs recon: <question> and stop there.

**Patron** Yes - normalize library and marked contributions into the current outside-library contribution path, then apply the existing admission and ranking rules unchanged. Basis: recon-DEV-589 lines 16-17 (current EfRecommendationCandidateSource snapshot and OutsideLibraryRanking RankAll/Eligible/WeightFor path), lines 57-61 (together-contributions, Liked=DiscoveryWeightLiked 2 and Watched=DiscoveryWeightWatched 1, reason title from the choice, all other rules unchanged, marked seed whose TMDb ID belongs to a library movie is skipped), and line 76 (ranking tests, including one library seed plus one marked seed counting as two seeds). Implications: (1) weight and reason title are read from the current persisted choice at ranking time - a contribution exists only while that marked TMDb ID has a current Liked it or Watched it choice, and a value change is reflected without rewriting stored recommendation rows; (2) the library-membership drop for marked seeds is unconditional on seed eligibility: if the marked TMDb ID matches any library movie, the marked contribution is dropped even when that library movie is itself ineligible as a seed, so the same movie never counts twice and an ineligible library seed cannot be revived through its marked copy; (3) seed identity stays source-aware (library seed key distinct from marked-TMDb seed key) so unrelated IDs cannot collide or merge, while candidate identity, library/choice exclusion, agreement tier, floors, cap and the existing discovery response remain exactly as they are - one library plus one distinct marked seed can therefore satisfy the two-seed agreement rule.


---

## Q6

**Keel** [from Keel] DEV-589 Q6. Should enrichment persist the movie metadata/user-state changes and removal of the matched choice and its recommendation rows as one transactional carry-over unit? I recommend keeping choice lookup and cleanup in the existing enrichment persistence flow around Movie.MarkEnriched and using existing domain behavior for watched/review changes. This makes a failure retryable without consuming the choice early, and all choice states including Not interested receive cleanup (recon-DEV-589 lines 18, 63–69 and 78). Facts come from recon-DEV-589. If you need one that is not there, reply needs recon: <question> and stop there.

**Patron** Yes - carry-over is one transactional unit in the existing enrichment persistence flow around Movie.MarkEnriched: persisting the movie metadata assignment, any Liked/Watched user-state fill, and deletion of the matched choice plus its stored recommendation rows commit together or not at all. Basis: recon-DEV-589 line 18 (MarkEnriched at Movie.cs:126-136 sets Metadata, TmdbId and RecommendedTmdbMovies), lines 63-69 (carry-over triggered when enrichment gives the library movie a TMDb ID that has a choice; existing library values win; then the choice and its stored recommendations are deleted; re-enrichment changes nothing), and line 78 (carry-over tests including deletion and idempotence). Implications: (1) eligibility and values are decided from the newly assigned TMDb ID matched to a current choice inside that same unit - Liked fills review only if none and watched only if false (Q1), Watched fills watched only if false, Not interested carries no user-state but still receives choice-and-rows cleanup once its title is in the library; (2) a failure before commit leaves movie, choice and rows untouched, so an enrichment retry can redo the whole carry-over, and a retry after commit finds no matched choice and changes nothing - the choice must never be consumed ahead of the movie save; (3) apply watched/review changes through the existing domain behaviour rather than bypassing it, with lookup and cleanup kept in the enrichment persistence flow around MarkEnriched - do not put choice-table or recommendation-row persistence inside the Movie domain method itself.


---

## Q7

**Keel** [from Keel] DEV-589 Q7. Shall we order the delivery plan by durable write path first, ranking second, and acceptance after both work end to end? I recommend: confirm DEV-588 merged and re-anchor its integration points at pickup; migrate and prove the real schema before the PUT/outbox, consumer/replacement and DELETE/carry-over cleanup; then integrate and verify mixed-source ranking and seed glossary wording; finally show on the home library that marking one outside title Liked supplies the second seed for a qualifying suggestion that appears on a later load. Use real DB integration tests for migration, transactions and cleanup, fake TMDb with the existing consumer retry convention, and unit/property coverage for ranking invariants. This makes the home proof attributable and keeps the ticket test matrix mapped to the dependencies (recon-DEV-589 lines 74–80, 107–109). Facts come from recon-DEV-589. If you need one that is not there, reply needs recon: <question> and stop there.

**Patron** Yes - order delivery exactly that way: durable write path first, mixed-source ranking second, end-to-end acceptance last, with the plan tasks and tests mapped in that dependency order. Basis: recon-DEV-589 lines 107-109 (DEV-588 merged is the stated need: choice table, routes and ADR), lines 74-80 (the full test matrix from transactional PUT/outbox through consumer, ranking, Undo, carry-over, real-database migration, to the home-library PR proof), and lines 51-70 (write path and carry-over precede the ranking and CONTEXT.md seed wording they feed). Implications: (1) pickup first confirms DEV-588 is merged and re-anchors its choice table, PUT/DELETE and ranking integration points in the actual base - if that confirmation fails, implementation stops rather than building against the spec-worktree assumptions; (2) the marked-title schema and its real-database migration test land and pass before the PUT/outbox write, consumer replacement, and DELETE/carry-over cleanup that depend on it, with real DB integration tests covering migration, the Q3 replacement transaction and Q6 carry-over transaction, fake-TMDb consumer tests covering storage, replacement and the existing enrichment retry convention, and unit/property tests covering the Q5 ranking invariants; (3) no acceptance or home-library claim is made until both stages work end to end, and the final proof must be attributable - one outside title marked Liked it supplying the second distinct seed for a qualifying suggestion that appears on a later load, not merely any suggestion appearing after a mark.


---

## Q8

**Keel** [from Keel] DEV-589 Q8. Which severity and evidence threshold should close delivery review within the standing two-round cap? I recommend that every confirmed in-scope Critical, High, Medium or Low issue needs an explicit disposition, and that any unresolved defect at those severities blocks unless the written disposition meets the charter. Require Sentry, Ledger and Compass on the same reviewed head, the applicable Phase 3 and hosted gates, and the ticket's home-library proof. Stop after two rounds and surface anything still above the bar on the PR for owner review. Freeze review scope at the Q4 boundary and ticket acceptance cases. This gives verified defects a disposition without expanding the ticket. Basis: task-pipeline lines 27–29, 102–113, 118–125 and 136–140, charter §2.3, and recon-DEV-589 lines 49–100. Please confirm the closing bar and whether this concludes the grill. Facts come from recon-DEV-589. If you need one that is not there, reply needs recon: <question> and stop there.

**Patron** Confirmed - that is the closing bar, and yes, this concludes the grill (Q1-Q8 settle every open point; gate1 remains a later speckit-analyze step, not a grill item). Basis: task-pipeline lines 27-29 (grill cap 12, review cap 2 rounds, third-round findings go to the user with the PR), lines 102-113 and 136-140 (Phase 3/Phase 5 gate bar: exit 0 or a pipeline-defined non-blocking exit 2 only, exit 1 and Could not run never meet the bar, hosted checks all green, findings artifact clean with no above-bar findings), lines 118-125 (Gauge pre-pass plus Sentry, Ledger and Compass on the same handshake, Keel adjudication, Cog remediation within the round cap), charter 2.3 with recon-DEV-589 lines 49-100 (Q4 frozen scope and the ticket acceptance cases). Threshold in detail: (1) above-bar means a confirmed - reproduced or otherwise evidence-verified on the reviewed head, not speculative - in-scope defect of any severity Critical, High, Medium or Low; each needs an explicit disposition, and an unresolved one blocks the merge bar; (2) a disposition closes a finding only as fixed-and-reverified on the current head, as a Patron waiver recorded with cited basis in specs/DEV-589/CONCLUSIONS.md, or as out-of-scope under the Q4 boundary with a follow-up ticket where the charter requires one (Critical/High, broken behaviour, or user-requested) and otherwise a noted, no ticket line in CONCLUSIONS.md - deferring an in-scope defect to a follow-up does not close it; (3) all three axis reports, the Gauge pre-pass and the applicable Phase 3 and hosted gates must reference the same reviewed head, the ticket home-library proof from Q7 is required evidence, and after two rounds anything still above-bar is surfaced verbatim on the PR for owner review - surfacing it does not waive the block or make the PR awaiting-merge clean.


---

## Acceptance criteria that require wiring

| Wiring | Ticket basis |
|---|---|
| DEV-588 choice PUT persistence stages the message in the same write; existing outbox publishing path dispatches it | recon-DEV-589 lines 51 and 74 |
| DEV-588 choice DELETE persistence removes marked recommendation rows | recon-DEV-589 lines 62 and 77 |
| EF model/DbContext mapping and the migration for the marked-title rows | recon-DEV-589 lines 55, 79 and 93 |
| Worker registration and message routing for the new consumer inside the existing host and relay conventions | recon-DEV-589 lines 51–56 and 75 |
| Existing enrichment save path coordinates movie updates and cleanup | recon-DEV-589 lines 63–69 and 78 |
| Existing test projects or fixtures cover the ticket cases | recon-DEV-589 lines 74–80 |

These are the wiring roles Patron approved in Q4. Concrete paths for unnamed files, including the outbox relay, require evidence at pickup.

---

## Phase 2 step 6 rulings

### S6-1 Sentry F3/F4 confirmed frozen, no product/scope issue

No PUT-triggered purge and no dedupe exception. Basis: ticket lines 51, 55, 57-69 and Q3/Q5.

- Not interested stages nothing and retained rows get no contribution or weight while the current choice is Not interested; ranking reads the current choice.
- Only Undo (DELETE) and carry-over delete the stored rows; a PUT value change to Not interested does not purge them.
- A later eligible Liked it/Watched it PUT ranks per the current choice and stages replacement as usual, including a repeat PUT recording the same eligible value; replacement remains the idempotent page-1 replace, and any stale page visible until that replace commits is the accepted residual.

### S6-2 Ledger M3 confirmed, no second table and no unsupported schema assumption

Basis: ticket lines 55, 62-69, 75, 79 and Q4; this is the ticket's own table, so no schema-beyond-ticket escalation.

- Key the one marked-title table by the two TMDb IDs with the marked ID leading, which also serves marked-ID replace/delete/read.
- Provider-optional release year and poster path are nullable; title and both IDs are as stored per ticket line 55.
- A page with repeated recommended IDs is normalized to the first normalized result per recommended ID per page before insert, so replacement cannot fail on its own key.
- FK/cascade versus no-FK is left to Phase B mapping against the merged DEV-588 choice table; either way Undo and carry-over must explicitly delete the rows in their transaction, and no cleanup may rely on an assumed cascade.

### S6-3 Ledger M1/M2 confirmed with a Phase B evidence gate, no decision blocker

Basis: ticket lines 51-56 and 75, constitution IV, and Q4.

- Pin bounded category-driven retry/settlement parity as the target contract: classify failures by the existing enrichment convention, retry only the retryable categories under its existing cap/delay/dead-letter outcome where one exists, and on terminal failure preserve prior committed rows with no Movie state and no settlement state invented for a marked title.
- Phase B, before implementation, must record the actual reuse: failure classification, attempt cap/delay/dead-letter, and the minimum existing outbound-seam wiring that lets the DEV-588 PUT stage the new message in the choice transaction. Extending the existing outbound seam and adding its payload type is Q4 minimum wiring for FR-001; a new Core port, a new retry pipeline, or any unbounded/permanent-failure behaviour found in the existing convention that cannot be pinned as above returns to Patron as a blocker instead of being inherited silently.
- Unsourced claims about the actual relay path, port callers, and retry behaviour stay Phase B checks under the existing pickup boundary; they are unverified until Phase B records them from the implementation base.

## Phase 2 step 6 plan challenge adjudication

Challenged branch `feature/589-spec` at `5eec4f0287f6902211244dad9f264b52c46cb6f4`. Sentry, Ledger and Compass reviewed the planning drafts in the worktree. Patron recorded S6-1 through S6-3 at `cf3588ad3094484130544040f45378de7f16fa7d`. The dispositions below cover all 16 findings, including overlapping reports.

| Axis and finding | Disposition | Basis |
|---|---|---|
| Sentry F1 · Medium | Accepted · clarify coordination and require deterministic race coverage | Q3 names the current choice row. Require one coordination protocol for replacement, Undo and carry-over across both commit orders. Confirm the concrete database primitive at pickup. |
| Sentry F2 · Medium | Accepted in part · pin retry behavior and verify reuse at pickup | Recon line 14 does not establish a poison-ID or infinite-retry defect. Constitution IV and S6-3 require bounded category-driven parity, terminal preservation and a stop on incompatible reuse. A new failure taxonomy is outside the repair. |
| Sentry F3 · Low | Closed by Patron S6-1 · existing scope confirmed | Ticket lines 51, 55 and 57–69 require no Not interested enqueue and place cleanup at Undo and carry-over. Retained pages are ineligible under Not interested. An eligible choice can temporarily use the retained page pending replacement. |
| Sentry F4 · Low | Closed by Patron S6-1 · eligible repeat PUT still stages | Ticket lines 51 and 55 call for eligible PUT staging and idempotent replacement. A dedupe exception would narrow the staging contract. |
| Sentry F5 · Low | Accepted · repair phase and story traceability | Joint durable-path phase with separate story sections, sequential phases, and the next-load Undo assertion after ranking. Q7 keeps both cleanup paths before ranking. |
| Sentry F6 · Low | Residual accepted · noted, no ticket | Q3 and ticket line 55 retain empty-page replacement. Scope is one stored page per marked title with explicit Undo and carry-over cleanup. A retention cap or expiry adds behavior beyond the ticket. |
| Ledger M1 · Medium | Accepted · correct state-machine wording and make parity testable | Constitution IV and Enrichment Reliability Rules, ticket lines 56 and 75, and S6-3. Reuse the category/cap/delay/terminal convention, preserve rows on failure, and use no Movie state for marked fetches. |
| Ledger M2 · Medium | Accepted in part · pin the wiring boundary and require pickup evidence | Recon lines 13 and 25 prove the staging pattern and leave call paths unverified. S6-3 permits the minimum outbound-seam extension and payload. Constitution I and Q4 require a stop for a new port. |
| Ledger M3 · Medium | Accepted · pin the storage contract | S6-2 sets the marked-ID-first composite key, nullable optional metadata and first normalized occurrence per page. Resolve the FK against DEV-588 at pickup. Undo and carry-over explicitly delete the rows. |
| Ledger M4 · Medium | Accepted · resolve with Sentry F1 | Q3 and Constitution IX support the shared transaction protocol and explicit synchronization on real persistence. Pickup confirms the provider primitive. |
| Ledger L1 · Low | Exact path assertion unverified · retain pickup check | Recon line 20 checks one path and does not establish the asserted alternative. Q4 continues to require confirmation of existing relay and routing at pickup, with a stop if new relay creation is required. |
| Ledger L2 · Low | Accepted in part · repair phase, tags and test splits | Split combined Undo and carry-over tests from implementation, and keep checkpoints consistent with Q7. Consumer tests were already separate from consumer implementation. The consumer implementation has one cohesive delivery responsibility. |
| Ledger L3 · Low | Accepted · give the new consumer its own test class | Recon line 23 anchors the integration project and existing fixture source. The ticket calls for a distinct consumer and tests at lines 52 and 75. |
| Ledger L4 · Low | Accepted as a pickup check | Recon line 18 anchors MarkEnriched and establishes no review/watched operations. Verify domain operations at pickup under Q4/Q6 and retain the recorded state and transaction behavior. |
| Ledger L5 · Low | Accepted · order evidence and re-anchor glossary wording | Q7/Q8 require the attributable proof and final-diff gate evidence. Capture proof first and run or rerun gates on the final diff. Confirm the glossary location at pickup under recon line 19 and ticket line 70. |
| Compass · Low | Accepted · resolve with Sentry F5 and Ledger L2 | Remove the empty heading, identify US3 ownership and keep the dependency order under Q7. |

## Read-only verification and freeze

**PLAN FROZEN.** Independent `speckit-analyze` after two Quill repair rounds found no open plan findings, uncovered requirements, constitution conflicts or broken task dependencies. Spec Kit prerequisites resolved the intended worktree. The task inventory is T001–T028 with five sequential phases and five checkpoints.

| Coverage | Verified task anchors |
|---|---|
| FR-001 and FR-002 · atomic staging, current eligibility and page-1 fetch | T007–T013 |
| FR-003 and FR-004 · concurrency, replacement, storage and retry | T002–T006, T008–T009, T012, T014–T018 |
| FR-005, FR-006 and SC-004 · current choices and unchanged combined ranking rules | T019–T023, T026 |
| FR-007 through FR-009 · Undo, transactional carry-over and idempotence | T009, T014–T018, T025 |
| FR-010 · seed wording | T002, T024 |
| FR-011, SC-001 through SC-003 and SMOKE-001 · test matrix and home proof | T005–T009, T014–T021, T025–T028 |
| FR-012 · internal naming and existing API contract | T003, T010, T023 and plan Constitution Check |

Patron was consulted once and Quill applied two consolidated repair rounds. No owner structural checkbox arose. Gate 1 remains pending. T001–T002 gate implementation on the merged DEV-588 base and the recorded pickup evidence.

---

## Gate 1 ruling

**Patron** gate1: provisional — granted. Basis: independent `speckit-analyze` after two Quill repair rounds found no open plan findings, uncovered requirements, constitution conflicts or broken task dependencies (this file, Read-only verification and freeze); all 16 Sentry/Ledger/Compass plan-challenge findings are adjudicated with S6-1 through S6-3 recorded; spec.md carries its What the User Will See outcome and SMOKE-001, plan.md Constitution Check proposes no violation, and no owner structural checkbox arose — no ticket-text change and no constitution departure under §2.3, so Gate 1 is Patron's to grant provisionally. Implementation stays gated on T001–T002 pickup evidence (DEV-588 merged, relay/retry/transaction-primitive confirmation) exactly as frozen; provisional status grants no scope beyond Q4.

---

## Phase 1 pickup anchor (T001–T002)

**Pickup confirmed.** `feature/DEV-589` in `[historical-development-root]/LamuFlix.worktrees/DEV-589` is anchored at `b9a623efd677009cc90ae43b1d74bc04ae4ef11f`, the merged DEV-588 base (PR #569). The DEV-589 note records the rebase. The scoped drift comparison from Phase A base `5eec4f0287f6902211244dad9f264b52c46cb6f4` to the pickup base shows the five approved spec additions with zero modifications or deletions under `specs/DEV-589/`. The merged `OutsideLibraryChoiceConfiguration` maps `outside_library_choices` with primary key `tmdb_id`. `RecommendationEndpoints.cs:52–64` provides the existing choice PUT and DELETE, and ADR 0057 records the choice policy and DEV-589 seeding. `EfRecommendationCandidateSource.cs:145–162` delegates both writes to `EfOutsideLibraryChoiceStore`. The ranking entry points are `EfRecommendationCandidateSource.cs:69–112` for the snapshot and `OutsideLibraryRanking.cs:77–110` for distinct-source agreement. (DEV-589 note lines 4–12 and recon-DEV-589 lines 20–21, 24–31.)

### Storage and transaction ruling

**Use no FK to `outside_library_choices.tmdb_id`.** The new table retains the marked-ID-first composite key and nullable year and poster path from S6-2 and FR-004. The merged DEV-588 model supplies the choice key and lifecycle for the application transaction. Both cleanup paths already require explicit deletion of recommendation rows, so this design keeps one cleanup mechanism and adds no cascade. Eligibility reads use the current choice. The shared transaction protocol enforces the parent/child lifecycle in the write paths, and T009, T014 and T015 verify it with real-database race and rollback scenarios. (Q3, Q4, Q6, S6-2, FR-003/004/007/008, SC-001/002, recon-DEV-589 lines 28, 37 and 39.)

- Use the Npgsql/PostgreSQL transaction pattern in `EfMovieRepository.cs:507–517,666–694`. Use a transaction-scoped advisory lock keyed to the choice TMDb ID before the authoritative read of the current choice row. Replacement, Undo and carry-over take the same lock before reading or mutating that choice and its recommendation rows. Fetch page 1 before opening the replacement transaction. In T009, use independent transactions with explicit barriers to prove each cleanup race in both commit orders, including holding replacement after recheck while cleanup waits. Cleanup-first must make replacement a no-op. Replacement-first must leave no rows after cleanup commits. (FR-002/003, SC-002, recon-DEV-589 lines 35 and 37.)
- `Movie.MarkEnriched` sets metadata, TMDb ID, recommendations and Enriched status. Carry-over applies the existing watched/review behavior under Q1 and Q6 and commits the movie update and explicit cleanup together in the enrichment persistence flow. Recon anchors both apply/save callers, `ProcessEnrichmentCommandHandler` and `ApplyEnrichmentResultCommandHandler`. The T024 glossary anchor is `CONTEXT.md:140–146`, which describes eligible library seeds and DEV-588 choices with zero seed weight. It gains the eligible marked-title source. (FR-008/009/010, recon-DEV-589 line 34.)

### Outbox and retry parity

- Extend the existing `IEnrichmentOutbox` seam with the marked-title fetch payload keyed by TMDb ID. `EfEnrichmentOutbox` stages it through the same scoped `LamuFlixDbContext` used for the choice write. Stage for every eligible PUT, including same-value refresh, and commit the choice and message atomically. Extend the type dispatch in the existing `OutboxRelayHostedService.cs:353–388,428–449`, which currently dispatches `EnrichmentRequested`, and use the existing RabbitMQ topology and routing conventions in `RabbitMqTopology.cs:146–171` and `EnrichmentRouting.cs:17–39`. The relay exists and supports the planned extension inside Q4. Preserve trace context. (FR-001/002, T010/T013, recon-DEV-589 lines 29–30.)
- Reuse `EnrichmentFailureClassifier` and `EnrichmentRetryPolicy`. The existing classifier treats HTTP 429 as rate-limited, timeouts/5xx and transport failures as provider unavailable, and other 4xx or invalid JSON as invalid responses. Honor caller cancellation. Read the existing options for the attempt cap and retry delay, which default to three attempts and 30 seconds. Use the existing delayed retry convention for rate-limit and quota exhaustion, retry eligible transient failures within the cap, and dead-letter nonretryable or exhausted deliveries under the existing routing convention. Use the existing retry attempt propagation and acknowledgement pattern. On terminal failure preserve the prior page and create no Movie or marked-title settlement state. T008 verifies parity after implementation. (FR-004/011, T008/T012, recon-DEV-589 line 36.)
- T011 reuses the existing `TmdbMetadataProvider.Signals.cs` page-1 reader and normalization for a bare marked ID through a narrow extension of the existing provider path. The confirmed relay, retry policy and outbound seam support pickup within Q4 and S6-3 without a new Core port, relay, retry pipeline or host. (FR-002/004, recon-DEV-589 lines 30, 35–38.)

### Minimum unnamed-file registration changes

| Existing path | Minimum change and acceptance mapping |
|---|---|
| `src/LamuFlix.Infrastructure/Persistence/LamuFlixDbContext.cs:8–9,36–42` | Expose the marked-title set and use the existing assembly configuration scan for its mapping. US1 scenarios 3–4 and FR-004 require page storage and replacement. SC-001 requires migration and persistence proof. |
| `src/LamuFlix.Infrastructure/Persistence/PersistenceServiceCollectionExtensions.cs:22–38,74–97` | Keep the existing scoped DbContext and store registrations. Add a scoped registration here only if a distinct persistence component needs DI. Its context must participate in the existing write transactions for US1 scenarios 1 and 3–6 and US3 scenarios 1 and 5 (FR-001/003/004/007/008). |
| `src/LamuFlix.Infrastructure/Adapters/MetadataProviderServiceCollectionExtensions.cs:36–60` | Reuse the registered provider. If DI needs an additional binding for the narrow page-1 entry point, bind it to the existing provider here. US1 scenario 3 and FR-002 require the page-1 fetch. |
| `src/LamuFlix.Infrastructure/RabbitMq/RabbitMqServiceCollectionExtensions.cs:40–50,56–75` | Add the hosted marked-title consumer and its required RabbitMQ registrations beside the existing enrichment registrations. US1 scenarios 3–6 and FR-002/003/004 require background delivery, replacement and retry. |
| `src/LamuFlix.Api/HandlerRegistration.cs:38–40,82–90` | Use this existing handler registration only if the consumer dispatches a new application handler through it. US1 scenarios 3–6 and FR-002/003/004 require the worker to reach the application behavior. The existing PUT and DELETE handler registrations already cover the choice API. |
| `src/LamuFlix.Api/Program.cs:45–55` | The API already composes persistence, metadata, RabbitMQ, handlers and the outbox relay. Reuse those calls. If an extension call is required to compose the new consumer or publisher binding, add only that call here for US1 scenarios 1 and 3–6 (FR-001/002/004). |

The registration map comes from recon-DEV-589 line 38. The relay's existing hosted registration in `src/LamuFlix.Infrastructure/Enrichment/OutboxRelayServiceCollectionExtensions.cs:11–24` already starts the relay, and `src/LamuFlix.Api/ApiEndpoints.cs:8–27` already maps the routes. Those registrations need no edit for the relay dispatch extension or choice API. T001–T002 satisfy the pickup checkpoint. This receipt records read-only evidence and implementation decisions. Runtime parity, migration, race tests and delivery gates are still due in their respective phases.

---

## Phase 5 step 4 ruling — T027 SMOKE-001 proof

**Patron** (a) Cog builds/runs a fakes-profile E2E/smoke proof for T027; no waiver, no structural escalation.

- Basis: `spec.md:19,99,114` (SMOKE-001, FR-011 delivery-PR proof, SC-003), `tasks.md:86` (T027), and Q7/Q8 above (attributable home proof is required closing-bar evidence); dropping it under (b) would drop a ticket acceptance criterion, which is a §2.3(a) owner escalation, not a Patron waiver on this record — Phase 5 step 2 gates (7745 tests, 87.5% mutation, recon-DEV-589-2/DEV-589 note line 52) prove the code paths, not the attributable before/after home outcome T027 exists to show.
- Fakes path is in scope and sufficient: recon-DEV-589 (default compose `Tmdb.Enabled=false`, so live TMDb cannot run there) and recon-DEV-589-2 (`docker-compose.yml:107-213` fakes profile: `api-fakes` with `docker/api.settings.fakes.json:27-30` TMDb enabled against `service-fakes`, plus `web-fakes` on localhost:3000) — same provider/consumer code path as the T008 fake-TMDb tests, no new dependency, project, schema, or public API under Q4/§2.3, so (c) `blocked: structural` does not arise.
- Cog scope: define the missing marked-title/qualifying-candidate fixture IDs and seed only inside the existing fakes/E2E fixture surface, drive Liked PUT → outbox/consumer page-1 → persisted marked-title rows → later home/`GET /recommendations/not-in-library` load, and capture before (candidate absent, one library seed) / after (candidate present, two distinct source IDs with reason evidence) observations for the delivery PR; T027 stays unchecked until that attributable proof is captured, and no live-TMDb or default-compose proof is required.
