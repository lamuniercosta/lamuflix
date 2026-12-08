# DEV-588 Conclusions

## Q1 - PRODUCT.md reconciliation after amending ADR is Accepted
**Ruling: Approved - narrow PRODUCT.md section 1 (Positioning) wording update only, made alongside the CONTEXT.md amendment and only after the amending ADR is Accepted.**
- Basis: specs/PRODUCT.md:27-28 - a ticket Scope & Technical Design is authoritative; recon-DEV-588:20-26 shows the ticket explicitly requires the ADR amendment and local per-title feedback on Not in your library yet, so aligning PRODUCT.md executes the ticket, it does not change it (no section 2.3 owner escalation).
- Basis: specs/PRODUCT.md:16 (and CONTEXT.md:140-142 per recon-DEV-588:10-11) still calls the section read-only with no Not interested behavior, which the Accepted ADR supersedes; leaving it stale would contradict the ADR, CONTEXT.md, and ticket.
- Scope limit (PRODUCT.md section 5 care item 6, file scope): rewrite only the Not in your library yet sentences in section 1 Positioning; For You and Related remain library-only per specs/PRODUCT.md:16; no other PRODUCT.md wording, dependency, schema, or API change is authorized by this ruling.

### Exchange

**Keel asked**

> [from Keel] /grill-with-docs DEV-588. Q1: After the amending ADR is Accepted, how should we reconcile the stale read-only statement in PRODUCT.md? I recommend a narrow wording update alongside CONTEXT.md, as the ticket requires local per-title feedback and PRODUCT.md section 3 gives ticket scope authority. This adds one document to the explicit scope, while For You and Related remain library-only. Evidence: notes DEV-588 and recon-DEV-588 lines 10-13, 20-26, live DEV-588 Wanted 1-2, PRODUCT.md sections 1, 3, 5 and charter section 2.3. The grill plans the ADR-first gate, with ADR number and acceptance handled at the ADR step. Please rule on this one decision and cite the basis.

**Patron answered**

> Q1 ruled: Approved - narrow PRODUCT.md s1 Positioning wording update only, alongside CONTEXT.md and only after the amending ADR is Accepted; For You and Related stay library-only. Basis: PRODUCT.md:27-28 ticket Scope authority makes this ticket execution not a ticket change; PRODUCT.md:16/CONTEXT.md:140-142 read-only wording is superseded by the Accepted ADR (recon-DEV-588:10-11,20-26); PRODUCT.md s5 care item 6 file-scope is ruled here and limited to those sentences. Recorded and committed (c5fe2557) at specs/DEV-588/CONCLUSIONS.md in worktree feature-588-spec.

---

## Q2 - Atomic writes and absent local card snapshots

**Keel asked**

> [from Keel] DEV-588 grill Q2 in [historical-development-root]/LamuFlix.worktrees/feature-588-spec, branch feature/588-spec. Evidence: DEV-588, recon-DEV-588 lines 12-14 and 22-25, ticket Wanted 3-5 and Done when. What write semantics should Quill specify when a caller repeats a PUT, sends a different choice for an existing title, or clicks a card whose snapshot aged out before the request? I recommend a local metadata lookup by TMDb ID in persisted recommendation contributions, atomic one-row-per-ID write, identical choice as a true no-op including timestamp, and a different valid choice as a replacement of that row without adding a UI edit route. Capture clicked-card metadata via the local source and use injected UTC time. Preserving the ticket's choice-only body and 204/400 contract leaves an unresolved case if no local snapshot exists at all. Please rule on that boundary explicitly, including whether authorizing any new response or field would require an owner checkbox. Please reply in chat and leave the artifacts to Keel.

**Patron answered**

> [from Patron] Ruling: Adopt Keel's semantics as specified, with the no-snapshot fallback below; no new response status or body field is authorized.
>
> • Repeat/differ: one atomic row per TMDb ID (unique key); identical valid PUT is a true no-op — choice, captured title/year/poster, and original UTC timestamp unchanged; a different valid choice atomically replaces choice and timestamp (TimeProvider.GetUtcNow()) in that same row, with no UI edit route and no second row — basis: ticket Wanted 3–4, Done-when API tests, recon-DEV-588:22–23.
> • Aged-out/no snapshot: resolve metadata only from the local persisted recommendation-contribution source captured at click time (recon-DEV-588:12–13); if no local snapshot exists at all, still return 204 and store the ID + choice + UTC with title/year/poster null (schema for the ticket's own table must allow this) — the ID alone drives row exclusion (Wanted 5), and nothing is fabricated or fetched from TMDb/OMDb on the PUT path.
> • Escalation boundary: any 404/409/422 (or other new status), any added request/response field (e.g. client-sent metadata), or refusing/stretching 400 beyond ID = 0 / choice outside the closed set would change the ticket's closed choice-only 204/400 API (Wanted 4), so it is blocked: structural requiring an owner checkbox under charter §2.3(a) / PRODUCT.md §5 care item 4 — Quill must not invent it in the spec.
>
> Keel transcription note: Wanted 4 defines invalid IDs as ≤ 0, so the brief preserves that literal range.

---

## Q3 - Undo notice placement

**Keel asked**

> [from Keel] DEV-588 Q3, [historical-development-root]/LamuFlix.worktrees/feature-588-spec branch feature/588-spec. Where should the single Undo notice appear? I recommend directly under the row heading, a stable in-section position that stays visible when the last card leaves and avoids needing a shared notice system. Keep the ticket copy, polite announcement and keyboard access. DEV-588 Wanted 8 and Open points, recon-DEV-588 lines 14-15, and the DEV-588 note (no ui tag) are the basis. Please reply here. Keel will record the exchange.

**Patron answered**

> [from Patron] Ruling: Approved — the single Undo notice sits directly under the “Not in your library yet” row heading, inside that section.
>
> • Basis: ticket Wanted 8 fixes the copy, 10-second visibility, one-at-a-time replacement, keyboard focus, and polite live-region announcement; placement is the ticket’s open point.
> • Basis: the open point’s fallback is “under the section header” when no shared app notice exists, and recon-DEV-588:14–15 shows only the section’s own component/API — no shared notice system in scope (no ui tag on DEV-588, so none is to be built).
> • The in-section position stays stable and visible when the clicked card leaves, when the last card empties the row, and across the refetch, without tying Undo to viewport position.

---

## Q4 - Undo mutation ordering and failure recovery

**Keel asked**

> [from Keel] DEV-588 Q4, [historical-development-root]/LamuFlix.worktrees/feature-588-spec branch feature/588-spec. Approve this Undo race policy? Start 10s on click. Undo restores the card immediately, but DELETE waits for that PUT to succeed. If PUT fails, restore just that card and show the save error. If DELETE fails, re-hide the card and announce Undo failed. A newer click owns the single notice; stale responses never change it or resurrect other hidden IDs. Basis: DEV-588 Wanted 7-8 and recon-DEV-588 lines 12-15. This keeps the existing section and query API; no new route or dependency.

**Patron answered**

> [from Patron] Ruling: Approved — adopt that Undo race policy exactly.
>
> • Basis: ticket Wanted 7 requires the card to leave at once, return with a “choice was not saved” error if the PUT fails, and refetch on success; serializing DELETE after that title’s PUT succeeds prevents a delete-before-create race from resurrecting the choice.
> • Basis: ticket Wanted 8 allows one notice only and makes the earlier choice final when a newer click replaces it; keying every response by TMDb ID and notice ownership ensures stale PUT/DELETE results affect only their own card and never clear, replace, or resurrect another title’s state.
> • On DELETE failure, re-hiding the card matches the still-persisted choice, and “Undo failed” goes through the same polite live region; the 10-second timer runs from the click. No new route, dependency, or shared notice system is authorized (recon-DEV-588:12–15).

---

## Q5 - Review and remediation closing bar

**Keel asked**

> [from Keel] DEV-588 Q5, [historical-development-root]/LamuFlix.worktrees/feature-588-spec branch feature/588-spec. Approve the review closing bar for DEV-588? I recommend that Critical/High findings with a verified concrete failure, any proven frozen acceptance or contract violation at any severity, and applicable red required gates block. Limit fixes to the ADR/doc alignment, choice storage/API, exact-ID pre-evidence filtering, card/Undo, and their verification. Cap at two review rounds and two fix commits per round; carry unresolved blockers to owner review with the PR. Basis: DEV-588 Done when, recon-DEV-588, task-pipeline and agent-pipeline Loop Discipline.

**Patron answered**

> [from Patron] Ruling: Approved — that is the DEV-588 review closing bar.
>
> • Blockers are only: Critical/High findings with a verified concrete failure, a proven violation of a frozen acceptance criterion or contract at any severity, and an applicable required gate that is red; unverified or out-of-scope findings do not block.
> • Fixes stay inside ADR/doc alignment, choice storage/API, exact-ID pre-evidence filtering, card/Undo behaviour, and their verification (DEV-588 Done-when; recon-DEV-588 scope) — no scope growth to DEV-589/DEV-590 work.
> • Cap: two review rounds, at most two fix commits per round; anything still unresolved at the cap goes to owner review on the PR as a named blocker, not into a third round.

---

## Q6 - Delivery sequence, design pass, and delivery evidence

**Keel asked**

> [from Keel] DEV-588 Q6, [historical-development-root]/LamuFlix.worktrees/feature-588-spec branch feature/588-spec. Approve the delivery sequence from DEV-588 and recon-DEV-588? ADR Accepted first; glossary and Product alignment; confirm DEV-587 merged before ranking edits; real DB storage proof, API and pre-provider exclusion tests; generate OpenAPI and TS; use existing For You styles for the ticket design pass within the web task (no separate Palette handoff, no ui tag), then component/e2e regressions and home-library before/after evidence. Apply Size M backend and web gates. This keeps build tasks dependent on Gate 1 and adds no new layer or dependency.

**Patron answered**

> [from Patron] Ruling: Approved — adopt that delivery sequence for DEV-588.
>
> • Order is binding: amending ADR Accepted first (ticket Wanted 1 bars all other work before it), then CONTEXT.md glossary and the Q1-ruled narrow PRODUCT.md alignment, and DEV-587 confirmed merged before any ranking-code edit (ticket Needs).
> • Proof order follows the contract chain: real-database storage proof, API and exact-ID pre-provider exclusion tests, then regenerated openapi.json → generated TS types; no hand-rolled web types, new layer, or new dependency.
> • Web work stays in the existing For You styles within the web task (no Palette handoff, matching the absent ui tag), closing with component/e2e regressions, home-library before/after evidence, and the Size M backend and web gates — all build work remains behind Gate 1.

---

## Q7 - Principle V and the ticket's 400 responses

**Keel asked** whether the two public input bounds can be enforced as prechecks before dispatch, preserving the ticket's 400 responses through shared ProblemDetails while keeping the 422 mapping for FluentValidation decorator failures.

**Patron ruled** that an ID ≤ 0 is a domain precheck and an unrecognized choice is a token precheck. Both run before a valid typed command exists and return the required RFC 7807 400 through shared ProblemDetails with `traceId`. Dispatched commands retain FluentValidation decoration and the sole exception handler's `ValidationException` → 422 mapping. Basis is constitution.md lines 265–266 and 817–835, ticket Wanted 4, brief.md API scope and FR-008. No constitution departure or owner checkbox is required.

## Phase 2 step 6 plan challenge adjudication

Reviewed `feature/588-spec` at `c5fe25577676621f47ab8c4522221e6990609cf9` plus the uncommitted DEV-588 drafts. References below use the three `findings-DEV-588-<axis>` notes, the verbatim ticket in `recon-DEV-588:20–105`, and Q1–Q7 above. All 24 findings are dispositioned. Accepted portions refine how the existing scope is delivered or verified. No §2.3 owner checkbox is required.

| Finding | Disposition and basis |
|---|---|
| Sentry R-01 | Accept. Q2, Wanted 3–4 and FR-005 require atomic behavior under competing writes. Specify a database-atomic insert/update with same-choice no-op, or equivalent serialization. A uniqueness catch alone cannot prove replacement semantics. Require concurrent real-DB first-write and repeat/replacement proof in T008/T009 plus 204 coverage in T016. |
| Sentry R-02 | Accept. Wanted 3–4 explicitly define both sets. Verify all three wire-to-store pairs, readback and the exact generated wire set in T010/T016/T019. |
| Sentry R-03 | Accept. Q4 explicitly requires TMDb ID and notice ownership. Require per-click operation identity and a same-display-title/different-ID regression in FR-013/T018/T022. |
| Sentry R-04 | Accept. Wanted 7 and Q4 require a save error for that card even when a newer operation owns the notice. Use the card's own error state independently of the notice and test failed superseded PUT in T017/T018/T022. |
| Sentry R-05 | Accept state-safety coverage, reject a new error or retry UI. Wanted 7–8 and Q4 require correct local state after writes. Retain mutation-consistent membership on a failed fetch after either 204, remove duplicate refill on Undo, and preserve existing row error treatment in T018/T022. |
| Sentry R-06 | Accept. Wanted 5, FR-002 and SC-003 require a committed choice to take effect on the next query. T015/T016 prove immediate write visibility and zero candidate-specific provider calls for the marked ID. |
| Sentry R-07 | Accept the nullable-field and clock-advance proof in T008 under Q2 and SC-002. Reject a mandated extra database CHECK or new standalone store validation contract. Q7 already defines the public precheck and dispatched command validation, and the pinned failure argument relies on a hypothetical new caller. |
| Sentry R-08 | Accept missing/null choice inside an otherwise parsed object as outside the closed set under Wanted 4/Q7. Prove pre-dispatch 400 with traceId. Reject new endpoint-specific transport, route-binding, content-type or extra-field rules. Keep existing host behavior for requests that cannot bind. |
| Sentry R-09 | Accept. Q4 and Wanted 8 start the window at click time. Use fake client timers to prove expiry, replacement reset and notice accessibility; server UTC serves storage only. |
| Sentry R-10 | Accept identity-based restoration proof against a reordered/refilled response and the existing empty behavior once the notice ends. Wanted 8/Q3 require the previous position and stable notice; no added empty-state copy. |
| Ledger F1 | Accept mutation-safe Enumeration construction per AGENTS.md and Constitution Coding Conventions. Cite the documented convention and the supplied example by symbol; an exact implementation path is unnecessary to the plan. |
| Ledger F2 | Accept. T014 currently assigns lookup to the endpoint task. Q2, Principles I/II and Wanted 3–4 place the local snapshot lookup and atomic persistence behind dispatch in the handler/store path using the existing approved recommendation boundary. No new port, layer or dependency. T008/T016 retain proof. |
| Ledger F3 | Accept the explicit gate inventory and property coverage for the same-ID invariant. Follow task-pipeline Phase 3: Gauge runs mutation on all eligible changed production C# projects at the designated stage; thresholds and exact harness statuses apply. Reject a separate architect run. |
| Ledger F4 | Accept. Remove the T008 parallel marker and parallel execution ambiguity. Keep backend TDD optional and backend proofs mandatory; the task-pipeline web lane still requires red/green coverage. |
| Ledger F5 | Accept one mapping and exact contract tests; reject dropping either representation. Wanted 3 explicitly prescribes the stored values and Wanted 4 explicitly prescribes the wire values, so the distinction needs no convention inference. |
| Ledger F6 | Accept generation ownership and generated-only web consumption under Q6 and Constitution API and Contract Rules. Cite the committed Verify OpenAPI drift check and existing TypeScript generation check by purpose. An unverified executable name is outside this plan decision. |
| Ledger F7 | Accept. Keep observable 400, ProblemDetails/traceId and post-dispatch 422 boundaries in spec per Q7; keep FluentValidation, decorator and exception-handler implementation details in plan/tasks. |
| Ledger F8 | Accept as scope confirmation. Q1 limits the Product wording change; Q3/Q4 cover notice survival and Undo failure. T003 already limits the exact scope and delivery review verifies that diff. No escalation or extra behavior. |
| Ledger F9 | Accept. Constitution IX requires real Postgres/Testcontainers proof for T008/T016, existing API host/provider fakes, and established assertion/mocking conventions. State the repo test naming and AAA practices without restructuring the suite. |
| Ledger F10 | Accept. Cross-reference the existing comment restrictions and three exemptions from AGENTS.md/Constitution in the task implementation notes, including changed web code. |
| Compass F-001 | Accept. Wanted 7/Q4 require the rolled-back operation to clear its own notice only; the newer notice survives. Cover both ownership cases. |
| Compass F-002 | Accept the race and preserve the required PUT-success refetch under Wanted 7/Q4. Guard its result against undoing the optimistic restoration, including out-of-order completion; keep the post-DELETE reconciliation. |
| Compass F-003 | Accept. Consuming a notice on activation enforces the single Undo action under Wanted 8/Q4. Test dismissal and duplicate activation prevention. |
| Compass F-004 | Accept. Copy the exact three icon-and-label pairs from Wanted 6 into FR-009 and T021 and cover them in the component checks. |

### Repair round 1 read-only analysis

Round 1 covered the main review decisions. The read-back found residual endpoint ownership in T014 (Ledger F2), missing unknown-token and HTTP concurrency proof in T010/T016 (Sentry R-01/R-08), remaining framework details in FR-008 (Ledger F7), and T022's incomplete task-level wiring of FR-010–FR-013. It also found a same-ID ordering gap: a new PUT after the restored card is clicked could arrive before the older Undo DELETE and be erased by it. Preserve user-action order for writes on that ID and guard both notice and card state with operation ownership. This enforces Wanted 7–8 and Q4 without changing the ticket scope or API.

### Final read-only Spec Kit analysis

With `PYTHONUTF8=1`, prerequisites resolved the canonical DEV-588 spec, plan and tasks in the named worktree. The final Quill correction restored DELETE-request failure coverage separately from failed refetch after an accepted DELETE and removed duplicated same-ID scenarios. The independent review of the final drafts found zero open cross-artifact findings and no unresolved constitution conflict.

| Requirement | Primary implementation or verification tasks |
|---|---|
| FR-001 | T005–T010, T013–T014 |
| FR-002–FR-003 | T004, T011–T012, T015–T016 |
| FR-004–FR-006 | T006–T010, T013–T014, T016, T019 |
| FR-007–FR-008 | T010, T013–T014, T016, T020 |
| FR-009 | T017, T021 |
| FR-010–FR-013 | T017–T018, T020, T022 |
| FR-014–FR-015 | T023–T026 |
| SC-001 | T011–T012, T015–T018, T021–T022 |
| SC-002 | T008–T010, T016, T026 |
| SC-003 | T011–T012, T015–T016 |
| SC-004 | T017–T018, T022, T024 |
| SC-005 | T023–T026 |

All 15 FRs and 5 SCs map to work across 26 unique tasks. T001–T004 preserve the ADR acceptance and DEV-587 prerequisite, T008 precedes dependent API work, T016 precedes T019 contract generation, and generated contracts precede web consumers. T017/T018 retain sequential red-before-green coverage for the matching implementation. The Size M gate inventory remains at delivery.

**PLAN FROZEN.** All 24 challenge findings are dispositioned and accepted repairs have been independently checked. Ready for Patron to set `gate1: provisional`. No structural owner checkbox is required. Owner Gate 1 approval and Build remain pending. The freeze applies to the uncommitted DEV-588 planning files on `feature/588-spec` at `c5fe25577676621f47ab8c4522221e6990609cf9`.
