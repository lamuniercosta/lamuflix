# Specification Quality Checklist: For You rows — one fetched composed feed, revealed locally

**Purpose**: Validate specification completeness and quality before planning and before the analyze pass
**Created**: 2026-12-12
**Feature**: [specs/DEV-603/spec.md](../spec.md)

**Readiness vs runtime**: Items below judge **spec measurability and drafting readiness** for Gate 1 and Keel's analyze pass. They are **not** runtime pass claims for the reveal, the assembled smoke cases, the gates or merge readiness.

## Content Quality

- [x] No implementation details beyond the frozen boundaries — **qualified pass**: FR/Scope name the ticket's own seams (the rows endpoint, `forYouReveal.ts` constants, `variant` on the carousel, the existing Library URL helper, `--library-grid-min`) because the grill froze them in `CONCLUSIONS.md` Q2–Q12; they are decided constraints, not inventable stack choices
- [x] Focused on user value and business needs
- [x] Written for non-technical stakeholders — **qualified pass**: the three SMOKE checks and the user stories stay in screen terms; frozen technical citations sit in FR and Dependencies for the Gate 1 reviewer
- [x] All mandatory sections completed

## Requirement Completeness

- [x] No `[NEEDS CLARIFICATION]` markers remain
- [x] Requirements are testable and unambiguous — **closed by Ruling R1 and the Q8/Q9 amendments**: the card's single evidence line is the sibling `evidenceLine?: string | null` prop with the array `evidence` prop untouched (`brief.md` Ruling R1; [ADR 0060](../../../docs/adr/0060-for-you-rows-client-reveal.md)), and the feedback handoff is the confirmed `MovieFeedbackFlags` signal over the existing watched and review action set with a per-occurrence `feedbackScopeKey` (`CONCLUSIONS.md` Q8 amendment, Q9 amendment)
- [x] Success criteria are measurable — **spec measurability**, not runtime evidence yet
- [x] Success criteria are technology-agnostic — **qualified pass**: SC stay observation-oriented; named seams appear only where the grill froze a boundary (reveal counts, card size token, one request per mount)
- [x] All acceptance scenarios are defined
- [x] Edge cases are identified
- [x] Scope is clearly bounded, with an explicit out-of-scope list and the file envelope
- [x] Dependencies and assumptions identified

## Feature Readiness

- [x] All functional requirements have clear acceptance criteria
- [x] User scenarios cover primary flows and are independently testable
- [x] Feature meets measurable outcomes defined in Success Criteria — **readiness of written outcomes**, not executed runtime pass
- [x] Every `[assumed]` item in the spec maps to `ASSUMPTIONS.md` A1–A5, and no ticket-fixed value is tagged assumed

## User-Visible Outcome

- [x] "What the User Will See" names each visible change by page or component
- [x] Each visible change has a SMOKE-### check in user terms that can run against the Compose stack
- [x] What each visible change needs to show up in a plain `docker compose up` is listed (rows endpoint merged, `/explore` landed, a positive library signal)

## Gates and evidence

- [x] The verification envelope is the `web-implement` set only, with no claimed .NET gate for a web-only diff
- [x] Scope-empty `SKIPPED` / `SKIP` / `Could not run` are excluded from any green verdict
- [x] The size L ADR obligation is stated and discharged by [ADR 0060](../../../docs/adr/0060-for-you-rows-client-reveal.md), drafted by Keel under the Conductor-claimed number and not edited by this ticket
- [x] The review cap and the three axis reports are stated

## Notes

- House style (DEV-595, DEV-594, DEV-572 precedent): FR/SC cite brief and ruling anchors plus named existing seams as frozen ticket boundaries, and the generic "no implementation details" lines are marked **qualified pass** for those citations.
- Validation iteration 3 (2026-12-12, challenge fixes applied): Patron's Q8/Q9 amendments are recorded verbatim in `CONCLUSIONS.md` and carried through `spec.md` (Clarifications, Scope item 5, vocabulary, US3, FR-004/006/015/018/024, SC-002/007/010, Edge Cases, Assumptions), `plan.md`, `tasks.md` (T013–T015, T019, T021) and both checklists; Compass C1/C2 ("while unrevealed rows remain", "under its title") and Ledger M2/L2/L3 are applied. No open `needs decision:` and zero §2.3(a)/(b) owner escalations.
- Validation iteration 2 (2026-12-12, Ruling R1 applied): the single drafting item escalated in iteration 1 — the card evidence prop shape — is closed by `brief.md` Ruling R1 and ADR 0060; no open `needs decision:` remains, and `spec.md` FR-015/FR-017, `plan.md` and `tasks.md` T013/T014 cite the ruling instead.
- Validation iteration 1 (2026-12-12): every other item passed against the grill-closed brief Q1–Q12 and `CONCLUSIONS.md`.
- This checklist judges drafting readiness only. The reveal, the badge and evidence rules and the in-place action are earned by tasks.md T005–T018; all three SMOKE cases by T019; and the gates in T021.
- Challenge-fix iteration 4 (2026-12-12): the reread's five repair items are applied — the feedback baseline claim now separates the existing outcome/status response, the current store reconciliation and the new opt-in callback (T013–T014); the envelope is one statement across FR-015/FR-024/SC-010 with the two display props split from the two optional Q8 feedback props; the per-path feedback matrix is executable in plan.md Verification and T014–T015; T020/T021 now run the refactor, then the gates, then the after shots; and the duplicate plan step 8 is gone with the exhaustion assertions assigned to T005/T007. Earlier iteration notes below keep their round order as history.
