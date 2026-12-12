# DEV-601 round 2 analysis fixes for Quill

Read-only Spec Kit analysis on `feature/601-spec` at `038d7ef37e0111e135ac2fdf8ecd5f0af6b0f811`, with base `424e225f3fd9eea3a95c816081c578542325c160`. The prerequisite check resolved `specs/DEV-601` with `PYTHONUTF8=1`. The reviewed 136-line spec, 108-line plan and 87-line task list are uncommitted drafts at that HEAD. The evidence is the frozen brief, Q1–Q7, the recorded assumptions, recon-DEV-601 and the constitution.

**5 findings** (1 CRITICAL, 3 HIGH, 1 MEDIUM, 0 LOW).

1. **C1 · CRITICAL · Constitution — assign startup validation for the visit lifetime.** `plan.md:39,76,97` describes typed options, but T012 only consumes a configured duration and no task supplies its binding or startup validation. A duration missing from configuration or defaulting to zero can prevent a visit from spanning two requests. Explicitly assign binding and validation through the existing options pattern and `ValidateOnStart()` (Constitution Principle VII, lines 869–875). Cover a valid finite duration and missing or invalid input, and account for startup in existing hosts and test fixtures. Keep the duration value governed by the brief, which fixes no numeric default.
2. **I1 · HIGH · Consistency — use the approved choice cases in the acceptance scenarios.** `spec.md:28–29` still says any PUT promotes the next representative and starts DELETE from a state where the film is already represented. SC-001 and T001 correctly qualify PUT. Align US1 with them: a committed choice that excludes the winner promotes the next eligible member if there is one. For DELETE, start with the old winner excluded after a choice, then verify invalidation and restoration when that film becomes eligible under the unchanged ranking rules (Q2, Q3, recon lines 46, 51 and 56). Keep pure selection assertions in Phase 1 and assign the write-to-GET assertions to the wired lifecycle.
3. **I2 · HIGH · Task ordering — make the typed sort and lifecycle tests executable in dependency order.** T008 consumes the Core Enumeration first introduced in T013, which follows it (`tasks.md:25,40,76–79`). Introduce the Enumeration with or before T008 and consume it in T013–T015. At lines 78–79, Phase 3 must precede Phase 4 but Phase 3 lifecycle tests require Phase 4 handler wiring, and live endpoint tests depend only on T015. Keep snapshot-only tests with T012 and explicitly place handler-dependent lifecycle tests and endpoint execution after T016 and the required wiring, while retaining test-first authoring where practical.
4. **U1 · HIGH · Build coverage — assign end-to-end snapshot publication and invalidation.** `plan.md:97` and T011 cover a pre-choice build losing publication rights, but T012 only calls for atomic replacement and after-commit hooks. An unconditional atomic replacement can still publish stale state after a successful commit. Explicitly require publication to check the choice generation atomically, with last-writer-wins within a generation. Assign T016's production edit to `GetOutsideLibraryRecommendationsQueryHandler.cs`, with tests in `GetOutsideLibraryRecommendationsQueryHandlerTests.cs`. State who registers the shared snapshot used by the GET handler and both writer hooks in T012/T013/T016. Assert zero adapter/evidence calls for a warm visit through the handler or endpoint, and keep T019's adapter coverage focused on admission, evidence, and persistence translation.
5. **I4 · MEDIUM · Contract — state the request default separately from the response shape.** `spec.md:43` still says that `sort` is `match` among the returned values before denying that it is a field. State that omitted sort yields match-ranked items and assert the exact serialized field set separately. Scope SC-006's “no `batch` remaining anywhere” (`spec.md:126`) to the GET binding, aliases and advertised parameters, as FR-001, Q4 and T015/T020 require. In T014, validate the typed Core value. Keep raw lowercase token parsing in T015.

## Round 1 disposition and coverage

C2, I3 and C3 cleared. C1's typed Core design and U2's removal of the assumed existing lifetime setting cleared in the plan, with ordering and startup-validation follow-through above. I1, I2, U1 and I4 improved and have the residual issues above. The home-library success criterion remains the HTTP receipt, with acceptance pending when authorized access is unavailable.

| Requirement | Task mapping |
| --- | --- |
| FR-001–002, FR-012, SC-005–006 | T013–T018, T020–T022 |
| FR-003–005, FR-014, SC-001 | T001–T005, T011–T012, T016, T020 |
| FR-006–008, SC-002–003 | T005–T008, T017–T018 |
| FR-009–011, SC-004 | T009–T012, T016, T019 |
| FR-013, SC-008 | T020–T027 |
| SC-007 | T029–T030 |

All 14 functional requirements and 8 success criteria have task mappings across 30 tasks. The findings concern incomplete or conflicting execution details within that coverage.
