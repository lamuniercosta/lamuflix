# DEV-594 drafting receipt (Quill)

**Date**: 2026-12-08
**Worktree**: the `feature/594-spec` worktree (the one containing `specs/DEV-594/`)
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
- `/speckit-plan` — wrote `plan.md` to the `IMPL_PLAN` path returned by `setup-plan.ps1 -Json` (the private ticket artifact directory for DEV-594), plus `specs/DEV-594/research.md`, `specs/DEV-594/data-model.md` and `specs/DEV-594/quickstart.md`. No `contracts/` directory: the feature changes no public interface (FR-020).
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

## Round 3 — brief "Quill edits before analysis" (applied 2026-12-08)

Applied the four numbered items of `specs/DEV-594/brief.md` under **Quill edits before analysis**. No other change was made.

1. **`spec.md`** — the Q1 hold and every pending evidence entry are replaced by the recorded owner probe of 2026-12-08: the five verified mappings and their positive-control sources, case-insensitive request codes, the uppercase `subtitles[].language` code with display-only `lang`, confirmed `BR_PT` availability, the unknown-code behaviour requiring one verified code per request, the 47 catalog rows marked `UNVERIFIED — sits out` with provider support undetermined and no code entered, the received-probe and Q3 fixture record in place of the all-catalog evidence requirement and the stale evidence-request item, and `no verified SubDL mapping` wording in the user path, SMOKE-002, US3, edge cases, FR-003/005/021, SC-002/003 and the key entities. FR-022 records the contingency as resolved by the verified `BR_PT` code; the positive adapter, route-to-sidecar and live-receipt acceptance examples stand.
2. **`plan.md`** — status, summary, scale/scope, evidence staging, verification approach and the Phase 0/1 note cite the completed probe and the five-entry mapping, with the 47 unverified entries sitting out; the early exit is required before any outbound work; the three staged sources are linked and Gate 1 stays pending the spec workflow.
3. **`tasks.md`** — Phase 0 and T000 are rewritten as Quill tasks recording the received evidence, the 47 sit-outs and the three scrub-checked inputs, and T000 is checked off; T001 and T002 stay open. T005 names the staged files and T021 carries them into the fakes. T006 is pinned to `BR_PT`, `EN` and `KO`; T009 and T014 to `subtitles[].language`; T012 and T013 to the five verified pairs and one code per search. T017, T018, T020, the adapter checkpoints, the delivery sequence and the notes carry the Q2 no-verified-mapping condition, and `de` is the unverified catalog language used for the zero-call and settlement tests.
4. **Q3 fixture staging** — `sd_imdb_lang_BR_PT.json`, `sd_imdb_nolang.json` and `sd_parasite_lang_ko.json` were copied unmodified from the owner evidence bundle `evidence-2026-12-08` (`subdl/` directory) to `specs/DEV-594/fixtures/subdl/` under their original filenames. Each copy parses as JSON, carries no credentials (download URLs hold `api_key=<redacted>`) and is SHA-256 identical to its source; the hashes and the owner `EVIDENCE.md` provenance are cited in `spec.md`. The executable test fakes and WireMock rules remain post-Gate-1 Build work.

Needs decision: none for the four items. The two items below are outside the brief's named edit list and are recorded rather than acted on.

## needs decision

- Round 3: `specs/DEV-594/research.md`, `specs/DEV-594/data-model.md`, `specs/DEV-594/quickstart.md` and `specs/DEV-594/checklists/requirements.md` still carried pending-evidence and evidence-hold wording after round 3. Resolved in fix round 4 below.
- Round 3: the private artifact copies of `plan.md` and `tasks.md` in the private ticket artifact directory are stale after round 3. They sit outside the worktree and the ask's named write set, so they were not updated and the round-2 hashes below no longer hold. Fix round 4 records the mirror sync and hash check as deferred rather than claiming equality.


## needs recon

- none

## Notes

- The Q1 evidence hold is closed: the owner probe is received and recorded, and the Patron Q2-47 disposition settles the 47 unverified catalog entries. Gate 1 stays pending the spec workflow only — a clean read-only `/speckit-analyze`, the size-M plan challenge, and the owner merge of the specs-only PR.
- The verified `BR_PT` code resolves the Brazilian Portuguese contingency, so the zero-request rule does not apply to `pt-BR` and the positive `pt-BR` acceptance examples stand as written (FR-022).
- Private artifact copies of `plan.md` and `tasks.md` exist in the private ticket artifact directory. No mirror-equality is claimed for the current head: the worktree copies under `specs/DEV-594/` are the authoritative ones, and the mirror sync and hash check are deferred to whoever owns the private artifact directory.
- No production edits, no test edits, no gate runs.

## Files written / updated

- `specs/DEV-594/spec.md`
- `specs/DEV-594/checklists/requirements.md`
- `specs/DEV-594/research.md`
- `specs/DEV-594/data-model.md`
- `specs/DEV-594/quickstart.md`
- `specs/DEV-594/plan.md` (+ private mirror)
- `specs/DEV-594/tasks.md` (+ private mirror)
- `specs/DEV-594/DRAFTING_RECEIPT.md`
- Round 3 additions: `specs/DEV-594/fixtures/subdl/sd_imdb_lang_BR_PT.json`, `specs/DEV-594/fixtures/subdl/sd_imdb_nolang.json`, `specs/DEV-594/fixtures/subdl/sd_parasite_lang_ko.json`

## Historical hashes (round 2 only — no longer current, no mirror claim)

These values described the round-2 state and are retained as history only. They do not describe the current head, and no worktree-versus-private mirror equality is claimed for them.

- plan.md (round 2, historical): `2806868785A8E7D3AFF200C41DBF015D3B5012713346049CAF2C276B3EF51B38`
- tasks.md (round 2, historical): `F88D67016100E4035F875729FA7E505EF8660DD5932C0B38267F416DF0EE2345`

Mirror sync and hash verification for the current head are deferred: the private artifact copies sit outside this worktree and outside the named write set.

## Fix round 6 — Keel independent read-only analysis at 868a2053 (applied 2026-12-08)

Applied the four numbered repairs to the Quill artifacts only. `brief.md` and `CONCLUSIONS.md` were not edited; no production, test or fixture file was touched. T001 and Gate 1 (T002) stay open.

1. **Early settlement scope and pinned shapes** — `spec.md` FR-003a, SC-003, US3 scenarios 4–5, SMOKE-002 and the Key Entities provider-outcome entry; `data-model.md` carrier, mapped-empty settlement, a new mapped-nonempty preserved entry and the state-transition table; `plan.md` Summary and Verification 1–2; `tasks.md` T018, T040, T041 and the notes. The early settlement now applies only to the current SubDL registration when it has no candidates and carries the matching explicit outcome entry. Mapped-empty is pinned to state `ok`, the existing reason `ok` and quota `Unknown`; unmapped stays state `ok`, reason `language_not_offered` and quota `Unknown`. The existing nonempty success path keeps its explicit `ok` entry, candidate list and quota, and T041 explicitly must not discard normal successful mapped rows. Existing failure and other-provider fallback behaviour is unchanged. T040 and T018 gained the mapped-nonempty positive case.
2. **Route-level HTTP-log assertions** — `tasks.md` T042, `spec.md` US3 scenarios 4–5 and SMOKE-002, and `plan.md` Verification 4 now require an exact HTTP-log assertion: exactly one SubDL subtitle search carrying the expected mapped code for the mapped-empty multi-identifier case, and exactly zero SubDL HTTP calls of any kind for the unmapped case, with the specific provider-line reason asserted for each (`ok` versus `language_not_offered`). The prerequisite movie lookup is exercised separately on the branch whose input kind needs it, and the mapped-empty case is never used as proof of zero calls.
3. **T034 contradiction resolved** — `tasks.md` T034 and `plan.md` Verification 3 now keep the property on catalog-based keep/drop and the ranked canonical code only; the resolved binding and sidecar proof stay in the focused handler tests (T011) and the route and download tests (T022–T023). The earlier assertion of the bound language inside the property is removed.
4. **Per-run paired live receipt** — `spec.md` FR-018, SC-009 and US5 scenario 4, `plan.md` Verification 5, `tasks.md` T004 and T025, and `quickstart.md` live-receipt steps now require a scrubbed upstream response paired with each actual route run: T004 captures the main pair before deployment, T025 captures the fixed-build pair during the after run, each route run is correlated against its own response, and both runs are counted through the same canonical decoder.

Needs decision: none. Needs recon: none.

## Fix round 5 — plan challenge repair round (applied 2026-12-08)

Applied the five numbered items of the **Quill edit list** in `specs/DEV-594/CONCLUSIONS.md`, in light of the approved Patron Q3 plan-challenge ruling (items 1–4) and the plan challenge decisions in `specs/DEV-594/brief.md`. `brief.md` and `CONCLUSIONS.md` were not edited. No production, test or fixture file was edited; the staged inputs were re-verified (SHA-256 identical to the recorded values, no credential-shaped fields, `api_key=<redacted>` only).

1. **Provider settlement** — `spec.md` US3, SMOKE-002, FR-003/003a/003b/004/019 and SC-003 distinguish zero outbound SubDL HTTP requests from handler dispatch, name the explicit per-registration outcome entry as the carrier with the computed whole-result outcome and port record shape unchanged, define the mapped-empty terminal result and the ordinary-empty fallback of other providers, keep the title-and-year prerequisite lookup and the unavailable/invalid/no-input precedence, and add the sibling-provider route behaviour. `plan.md` Summary, Scale/Scope, the constitution observability row and Verification document the carrier, the handler short-circuit before any later reservation or dispatch, and the reuse of the existing last-reason observation. `tasks.md` T003 pins the carrier facts, T017 proves zero HTTP separately for IMDb, TMDb and title-and-year including that lookup and for zero/multiple/unmapped preferences, T018 asserts the serialized reason through the existing outcome-name helper against the string literal and on the named outcome entry rather than the computed outcome, T019 names the snake-case value, T020 depends on T017/T018/T019, and new T040/T041 (Phase 4) plus T042 (Phase 5) carry the multi-input terminal result and the route assertion with a matching sibling-provider row, no SubDL rows and unknown quota. US3 ownership, dependencies and checkpoints were updated through the route proof.
2. **Request, conversion and transport** — `spec.md` FR-002/005/006/007 and SC-002/004 require one mapped preference per request, first-page-only processing with no pagination call, case-insensitive decoding of the five verified response tokens over the observed uppercase wire values, the searched canonical language carried into conversion, and the header-only key on both search and lookup with the DEV-554 download and redirect credential rules preserved and captured URLs unlogged. `plan.md` Verification 1 and `tasks.md` T006–T009 and T012–T014 verify all five exact request codes, add the response case variant beside the invalid-row cases, add the multi-page payload with one subtitle request, and pin a single mutation-safe mapping read in both directions.
3. **Shared fakes** — `spec.md` FR-016/021, SC-005 and the Evidence record, `plan.md` fixture handoff and Verification 1, and `tasks.md` T005/T021/T022 pin the About Time unfiltered capture as the omission fallback, the About Time `BR_PT` capture as the filtered About Time body and the Parasite `KO` capture as the separate Korean positive control, with no cross-title graft. Filenames are storage labels; matcher selection is explicit by controlled title identity and `languages` on the IMDb, TMDb and SD-ID branches, a title's recorded rows may be reused across its identifier paths, same-capture subsets serve filtered requests, an empty response of the recorded shape serves a language absent from that capture, only the first page is read, test identities and download stubs align to the recorded selected `n_id` and local bytes, staged inputs and promoted bodies are scrub-checked, captured URLs stay scrubbed and unlogged, and unstaged controls are labelled as evidence citations. The BR/KO/EN mixed case stays synthetic at handler level in T010.
4. **Canonical guard and binding** — `spec.md` FR-008–011 and SC-007/008 state the exact match on resolved canonical codes after catalog resolution, which supplies trim, case and configured aliases, cover positive, wrong-language and unresolved OpenSubtitles rows while keeping matching rows and their grouping, preserve the binder and reframe FR-010 and T016 as verification of the post-guard ranked and bound language invariant, and preserve the route-to-sidecar proof for the selected SubDL row. `plan.md` Verification 2–4 and `tasks.md` T010/T011/T015/T016/T024/T034 were aligned; T034 generates catalog codes, alias variants, distinct canonical languages including both `pt` and `pt-BR` directions, and blank, whitespace and unknown values, with the binding language exercised in T011 and the actual download flow rather than restated in the property.
5. **Live receipt and cross-references** — `spec.md` US5/FR-018/SC-009, `plan.md` Verification 5 and `tasks.md` T004/T025/T026 require the scrubbed upstream response paired with the actual route run before the fix is deployed, correlation of route-visible rows to upstream rows through the stable provider identifier or another verified one-to-one link, counting by `subtitles[].language` through the same canonical decoder in both runs, explicit reporting of unresolved raw codes and uncorrelated rows, a scrubbed receipt and the same qualifying movie on both builds. `research.md`, `data-model.md`, `quickstart.md`, `checklists/requirements.md` and this receipt mirror the changed contracts and planning status. T001 remains open until the repaired head is independently reread.

Needs decision: none. Needs recon: none.

## Fix round 4 — Keel /speckit-analyze list (applied 2026-12-08)

All five numbered items applied across the Quill docs under `specs/DEV-594/`. `brief.md` and `CONCLUSIONS.md` were not edited.

1. **Research and data model** — `research.md` D3, D4 and D7 and its evidence-status table, and `data-model.md` mapping rules, response-language rules and state-transition table, now carry the Q1 closure and the Q2-47 disposition: the five verified pairs, one case-insensitive verified request code per request, the uppercase `subtitles[].language` code with display-only `lang`, unknown-code mixed results, resolved `BR_PT`, the 47 unverified entries sitting out with zero calls including the prerequisite lookup, no candidates, quota `Unknown` and `ok` / `language_not_offered`, plus the three staged inputs and the post-Gate-1 fakes.
2. **Quickstart and checklist** — `quickstart.md` records the received probe, uses the unverified catalog language `de` for the SMOKE-002 zero-call settlement, and keeps Gate 1 pending the clean analysis, the plan challenge and the owner merge while the live before/after receipt stays open. `checklists/requirements.md` retires the pending-evidence checklist and records the closed Q1 and the ruled Q2-47 instead.
3. **Plan and receipt** — `plan.md` retires the mirror-equality claims on its structure-tree lines and the evidence-request checklist label; this receipt retires its own mirror-equality and evidence-hold claims, labels the round-2 hashes historical, and records the mirror sync and hash check as deferred.
4. **Spec and tasks precision** — `spec.md` SC-008 is aligned with FR-011: correctly matching OpenSubtitles rows, its existing grouping and its existing `languages` request behaviour are preserved, while wrong-language rows are deliberately dropped by the FR-008 guard. `tasks.md` T009 serves its blank, unknown and other-language rows from a test-specific WireMock response so the T021 shared filtered and mixed bodies stay the recorded shape, and T017 searches with a title-and-year input so the zero-request assertion proves the early exit precedes the prerequisite movie lookup.
5. **Portable references** — machine paths are removed from the Quill docs and replaced with portable references. The owner evidence bundle ID `evidence-2026-12-08`, the source basenames (`EVIDENCE.md`, `sd_imdb_lang_BR_PT.json`, `sd_imdb_nolang.json`, `sd_parasite_lang_ko.json`), the relative staged paths under `specs/DEV-594/fixtures/subdl/` and the SHA-256 values are all preserved.

Needs decision: none. Needs recon: none.
