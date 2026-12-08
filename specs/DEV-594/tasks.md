# Tasks: SubDL language filtering (DEV-594)

**Input**: Design documents from `specs/DEV-594/` (`spec.md`, `plan.md`, `research.md`, `data-model.md`, `quickstart.md`)

**Prerequisites**: `plan.md` (required), `spec.md` (required for user stories), `research.md`, `data-model.md`, `quickstart.md`. No `contracts/` directory: the feature changes no public interface (FR-020).

**Tests**: included. The ticket's acceptance criteria are test criteria (adapter tests against the WireMock fake, handler tests, and an integration route-to-sidecar proof), and the brief's test strategy orders them.

**Organization**: tasks are grouped by user story so each story is independently testable. Task order follows the brief: the recorded fixture and matching setup immediately after input verification, then tests with adapter filtering and the zero-request guard and proof, then the provider-neutral handler guard and binding, then the route-and-download proof, then the live delivery receipt, then the delivery gates and the review and hosted-check closure.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: can run in parallel (different files, no dependencies on incomplete tasks)
- **[Story]**: the user story the task belongs to (US1–US5, matching `spec.md`)

## Path Conventions

Repository-root relative paths, matching `plan.md`: `src/LamuFlix.Core/`, `src/LamuFlix.Infrastructure/`, `tests/LamuFlix.UnitTests/`, `tests/LamuFlix.IntegrationTests/`, `tests/fakes/subdl/bodies/`.

---

## Phase 0: Pre-Gate-1 spec workflow (not Build)

**Purpose**: record the received live evidence and stage the fixture inputs, then close the spec workflow. None of these are production or test edits.

- [x] T000 Quill records the received live SubDL v2 evidence in `spec.md` and stages the three scrub-checked fixture inputs: the five verified mappings (`pt-BR → BR_PT`, `pt → PT`, `en → EN`, `es → ES`, `ko → KO`), the uppercase `subtitles[].language` response code with display-only `lang`, case-insensitive request codes, the unknown-code behaviour requiring one verified code per request, confirmed `BR_PT` availability, the 47 catalog entries sitting out with no verified SubDL mapping under the Patron Q2 disposition, and the staged inputs `specs/DEV-594/fixtures/subdl/sd_imdb_lang_BR_PT.json`, `specs/DEV-594/fixtures/subdl/sd_imdb_nolang.json` and `specs/DEV-594/fixtures/subdl/sd_parasite_lang_ko.json` with provenance to the owner `EVIDENCE.md`. **Checkpoint**: each recorded field carries its own evidence — (a) the mapping and the 47 sit-outs are recorded per catalog language, and (b) request case insensitivity, the response language field and its uppercase values, Brazilian Portuguese availability and the scrubbed fixture inputs each carry their own recorded entry; no field is satisfied by another field's evidence. The verified `BR_PT` code resolves the FR-022 contingency, so the positive `pt-BR` acceptance examples stand.
- [ ] T001 Keel runs the read-only `/speckit-analyze` to a clean result and the size-M plan challenge closes. **Checkpoint**: analysis clean, plan challenge closed.
- [ ] T002 Owner merges the specs-only Spec Kit PR (Gate 1). **Checkpoint**: Gate 1 approved; Build unlocks. No production or test edit happens before this.

---

## Phase 1: Setup (Shared Infrastructure)

**Purpose**: confirm the frozen boundary and the pickup facts before any edit.

- [ ] T003 Verify at pickup the frozen file boundary and the pickup facts: `src/LamuFlix.Infrastructure/Adapters/SubDlSubtitleProvider.cs` (query construction, `ToCandidate`, `SubtitleEntry.Language`), `src/LamuFlix.Core/Features/Subtitles/SearchSubtitlesQueryHandler.cs` (`Rank`, the ranked batch issue and the emitted `languageCode`), `src/LamuFlix.Core/Features/Subtitles/SupportedSubtitleLanguages.cs` as read-only authority, `src/LamuFlix.Core/Ports/SubtitleCandidate.cs` (closed reason enum and outcome names), `src/LamuFlix.Infrastructure/Adapters/SubDlSubtitleProvider.Log.cs` as untouched, the existing test suites `tests/LamuFlix.IntegrationTests/SubDlSubtitleProviderTests.cs`, `tests/LamuFlix.IntegrationTests/SubDlSharedContractTests.cs`, `tests/LamuFlix.UnitTests/Features/Subtitles/SearchSubtitlesQueryHandlerTests.cs`, `tests/LamuFlix.UnitTests/Features/Subtitles/SupportedSubtitleLanguagesTests.cs`, and the three bodies under `tests/fakes/subdl/bodies/`. Record any deviation from `plan.md` and stop for Patron rather than widening the envelope; any production edit beyond the two named implementation files and the Q2 reason declaration returns to Patron. T003 itself edits no production file.

**Checkpoint**: boundary and pickup facts confirmed; the existing suites are green at pickup.

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: work that must exist before the story slices, and that cannot be recovered later.

- [ ] T004 Preserve the pre-fix baseline for the live comparison on current main before the fix is deployed: record the `pt-BR` group's counts by real language for the qualifying home-cluster movie, with credentials scrubbed, and store the record where the live receipt can cite it. No source edit.
- [ ] T005 Confirm the three sanitized fixture inputs staged under `specs/DEV-594/fixtures/subdl/` before Gate 1 are the inputs the fakes will be built from — `sd_imdb_lang_BR_PT.json` (filtered About Time, `language` `BR_PT`), `sd_imdb_nolang.json` (unfiltered mixed About Time, including `BR_PT` and `EN`) and `sd_parasite_lang_ko.json` (Korean positive control, `language` `KO`) — and record the response field and value shape they carry: the uppercase code in `subtitles[].language`, with `lang` display-only. If any input is missing, stop: the mapping and the fakes are evidence-backed and no inferred body may be written (FR-021).
- [ ] T021 [US4] Replace the three SubDL fake bodies `tests/fakes/subdl/bodies/subtitles-search-imdb.json`, `subtitles-search-sdid.json` and `subtitles-search-tmdb.json` with the sanitized recorded shape from the staged inputs `specs/DEV-594/fixtures/subdl/sd_imdb_lang_BR_PT.json`, `specs/DEV-594/fixtures/subdl/sd_imdb_nolang.json` and `specs/DEV-594/fixtures/subdl/sd_parasite_lang_ko.json`, and wire the minimal matching rules so a request carrying a mapped `languages` value returns only that language and a request without one returns a mixed-language body (pt-BR, Korean and English). The omission of `languages` selects the mixed body at the HTTP boundary. This runs immediately after the input verification of T005 and before every adapter test that relies on the mixed response (depends on T005).

**Checkpoint**: the live baseline is preserved, the fixture inputs are confirmed and the recorded fixture and matching setup is in place; story work may begin.

---

## Phase 3: Adapter slice — filtered SubDL search, mapped results and the zero-request guard (User Stories 1, 2 and 3, Priority: P1) 🎯 MVP

**Goal**: every outbound SubDL subtitle search carries the mapped `languages` value, SubDL never searches unfiltered, results are mapped to app codes from `subtitles[].language` with blank / unknown / other-language results dropped and no `en` default, and a language with no verified SubDL mapping settles as `ok` / `language_not_offered` with no candidates, quota `Unknown` and zero outbound requests of any kind. This slice completes the zero-request guard and its proof before the provider-neutral handler slice (brief, Test strategy and Q3).

**Independent Test**: search through the SubDL provider against the WireMock fake and assert the outbound `languages` value, the request count, the converted candidates and the zero-request settlement for a language with no verified SubDL mapping such as `de`; then rank a mixed pt-BR / Korean / English provider response for a `pt-BR` search and read the kept candidates.

### Tests for the adapter slice (User Stories 1, 2 and 3) ⚠️

> Write these tests FIRST and ensure they FAIL before the implementation tasks below. They share `tests/LamuFlix.IntegrationTests/SubDlSubtitleProviderTests.cs`, so they run in order and are not parallel.

- [ ] T006 [US2] Add WireMock request-verification tests in `tests/LamuFlix.IntegrationTests/SubDlSubtitleProviderTests.cs` asserting that the outbound subtitle search carries `languages` with the exact mapped code for `pt-BR`, `en` and `ko` — `BR_PT`, `EN` and `KO` — and that a test fails when the parameter is omitted — proven by request verification and by the mixed body selected at the HTTP boundary. The missing-filter regression must fail on request verification even when the adapter or the handler removes wrong-language rows (depends on T021).
- [ ] T007 [US2] Add bounded request-count tests in `tests/LamuFlix.IntegrationTests/SubDlSubtitleProviderTests.cs` for the existing search branches (imdb id, tmdb id, title-and-year with the prerequisite movie lookup), asserting the SubDL search request count per movie and language is unchanged, the existing identity lookup and the total request budget are preserved, and one subtitle search applies to a searched language with a verified mapping (depends on T021).
- [ ] T008 [US2] Add transport tests in `tests/LamuFlix.IntegrationTests/SubDlSubtitleProviderTests.cs` asserting the API key is sent in the `X-API-Key` header and never appears in a request URI, that the endpoint is HTTPS on an allowlisted host, and that a search does not follow a redirect.
- [ ] T009 [US1] Add result-conversion tests in `tests/LamuFlix.IntegrationTests/SubDlSubtitleProviderTests.cs` asserting each result's language is mapped to the app code from the recorded response field `subtitles[].language` (the uppercase code, never the display-only `lang`), that blank, unknown and other-language results are dropped even when a `languages` filter was sent, with no `en` default, and that the correct result survives on each path (depends on T021). The blank, unknown and other-language rows are served by a test-specific WireMock response written inside this task's tests, not by editing the shared filtered and mixed bodies that T021 installs; the shared bodies stay the recorded shape so the other adapter tests keep proving filtering against them.
- [ ] T017 [US3] Add a WireMock test in `tests/LamuFlix.IntegrationTests/SubDlSubtitleProviderTests.cs` asserting zero outbound SubDL requests of any kind — no subtitle search and no prerequisite movie lookup — for a language with no verified SubDL mapping, using an actual unverified catalog language such as `de`, with no candidates returned. The search input is a title-and-year movie input, the kind that normally triggers the prerequisite movie lookup before the subtitle search, so the zero-request assertion proves the early exit runs before that lookup; assert on the WireMock request log that no request of any path was received.
- [ ] T018 [US3] Add a test in `tests/LamuFlix.IntegrationTests/SubDlSubtitleProviderTests.cs` asserting the settled outcome for that `de` search is state `ok` with reason `language_not_offered`, no candidates and quota `Unknown`, that it is not a failure and not `off`, and that it is carried by the existing provider state and reason mechanism with no new UI rendering or copy.

### Implementation for the adapter slice (User Stories 1, 2 and 3)

- [ ] T012 [US2] Add the single two-way SubDL language mapping beside the adapter in `src/LamuFlix.Infrastructure/Adapters/SubDlSubtitleProvider.cs`, anchored to `SupportedSubtitleLanguages` as the canonical authority, holding exactly the five verified pairs (`pt-BR ↔ BR_PT`, `pt ↔ PT`, `en ↔ EN`, `es ↔ ES`, `ko ↔ KO`) and no other entry, with no provider-specific value added to the app catalog (depends on T005, T006).
- [ ] T013 [US2] Send exactly one mapped `languages` value on every outbound SubDL subtitle search in `src/LamuFlix.Infrastructure/Adapters/SubDlSubtitleProvider.cs`, keeping the existing query construction, identity resolution, per-language request budget and DEV-554 transport rules, and never sending an unverified code (depends on T012).
- [ ] T014 [US1] Map each result's language from the recorded response field `subtitles[].language` to an app canonical code in `src/LamuFlix.Infrastructure/Adapters/SubDlSubtitleProvider.cs`, never reading the display-only `lang` field, drop blank, unknown and non-searched-language results, and remove the `en` default in `ToCandidate` (depends on T012, T009).
- [ ] T019 [US3] Declare the `language_not_offered` reason through the existing closed reason mechanism in `src/LamuFlix.Core/Ports/SubtitleCandidate.cs`, surfaced as the snake-case name by the existing outcome-name helper, with no route, DTO field set or status change (depends on T018).
- [ ] T020 [US3] Add the no-request early exit in `src/LamuFlix.Infrastructure/Adapters/SubDlSubtitleProvider.cs` for a language with no verified SubDL mapping, before any outbound work including the prerequisite movie lookup, returning no candidates with the not-offered settlement (depends on T012, T019, T017).

**Checkpoint**: the adapter slice is complete — SubDL searches are filtered, results are mapped and filtered, and a language with no verified SubDL mapping costs zero requests and settles as not offered. The 47 unverified catalog entries sit out under that settlement with their provider support undetermined, and only the five verified codes are ever sent. The pre-existing suites stay green.

---

## Phase 4: Provider-neutral handler slice — exact-language results and binding (User Story 1, Priority: P1)

**Goal**: ranking keeps only candidates whose own language resolves to the searched canonical language, and the kept candidate's own canonical language is carried in the ranked result and the download binding. This slice runs after the adapter slice, per the brief's test strategy and Q3.

**Independent Test**: rank a mixed pt-BR / Korean / English provider response for a `pt-BR` search and read the kept candidates and their bound language.

### Tests for the handler slice ⚠️

> Write these tests FIRST and ensure they FAIL before the implementation tasks below. They share `tests/LamuFlix.UnitTests/Features/Subtitles/SearchSubtitlesQueryHandlerTests.cs`, so they run in order and are not parallel.

- [ ] T010 [US1] Add handler tests in `tests/LamuFlix.UnitTests/Features/Subtitles/SearchSubtitlesQueryHandlerTests.cs` asserting that a provider response mixing pt-BR, Korean and English candidates for a `pt-BR` search yields only the pt-BR candidates, that a wrong-language OpenSubtitles candidate is dropped, that blank and unknown codes are dropped, that a case-differing candidate is kept, and that `pt` and `pt-BR` never match each other in either direction.
- [ ] T011 [US1] Add handler tests in `tests/LamuFlix.UnitTests/Features/Subtitles/SearchSubtitlesQueryHandlerTests.cs` asserting the kept candidate's own canonical language appears in the ranked result and in the download binding, and that valid results, grouping, provider state and quota presentation are preserved.

### Implementation for the handler slice

- [ ] T015 [US1] Add the provider-neutral exact-language guard in `Rank` in `src/LamuFlix.Core/Features/Subtitles/SearchSubtitlesQueryHandler.cs`: keep a candidate only when its own language resolves through `SupportedSubtitleLanguages` to the searched canonical language, exact after case normalization, with `pt` and `pt-BR` distinct in both directions and blank or unknown languages dropped (depends on T010).
- [ ] T016 [US1] Carry the kept candidate's own canonical language in the ranked result and in the download binding in `src/LamuFlix.Core/Features/Subtitles/SearchSubtitlesQueryHandler.cs` (depends on T015, T011).

**Checkpoint**: ranking is exact and provider-neutral and the binding carries the candidate's own language; correctly matching OpenSubtitles rows and its existing grouping are preserved while wrong-language rows are deliberately dropped.

---

## Phase 5: User Story 4 — The group and the download carry the row's own language (Priority: P2)

**Goal**: with the mixed-language fake in place, the search route returns only Brazilian Portuguese rows in the `pt-BR` group, and a download from that group writes `-pt-BR.srt` holding the pt-BR file.

**Independent Test**: call the existing search route against the mixed-capable SubDL fake with a known mapped `pt-BR` fake response that returns at least one SubDL row in Brazilian Portuguese, read the `pt-BR` group, download that returned SubDL row in the same test flow, and read the written sidecar. An empty result set, or one containing only OpenSubtitles rows, does not satisfy the proof.

### Tests for User Story 4 ⚠️

- [ ] T022 [US4] Author the integration test flow through the existing search route with the mixed-capable fake: one execution searches for `Portuguese (BR)`, asserts that a known mapped `pt-BR` fake response returns at least one SubDL row in Brazilian Portuguese, asserts the `pt-BR` group contains only Brazilian Portuguese rows including that returned SubDL row, then selects that returned SubDL row, runs the normal download and checks the written bytes (depends on T021, T016).
- [ ] T023 [US4] Extend the integration test flow authored in T022 rather than adding a second test: in that same single execution, assert that the download of the selected returned SubDL row writes the `-pt-BR.srt` sidecar holding that row's subtitle bytes, and that the track label and download record name that language; an empty group or an OpenSubtitles-only group fails the flow (depends on T022).
- [ ] T024 [P] [US4] Confirm through existing regression coverage or focused additions that viewer-selected downloads, the DEV-501 write guard with no overwrite and no delete, the DEV-552 grouping, provider line and quota spend line, the DEV-553 track labels and download record, OpenSubtitles results and grouping for correctly matching rows, and video playback during quota and timeout messages all still behave as today.

**Checkpoint**: the route-to-sidecar path is proven against the mixed fake and every must-keep surface is green.

---

## Phase 6: User Story 5 — Live before/after proof on the home cluster (Priority: P2)

**Goal**: a scrubbed live comparison of the same qualifying movie before and after the fix.

**Independent Test**: run the same `pt-BR` search on current main and on the fixed delivery build and compare the group's counts by real language.

- [ ] T025 [US5] On the fixed delivery build, run the `pt-BR` search for the same qualifying home-cluster movie used in T004 and record the group's counts by real language, with credentials scrubbed.
- [ ] T026 [US5] Verify that every SubDL row in the `pt-BR` group after the fix is Brazilian Portuguese, and that the receipt cites the SubDL codes and response field values recorded in `spec.md` (depends on T025).

**Checkpoint**: the live before/after receipt exists, is scrubbed, and agrees with the recorded evidence.

---

## Phase 7: Polish & Cross-Cutting Concerns

**Purpose**: the size-M gate set, then the review and hosted-check closure the closing bar requires.

- [ ] T034 [US1] Add the FsCheck property test for the exact-language invariant as an explicit test addition: a candidate is kept if and only if its language resolves through `SupportedSubtitleLanguages` to exactly the searched canonical language, and every kept candidate's ranked and bound language equals that canonical language (depends on T016).
- [ ] T027 Run the property suite for the exact-language invariant: `./scripts/run-property-tests.ps1`, reporting its disposition exactly as the script reports it (depends on T034).
- [ ] T028 [P] Run the three changed-scope static gates on the delivery diff: `./scripts/run-roslyn-analyzers.ps1`, `./scripts/run-cyclomatic-complexity.ps1` (then `-Threshold 6` for the refactor gate) and `./scripts/run-jetbrains-inspectcode.ps1`. Report each disposition exactly as the script reports it.
- [ ] T029 [P] Run `./scripts/run-vulnerable-packages.ps1` and `dotnet format --verify-no-changes` on the delivery diff.
- [ ] T030 Run the full suite `dotnet test` on the delivery head and report the result as it stands.
- [ ] T031 Run mutation for eligible changed production C#: `pwsh -NoProfile -File ./scripts/run-mutation.ps1`. Report `PASSED`, `FAILED`, `SKIPPED (scope-empty)` or `NOT APPLICABLE` exactly as the script reports it; never lower a threshold to make a gate pass.
- [ ] T032 Confirm no file outside the approved envelope was edited: `src/LamuFlix.Infrastructure/Adapters/OpenSubtitlesSubtitleProvider.cs`, `src/LamuFlix.Core/Features/Subtitles/SubtitleSidecarStore.cs`, `src/LamuFlix.Core/Features/Subtitles/DownloadSubtitleCommandHandler.cs` and `src/LamuFlix.Infrastructure/Adapters/SubDlSubtitleProvider.Log.cs` stay unchanged, and `SupportedSubtitleLanguages.cs` stays unchanged. Any required edit outside the envelope returns to Patron.
- [ ] T033 Confirm no dependency, project, layer, schema, route, DTO field set, status code, `Features:LocalPlay`, secret-handling or `Process.Start` change is present in the diff.

**Checkpoint**: the applicable size-M .NET pipeline is green on the delivery diff with exact dispositions, and the envelope is intact.

---

## Phase 8: Review and hosted-check closure (after the delivery gates)

**Purpose**: the Q4 and brief closing bar, run after the delivery gates above.

- [ ] T035 Review round one: Sentry, Ledger and Compass all report on the feature diff. The bar is no unresolved verified in-scope finding through Low with a concrete failure or contract breach. Freeze the round-one findings.
- [ ] T036 Apply fixes for the round-one findings in at most two fix commits (depends on T035). The cap is two rounds with at most two fix commits per round.
- [ ] T037 Review round two, only if round-one findings remain open after T036: Sentry, Ledger and Compass report on the round-one fix diff against the frozen round-one findings, and any round-two fixes are capped at two further fix commits (depends on T036). If T036 closes every round-one finding, this round is not run.
- [ ] T038 Return any survivor above the bar at the cap to Patron for PR disposition and withhold clearance while any above-bar finding remains (depends on T037).
- [ ] T039 Re-run the local delivery gates and confirm green hosted checks on the final delivery head after any review fixes, and confirm clearance against both the T038 above-bar disposition and those receipts (depends on T031, T037, T038).

**Checkpoint**: all three review axes reported, no unresolved verified in-scope finding through Low with a concrete failure or contract breach, above-bar survivors at the cap disposed by Patron, and local gate receipts plus hosted checks green on the final delivery head after any review fixes.

---

## Dependencies & Execution Order

### Phase Dependencies

- **Phase 0**: blocks everything. T000 records the received evidence and stages the three scrub-checked inputs; Gate 1 completes at the T002 owner merge after the clean analysis and plan challenge; no production or test edit before it.
- **Phase 1**: depends on Phase 0; read-only pickup verification.
- **Phase 2**: depends on Phase 1; the live baseline (T004) must be preserved before the fix is deployed, the fixture inputs (T005) must be confirmed, and the recorded fixture and matching setup (T021) runs immediately after T005 and before every adapter test that relies on the mixed response.
- **Phase 3**: depends on Phase 2 — the adapter slice: filtered search, mapped results and the zero-request guard with its proof (T006–T009, T017–T020, T012–T014).
- **Phase 4**: depends on Phase 3 — the provider-neutral handler slice: the exact-language guard and the binding language (T010, T011, T015, T016). The zero-request guard and proof complete with the adapter slice before this slice.
- **Phase 5**: depends on Phases 3 and 4 — the route and download proof needs the filtered adapter, the exact guard and the replaced fakes from T021.
- **Phase 6**: depends on Phase 5 and on the T004 baseline.
- **Phase 7**: depends on Phases 3–6; the FsCheck property is added as an explicit test task (T034) before its suite is run (T027).
- **Phase 8**: depends on Phase 7 — review round one on the feature diff, its fixes, one round-two review only if needed, Patron disposition at the cap, and local gate receipts plus hosted checks on the final delivery head after any review fixes.

### User Story Dependencies

- **US1 (P1)**: Phase 3 for adapter result conversion and Phase 4 for the exact-language results and binding; needs the mapping from T012.
- **US2 (P1)**: Phase 3 — the filtered SubDL search; the mapping and the request change.
- **US3 (P1)**: Phase 3 — the zero-request guard and proof, completed with the adapter slice before the handler slice; needs the mapping (T012) and the reason declaration (T019).
- **US4 (P2)**: Phase 5 — needs US1–US3 and the replaced fakes from T021.
- **US5 (P2)**: Phase 6 — needs the whole delivery and the preserved baseline.

### Within Each Story

- Tests first, and they must fail before the implementation task they cover.
- The fixture and matching setup (T021) precedes every adapter test that relies on the mixed response (T006, T007, T009).
- The mapping (T012) precedes the request change (T013), the conversion change (T014) and the early exit (T020).
- The reason declaration (T019) precedes the early exit (T020).
- The guard (T015) precedes the binding language (T016).

### Parallel Opportunities

- T006–T009, T017 and T018 all add to `tests/LamuFlix.IntegrationTests/SubDlSubtitleProviderTests.cs` and run in order; they are not parallel.
- T010 and T011 both add to `tests/LamuFlix.UnitTests/Features/Subtitles/SearchSubtitlesQueryHandlerTests.cs` and run in order; they are not parallel.
- T021 runs after T005 and before the adapter tests; it is not parallel with them because those tests rely on its mixed response.
- T028 and T029 are independent gate runs.
- No two tasks edit the same file concurrently; the adapter tasks T012–T014 and T020 share `SubDlSubtitleProvider.cs` and run in order, and T015–T016 share `SearchSubtitlesQueryHandler.cs` and run in order.

---

## Implementation Strategy

### MVP First (User Stories 1, 2 and 3)

1. Complete Phase 0 (evidence recorded and staged, analysis, Gate 1).
2. Complete Phase 1 and Phase 2, including the fixture and matching setup (T021).
3. Complete Phase 3 — filtered searches, mapped results, and the zero-request guard with its proof.
4. Complete Phase 4 — exact ranking and candidate-owned binding.
5. **STOP and VALIDATE**: the adapter and handler suites prove the filtered request, the dropped results, the zero-request settlement and the exact guard.

### Incremental Delivery

1. Phase 3 → SubDL searches are filtered and a language with no verified SubDL mapping costs zero requests and settles as not offered.
2. Phase 4 → the language groups stop showing wrong-language rows and the binding carries the candidate's own language.
3. Phase 5 → the route-to-sidecar path is proven end to end against the mixed fake.
4. Phase 6 → the live before/after receipt.
5. Phase 7 → the size-M gate set.
6. Phase 8 → review round one, its fixes, one round-two review only if needed, Patron disposition at the cap, and gate receipts plus hosted checks on the final delivery head.

### Notes

- The mapping table, the case-insensitive request codes, the uppercase `subtitles[].language` response field and its values, the display-only `lang` field, Brazilian Portuguese availability and the sanitized bodies come from the recorded live evidence only. Exactly one verified code is sent per request, because an unknown code is silently ignored and returns mixed languages. The 47 catalog entries with no verified SubDL mapping sit out with `ok` / `language_not_offered`, no candidates, quota `Unknown` and zero outbound calls; their provider support is undetermined, never provider-unsupported, and a code is added for them only on live evidence.
- The verified `BR_PT` code resolves the Brazilian Portuguese contingency, so the zero-request rule does not apply to `pt-BR` and the positive `pt-BR` acceptance examples stand as written (FR-022).
- The executable fakes and WireMock matching rules are applied only after Gate 1; the three sanitized inputs are staged under `specs/DEV-594/fixtures/subdl/` before it.
- The OpenSubtitles provider, the sidecar store, the download command handler and `SubDlSubtitleProvider.Log.cs` are regression-only or untouched surfaces; any edit returns to Patron.
- Downloads stay viewer-selected and never automatic; the SubDL request count per movie and language does not increase.
- Standing gate semantics apply throughout: `SKIPPED (scope-empty)` is non-blocking only where the gate truly has no applicable diff, `Could not run` blocks, and no threshold is lowered to make a gate pass.
- No `README.md` or CHANGELOG change is named by the ticket.
