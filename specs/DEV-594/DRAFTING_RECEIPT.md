# DEV-594 drafting receipt (Quill)

**Date**: 2026-12-08
**Worktree**: `F:/Dev/LamuFlix.worktrees/feature-594-spec`
**Branch**: `feature/594-spec` (verified with `git branch --show-current`)
**HEAD**: `ef12de40194d3a56e7205a4170eeaf178da72b8c` (verified with `git rev-parse HEAD`; no commits made). The brief and the DEV-594 note name intake base `187f0bea`; the branch carries one further commit, `ef12de40 DEV-594 - Record Q1 live SubDL evidence ruling`. Reported, not resolved here.
**PYTHONUTF8**: 1

## Fix round 2 — Keel /speckit-analyze list (applied 2026-12-08)

All three numbered items applied to `tasks.md`, with `plan.md` aligned only in its review and hosted-check closure step. No other change made; the Q1 hold and every pending evidence entry are preserved.

1. **T000 checkpoint** — the checkpoint now separates the per-language verdict from the other evidence fields: (a) a recorded code or a confirmed no-code verdict is recorded separately for every catalog language, and (b) request case sensitivity, the actual response language field and its values, Brazilian Portuguese availability and both scrubbed fixture inputs (with `languages` and without) each carry their own recorded entry; no field is satisfied by another field's evidence.
2. **T022–T023** — T022 now authors the single integration test flow: one execution searches for `Portuguese (BR)`, asserts the known mapped `pt-BR` fake response returns at least one Brazilian Portuguese SubDL row, asserts the `pt-BR` group contains only Brazilian Portuguese rows including that returned row, then selects that returned SubDL row, runs the normal download and checks the written bytes. T023 explicitly extends that same flow rather than adding a second test, asserting the `-pt-BR.srt` sidecar bytes, the track label and the download record.
3. **T035–T039** — T035 keeps the initial feature-diff review with frozen findings; T036 applies at most two fix commits; T037 is one unambiguous round-two review, run only if round-one findings remain open after T036, reviewing the round-one fix diff against the frozen round-one findings, with at most two further fix commits; T038 returns above-bar survivors at the cap to Patron and withholds clearance; T039 re-runs the local delivery gates and confirms green hosted checks on the final delivery head after any review fixes, and confirms clearance against both the T038 disposition and those receipts. Phase 8 checkpoint, phase dependencies and the incremental-delivery line were aligned. `plan.md` Verification Approach step 7 carries the same single-round-two rule and the final-delivery-head receipts.

Needs decision: none. Needs recon: none.

## Fix round 1 — Keel /speckit-analyze list (applied 2026-12-08)

All five numbered items applied to `spec.md`, `plan.md` and `tasks.md`; no other change made.

1. **File scope** — `plan.md` source tree: `SubDlSubtitleProvider.Log.cs` is now `(NO EDIT — any edit returns to Patron)`; the conditional log-line permission is removed. Structure Decision and Scale/Scope state that Q3 permits exactly the two named implementation files, the Q2 reason declaration and the acceptance-required test/fake wiring, and that any further production file edit returns to Patron. `tasks.md` T003 and T032 list `SubDlSubtitleProvider.Log.cs` as untouched.
2. **Test sequencing** — `tasks.md`: T021 (recorded fixture and matching setup) moved into Phase 2 immediately after T005 and before every adapter test that relies on the mixed response (T006, T007, T009 depend on it). Phase 3 is now the adapter slice including the zero-request guard and proof (T006–T009, T017, T018, T012–T014, T019, T020); Phase 4 is the provider-neutral handler slice (T010, T011, T015, T016), so the zero-request work completes before the handler slice per brief Test strategy and Q3. Confirmed no-code wording replaces "no verified code" in `spec.md` and `tasks.md`; parallel flags removed from tasks sharing a file (T006–T009, T017, T018, T010, T011, T021); assertions for correct behaviour on each path retained and strengthened.
3. **Route and regression proof** — `spec.md` SMOKE-002, US4, FR-011, FR-016, FR-017, SC-005, SC-006 and the corresponding `plan.md` / `tasks.md` text now require a known mapped `pt-BR` fake response returning at least one SubDL row in Brazilian Portuguese, selected and downloaded in the same test flow, so an empty or OpenSubtitles-only result cannot satisfy it; require the omitted `languages` value to select the mixed body at the HTTP boundary and the missing-filter regression to fail on request verification even if the adapter or handler removes wrong-language rows; clarify that OpenSubtitles compatibility preserves correctly matching rows and existing grouping while wrong-language rows are deliberately dropped; and keep the no-code outcome on the existing provider state and reason mechanism with no new UI rendering or copy on this `ui:none` ticket.
4. **Delivery closing bar** — `plan.md` Verification Approach gains a review and hosted-check closure step and `tasks.md` gains Phase 8 (T035–T039) after the delivery gates: all three axes (Sentry, Ledger, Compass), the concrete in-scope through-Low bar, review round one on the feature diff and each subsequent fix diff reviewed against the prior frozen findings, two rounds and at most two fix commits per round, Patron disposition with withheld clearance for above-bar survivors at the cap, and green hosted checks on the delivery head. T034 adds the FsCheck property as an explicit test addition before T027 runs its suite. Exact gate dispositions preserved.
5. **Spec precision** — FR-005 and SC-002 now state one subtitle search for a searched language with a verified mapping, zero outbound requests for a confirmed no-code language, and preservation of the existing identity lookup and total request budget. The evidence record and T000 explicitly allow a confirmed no-code verdict for each catalog language. The alias edge case is generic, with no named example.

Needs decision: none. Needs recon: none. The Q1 owner-evidence hold, all PENDING values, the specs-only boundary and the positive `pt-BR` acceptance examples are unchanged.

## Commands run

- `/speckit-specify` — wrote `specs/DEV-594/spec.md` and the quality checklist `specs/DEV-594/checklists/requirements.md`. `.specify/feature.json` already resolved to `specs/DEV-594`; no branch or feature-directory creation was performed.
- `/speckit-plan` — wrote `plan.md` to the `IMPL_PLAN` path returned by `setup-plan.ps1 -Json` (`C:\Users\lamun\AppData\Local\LamuFlix\artifacts\LamuFlix\DEV-594\plan.md`), plus `specs/DEV-594/research.md`, `specs/DEV-594/data-model.md` and `specs/DEV-594/quickstart.md`. No `contracts/` directory: the feature changes no public interface (FR-020).
- `/speckit-tasks` — wrote `specs/DEV-594/tasks.md` at the `TASKS_PATH` returned by `setup-tasks.ps1 -Json`, and mirrored it to the private ticket directory.
- Supporting: this receipt.
- **Not run**: `/speckit-clarify` (not asked for; the four Patron rulings leave no ambiguity to ask about, and the only open items are evidence, not decisions); `/speckit-analyze` (Keel-owned — Quill applies fix lists only); `/speckit-checklist` (not asked for; the specify-step requirements checklist is written); the `before_specify` hook `grill-with-docs` (already closed at the brief); the `after_tasks` hook `speckit-analyze` (same ownership reason).

## Sources used (decisions vs facts)

- Decisions: `specs/DEV-594/brief.md` (Drafting and Gate 1, Frozen scope, File scope, Test strategy and task order, Gate expectations and closing bar) and `specs/DEV-594/CONCLUSIONS.md` Q1–Q4.
- Facts: `recon-DEV-594` (behaviour and code map `:8–12`, existing tests and fixtures `:14–19`, §2.3 assessment `:21–23`, verbatim ticket Scope `:34–65`, Acceptance `:67–86`, named file boundaries `:88–96`, SubDL request/response language rules `:98–100`, live-probe follow-up `:106–108`); `specs/PRODUCT.md` §§2–5; `.specify/memory/constitution.md` cited only in `plan.md`; `src/LamuFlix.Core/Features/Subtitles/SupportedSubtitleLanguages.cs` read for the 52-entry catalog enumerated in the spec's evidence record.
- Quill owns: `spec.md`, `plan.md`, `tasks.md`, `research.md`, `data-model.md`, `quickstart.md`, `checklists/requirements.md`, this receipt.
- Not edited (other owners): `brief.md`, `CONCLUSIONS.md` (Keel/Patron); the live evidence entries (owner through the Conductor, recorded by Keel); any ADR (Keel).

## Decisions not invented

- No mapping value, case-sensitivity answer, response field name, value shape, Brazilian Portuguese availability or fixture body is written. Every one is recorded as PENDING in `spec.md`, `research.md`, `data-model.md` and `quickstart.md`.
- No `ASSUMPTIONS.md`: the brief records four Patron rulings and no assumed decisions; the spec's Assumptions section says so.
- No `contracts/` directory: no public interface changes (FR-020).
- No ADR: the change adds no port, project, layer or dependency. ADR authorship is Keel's if a reviewer judges one necessary.
- No new file name is invented for the sanitized fixture inputs: none exist yet, so nothing is staged. `spec.md` records where they are staged when they arrive.
- The seat that runs the live receipt is left to the Conductor; no seat name is invented.

## needs decision

- none

## needs recon

- none

## Notes

- The Q1 evidence hold applies at spec completion and Gate 1. This draft closes only the evidence-independent questions; Gate 1 stays closed until the pending entries are filled.
- If the evidence shows SubDL has no Brazilian Portuguese code, the zero-request rule applies to `pt-BR` and the spec returns to Patron before completion; the positive `pt-BR` acceptance examples are preserved as written (FR-022).
- Private mirrors: `C:\Users\lamun\AppData\Local\LamuFlix\artifacts\LamuFlix\DEV-594\plan.md` and `...\tasks.md`. The worktree copies under `specs/DEV-594/` are byte-identical.
- No production edits, no test edits, no commits, no gate runs.

## Files written / updated

- `specs/DEV-594/spec.md`
- `specs/DEV-594/checklists/requirements.md`
- `specs/DEV-594/research.md`
- `specs/DEV-594/data-model.md`
- `specs/DEV-594/quickstart.md`
- `specs/DEV-594/plan.md` (+ private mirror)
- `specs/DEV-594/tasks.md` (+ private mirror)
- `specs/DEV-594/DRAFTING_RECEIPT.md`

## Final matching hashes (worktree = private)

- plan.md: `2806868785A8E7D3AFF200C41DBF015D3B5012713346049CAF2C276B3EF51B38`
- tasks.md: `F88D67016100E4035F875729FA7E505EF8660DD5932C0B38267F416DF0EE2345`
