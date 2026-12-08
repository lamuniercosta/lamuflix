# DEV-595 drafting receipt

Sources used: `specs/DEV-595/brief.md`, `specs/DEV-595/CONCLUSIONS.md`, the `DEV-595` task note, the `recon-DEV-595` note, `specs/PRODUCT.md`, the owner evidence at `F:/Dev/lamuflix-player-rework/evidence-2026-12-08/EVIDENCE.md`, `.specify/memory/constitution.md`, and the `.specify/templates/` templates. Repository files were read for facts only. No decision was taken from any other source.

Files written: `specs/DEV-595/spec.md`, `specs/DEV-595/plan.md`, `specs/DEV-595/tasks.md`, `specs/DEV-595/DRAFTING_RECEIPT.md`. No `ASSUMPTIONS.md` is created: `brief.md` records zero assumptions and Q7 confirms the grill closed with no assumed decisions.

Spec Kit prerequisites: `PYTHONUTF8=1` was set and `.specify/scripts/powershell/check-prerequisites.ps1 -Json -RequireTasks -IncludeTasks` was run at the drafting base `970cc63d`. Before drafting it reported `plan.md not found`, as expected for a fresh feature directory; `.specify/feature.json` already resolves to `specs/DEV-595`. The `before_specify` hook (`grill-with-docs`) is already satisfied: the grill closed with Patron at Q7 (`DEV-595` note line 14).

Facts observed at the drafting base `970cc63d` and carried into the artifacts as facts, not decisions:

- DEV-594 is not on main. Its commits (for example `2539367f DEV-594 - Mark gate1 provisional`) are reachable only from `feature/594-spec`. Main's head is `d3360cf4 DEV-593 - Add spec package and ADR 0058`.
- DEV-593's implementation is not on main. No `FindSubtitlesDialog` exists under `web/src/features/playback/`, so `useSubtitleAcquisition.ts:152` `rankCandidates` with its call sites at lines 343 and 605 is the current ranking entry point.
- Both are pickup prerequisites under `brief.md` Q6, so `spec.md` FR-025 and `tasks.md` T001 carry the re-verification and the `needs recon` stop. This is not a drafting blocker.
- `SearchSubtitlesQueryHandler.SearchInputsAsync` (line 429) builds one flat input list in `BuildInputs` (line 465) and returns at the first input that yields candidates, so today a hash hit ends the search and no broad request follows. `Rank` (line 616) and `CompareRanked` (line 666) already emit `HashMatch` from `ExplicitHashMatch == true`.
- `OpenSubtitlesSubtitleProvider` declares `MovieHash` and `TitleAndYear` only, and `SubDlSubtitleProvider` declares `ImdbId`, `TmdbId` and `TitleAndYear`. The broad stage therefore runs each provider's existing supported inputs, exactly as `brief.md` Q2 words it. No capability change is proposed.
- The explicit marker sits at `OpenSubtitlesSubtitleProvider.cs:188` (`ExplicitHashMatch = hashSearch ? attributes.MovieHashMatch : null`), the exact line Q5 names as the permitted edit site. FR-009's "explicit true flag from either stage" is applied by retaining the provider's explicit attribute wherever it appears; no inference from a release name or from hash-response presence is introduced.

Derived readings, each entailed by a ruling rather than decided here:

- A step-level provider timeout that does not expire the shared whole-provider deadline is a non-blocking failure: Q4 names quota/rate limit and an expired shared deadline as the stop conditions and lists timeout as a reportable class, which only coexists with continuing. `spec.md` FR-016 and FR-017 state this.
- The two existing aggregation expectations whose meaning the two-stage design replaces — `CapabilityPriority_AdvancesOnlyAfterASuccessfulEmptySearch` and `FailureAndTimeout_StopTheProviderWithoutFurtherFallback` — are revised rather than deleted, under `tasks.md` T005.

needs decision: none. The earlier open point 1 — SMOKE-001 mapping — is closed by the Patron ruling recorded in `CONCLUSIONS.md` "Phase 2 analyze — SMOKE-001 mapping" and `brief.md` Q5: one focused case in the existing `web/e2e` suite, mapped to its own task (T022), with T020 kept as the separate scrubbed before/after live receipt. `spec.md`, `plan.md` and `tasks.md` carry that mapping.

Analyze fix round 1 (Keel, `DEV-595` note line 16) applied: 1) SMOKE-001 web/e2e case under Q5 with T020 separate; 2) plan Verification and T019 aligned with the constitution and task-pipeline gate list (`dotnet format --verify-no-changes`, `scripts/run-web-gates.ps1`); 3) spec FR-004/SC-002, plan and T006/T012 aligned with Q4 broad-stage run and stop conditions, no-further-call regression kept; 4) task dependencies and red-green wording repaired (T003 before tests, T004 split for conditional T008, T014 red before handler changes and rerun after T013 before T016/T017, T015 cannot turn T014 green); 5) plan.md structure block separates approved test files from unchanged contract files, and spec.md citation convention marks `recon-DEV-595:149–225` as the original ticket copy with `DEV-595` note lines 12–13 plus Q2 as the correction authority.
