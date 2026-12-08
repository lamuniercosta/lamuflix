# DEV-594 grill conclusions

## Q1. Live SubDL v2 evidence unavailable to seats

**Keel.** What should Phase 2 do when the ticket requires live SubDL v2 evidence before settling the language mapping and fixtures, and Wisp confirms that evidence is unavailable to seats? Keel recommends retaining it as a pre-Gate-1 evidence dependency and asking the owner to supply scrubbed evidence through Bernstein, with a draft-PR evidence checkbox if Patron judges a draft appropriate. Inferring the mapping or waiving the evidence would alter the ticket Phase A requirement.

**Patron.**

[from Patron] DEV-594 Q1 ruling: CONFIRMED WITH CLARIFICATION - retain live SubDL v2 evidence as a pre-Gate-1 dependency; the grill and Phase 2 drafting may proceed and close on evidence-independent questions, but the hold applies at spec completion and Gate 1.
Basis:
- Ticket Phase A recon (recon-DEV-594 lines 49-54) requires one real SubDL v2 search with and without languages, recording accepted codes for at least pt-BR, pt, en, es and ko plus case sensitivity, the response language field and its values, and whether a Brazilian Portuguese code exists; lines 56-58 require fakes recorded from that shape, and lines 82-85 require the live receipt. An inferred mapping or a waiver drops that delivery, so either would be blocked: structural as a ticket change under specs/PRODUCT.md section 5; neither is adopted.
- Wisp follow-up (recon-DEV-594 lines 106-108) confirms no scrubbed live probe evidence exists in the worktree or notes and none is available to seats, while lines 100 and 30 confirm docs and fixtures do not establish live v2 behaviour; therefore the mapping table, pt-BR availability, case sensitivity, response-field values and replacement fakes stay explicitly pending in spec.md and must not be settled from docs, the current en fixtures, or inference.
- Completion path before Gate 1: the owner supplies scrubbed with-and-without-languages response bodies through Bernstein; Keel records the codes, field and sanitized bodies in spec.md, replaces the fakes per lines 56-58, and only then may speckit-analyze run clean and Patron mark gate1: provisional. A draft spec PR may carry this as an evidence-request checklist item, not as a section 2.3 owner-decision checkbox, because supplying evidence changes no ticket scope, acceptance or constitution term; Gate 1 stays closed until the evidence lands regardless of the draft.
