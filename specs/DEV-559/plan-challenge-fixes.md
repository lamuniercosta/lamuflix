# DEV-559 plan challenge: fix list for Quill (Keel, step 6)

Sources: `brief.md`, amended at plan challenge, and CONCLUSIONS "Plan challenge rulings" (Patron P1-P5 plus the Keel-adjudicated items). Edit `spec.md`, `plan.md` and `tasks.md`, keep the private plan/tasks mirrors byte-identical, and add a "Plan challenge fix round" line to the tasks.md Notes.

1. **P1, Ledger H1.**
   - Add a step to T002, in the same commit: retarget `tests/LamuFlix.UnitTests/ProviderKeyDocumentationTests.cs` to `Path.Combine(FindRepositoryRoot(), "docs", "operations", "docker-compose.md")`.
   - Rename only the README-named items: the constant, `ReadReadme` → `ReadComposeDoc`, the `readme` local, `Readme_` → `ComposeDoc_`, and the failure message.
   - Assertions, `KeySetDocumentation`, `FindRepositoryRoot` and the `ApiSettingsExample_*` test stay unchanged.
   - Add the file to the plan envelope / Files touched and to spec FR-013, or a new FR.
   - The plan and spec stop saying "one .cs file".
2. **P1, Ledger M4.**
   - T013 and plan gates:
     - run `./scripts/run-roslyn-analyzers.ps1`, `./scripts/run-cyclomatic-complexity.ps1` and `./scripts/run-jetbrains-inspectcode.ps1`, each with `-Files` for both changed `.cs` files;
     - report exit codes as PASS, FAIL, SKIPPED or Could not run;
     - cite the complexity threshold as the harness default rather than a restated number.
   - `dotnet test` names both test classes.
3. **P2, Ledger H2.**
   - Add an FR: the README `docs/adr/` line carries the exact `constitution.md:650` phrase "ports and adapters, feature-organised core, explicit handlers with decorators".
   - Add it to T009's acceptance.
   - Change the plan Constitution Check Principle I row from N/A to PASS-with-condition, citing CONCLUSIONS P2.
4. **P3, Ledger M5.**
   - In the T002 commit, re-point the one sentence at `src/LamuFlix.AppHost/README.md:33` to `../../docs/operations/library-relative-upgrade.md`.
   - Add the file to the envelope as a one-sentence docs re-point only; no code changes. The "nothing under src/ changes" wording must carve out this README sentence.
   - T013's link check covers it and adds a prose sweep for README section-name references across `docs/`, `src/**/README.md`, `docker/` and `scripts/`. ADR history is exempt.
5. **P4, Ledger M3.** Wherever plan, T008 or T013 say "mutation N/A" or "runtime cost; covered by CI", the text becomes `SKIPPED (scope-empty)` with the reason "no production C# under src/ changed". Web gates other than `check:vocabulary` are reported scope-empty, not N/A. Never write PASS.
6. **P5, Ledger L6.**
   - T006 reconciles the inline C4 moved into `modernization.md` with `c4-container.md`: the Enrichment worker folds into the API container as consumer and sweeper (ADR 0021).
   - The README:37 "six boxes ... Worker" text and the README:59 enrichment-flow text get the same currency fix.
   - Update spec FR-007/FR-008 so the "currency" wording covers the inline diagram.
7. **Sentry F2.**
   - T001 re-derives the vocabulary mapping as phrase → destination file. Line numbers are not pinned.
   - T005, T006 and T009 each carry the explicit vocabulary re-point line that T003 has.
   - The Dependencies section states that T002, T003 and the P1/P3 edits land in one commit.
8. **Sentry F3 and the P1 sweep.** T001 also records:
   - the count of relative links and images next to the before heading inventory;
   - a sweep for every test or doc that reads `README.md` or names a README section, where a new hit stops Build for a Patron ruling.

   T013 records the after count and pastes the check output, or the manual checklist with counts, into the PR body. T014 lists both counts.
9. **Sentry F1.** After the move, T013 searches `README.md` for `ApiKey` and records the output in the PR body as a negative receipt.
10. **Sentry F4.** The T000 checkpoint names the commit that contains the full spec package, including Keel's `brief.md` and `CONCLUSIONS.md` edits, before Gate 1.
11. **Sentry F5, partial.**
    - T011 becomes "After T008", not "After T001", and keeps `[P]` relative to T009-T010.
    - T012 stays after T011.
12. **Sentry F6, partial.** At the pre-PR rebase, T013 re-checks the DEV-572 merge state. If DEV-572 is merged and rebased in, the Q7 "no video transcoding" wording applies, because the docs describe HEAD. T009 gets no extra re-check.
13. **Sentry F7.**
    - T011 seeds against an isolated stand-in library root: the default `./docker/sample-library` or a temp root, never a real-media `Library:RootPath`. It verifies that no real paths are visible before the capture.
    - T008 records any volumes left after teardown without `-v`.
14. **Ledger L7.**
    - In T004 and the P1 step, the path segments are `private const string`.
    - The tests keep the AAA headers only and get no new comments.
    - The renames follow `Method_Condition_Expected`.
    - Each retargeted test is run before and after its move commit.

Rejected, with no change: the Sentry F5 request to make T012 independent of T011, and the Sentry F6 request for a T009 re-check. Compass: 0 findings.
