---
description: "Task list for DEV-559 README overhaul and operations docs move"
---

# Tasks: README overhaul and operations docs move

**Input**: Design documents from `specs/DEV-559/` — `spec.md`, `plan.md`, grill-closed `brief.md` (Q1–Q10, Q9 amended; plan-challenge amendments), `CONCLUSIONS.md` (Analyze Fix 1; owner approved PR #526; Plan challenge rulings P1–P5), `ASSUMPTIONS.md`; Maestri notes `DEV-559`, `recon-DEV-559`; `specs/PRODUCT.md`.

**Status**: Gate 1 / T000 complete (see `CONCLUSIONS.md`). T001 pickup analysis required before T002+.

**Tests**: Required regression is existing `SubtitleSetupDocumentationTests` (FR-013; Q9 amended) and `ProviderKeyDocumentationTests` (FR-017; P1). No new test projects or tools. Other checks are heading inventory, link-image counts, command table, link resolution, prose sweep, vocabulary, gates, and PR-body evidence (`brief.md` Test strategy / Closing bar).

**Format**: `- [ ] [ID] [P?] [Story?] Description with file path`. `[P]` = parallelisable once own prerequisites are complete (different files, no incomplete deps). Same-file edits are never `[P]`.

**Conventions**: Edit only the authorized envelope in `plan.md` / brief Files touched; STOP for cited Patron ruling before any other tracked file or §2.3 protected surface; STOP `needs recon` / `needs decision` if a required fact/decision is missing; no new dependency/tooling; no LocalPlay/secrets/Compose `-v` execution; mutation reported `SKIPPED (scope-empty)` never PASS; never lower harness thresholds; no app-code changes under `src/` or `web/src/` (AppHost README one-sentence docs re-point carved out). Otherwise-unassigned implementation tasks are owned by the generic Build lane. Named seats own Spec PR, pickup, gates, review, and ship per `task-pipeline`.

**Pipeline note**: Numbered `## Phase N:` headings below are **LOCAL `tasks.md` phase IDs** for `/implement` dispatch. They are **not** canonical `task-pipeline` phases.

**Spec-PR provenance**: Bernstein coordinates; Rigger prepares/opens the Spec Kit PR; only the user merges; Keel records Gate 1 merge receipt. No Build tasks (T001+) before Gate 1. Constitution Documentation Rules departure checkbox: owner approved on PR #526 (`CONCLUSIONS.md` Analyze Fix 1).

---

## Local phase dependency / execution order

```text
Phase 0   Spec-PR prep → T000   (Bernstein/Rigger open; user merges; Keel Gate 1) — blocks T001+
Phase 1   T001          (Wisp recon facts: DEV-572, phrase→dest vocab map, before inventory + link-image count + README-reader sweep; Keel re-runs analyze vs main) — blocks production edits
Phase 2   T002–T004     (US2 nine ops files excl. subtitles + ProviderKey retarget + AppHost re-point + vocab same-commit; US4 create subtitles.md + test + vocab + README remove)
Phase 3   T005–T006     (US3 modernization.md + c4-container + both C4 diagrams + worker-into-API)
Phase 4   T007–T008     (US1/US6 currency pass + on-the-day commands + volume leftovers)
Phase 5   T009–T012     (US1 README top + ADR phrase; US5 credits; US5 screenshot after T008; US5 PRODUCT.md)
Phase 6   T013–T015     (US6 after inventory, links incl. c4-container + AppHost, prose sweep, ApiKey receipt, vocabulary, gates on both .cs, both test classes, DEV-572 rebase re-check, PR evidence, Size M review)
```

Ordering per `brief.md` Task ordering. No dependency cycle.

---

## Phase 0: Spec PR and Gate 1 merge record (blocks Phase 1+)

**Purpose**: Produce/open the Spec Kit PR, then confirm ordinary owner Gate 1 merge before Build work.
**Checkpoint**: Spec PR opened by Rigger under Bernstein coordination; verified user-merge receipt in `CONCLUSIONS.md`, or stop. No Build tasks before that receipt. Structural constitution-departure checkbox already owner-approved on PR #526. T000 names the commit that contains the full spec package (including Keel's `brief.md` and `CONCLUSIONS.md` edits) before Gate 1.

- [X] T000 **Bernstein** coordinates and **Rigger** prepares/opens the DEV-559 Spec Kit PR for ordinary owner Gate 1; only the user merges. Constitution Documentation Rules departure (`constitution.md:1072-1073`) is owner-approved on draft PR #526 (`CONCLUSIONS.md` Analyze Fix 1). Before Gate 1, name the commit that contains the full spec package, including Keel's `brief.md` and `CONCLUSIONS.md` edits (F4). After merge, **Keel** records the verified Gate 1 Spec Kit PR merge receipt for DEV-559 in `specs/DEV-559/CONCLUSIONS.md`. Receipt only. T001–T015 MUST NOT proceed without verified merge (`brief.md` Task ordering).

---

## Phase 1: Pickup recon (blocks production edits)

**Purpose**: Align artifacts to pickup `main`, record DEV-572 state, confirm vocabulary mapping, capture before heading inventory and link-image counts, sweep README readers. Read-only.
**Checkpoint**: Written pickup receipt; Keel read-only reanalysis clear. Any authorized drift amendment is a separate follow-up before production edits.

- [ ] T001 After T000: **Wisp** supplies Phase B pickup recon facts in the Build worktree: record whether DEV-572 is merged (Q7 transcoding wording); re-derive the `vocabulary-check.json` mapping as phrase → destination file (line numbers are not pinned); take the "before" heading inventory from README at the pickup base; record the before count of relative links and images next to that inventory; sweep every test or doc that reads `README.md` or names a README section — a new hit stops Build for a Patron ruling (F2, F3). **Keel** re-runs `/speckit-analyze` against `main` (Phase B drift check) and reanalyzes brief/spec/plan/tasks against pickup HEAD **read-only**. STOP `needs recon:` on missing facts; STOP for cited Patron ruling rather than expanding file/protected surface (`brief.md` Task ordering step 1). **Strictly read-only**.

**Checkpoint**: T002+ unlocks only with a passing Wisp recon receipt and Keel pickup analysis clear (plus any authorized drift follow-up amendments already applied).

---

## Phase 2: User Story 2 + User Story 4 - Operations move and subtitle test (Priority: P1)

**Goal**: Nine non-subtitle operations files exist with sections removed from README; ProviderKeyDocumentationTests and AppHost README re-point land in the same commit as T002/T003; then `subtitles.md` is created with test + vocab re-point in one green commit; per-commit vocab re-point rule holds.
**Independent Test**: Heading inventory; README operations links resolve; `npm run check:vocabulary`; `dotnet test` for `SubtitleSetupDocumentationTests` and `ProviderKeyDocumentationTests`.

### Implementation

- [ ] T002 [US2] **Build lane**. After T001: In **one commit with T003 and the P1/P3 edits**: Create the nine files under `docs/operations/` **other than** `subtitles.md` from README text at HEAD using `ASSUMPTIONS.md` names (`docker-compose.md`, `windows-daily-driver.md`, `home-deployment.md`, `ollama-embeddings.md`, `library-relative-upgrade.md`, `verification.md`, `observability.md`, `local-dotnet-tools.md`, `shared-service-fakes.md`). **Remove those nine sections from `README.md` in the same commit** (Compose keeps only quick start in `README.md` with the rest in `docker-compose.md`). H1 = old H2 verbatim; subheads up one level; no index; move Architecture-decisions prose beyond links to `docs/architecture/README.md` if present; re-point relative links/images (`observability.md` → `../observability/aspire-dashboard-traces.jpg`); do not use main-checkout untracked `docs/operations/` (FR-004–FR-006; Q1; `brief.md` Task ordering step 2). Move all 80 lines of “Shared service fakes and operator test modes” (`README.md:434–513`) and re-point the `README.md:73` self-link to `docs/operations/shared-service-fakes.md` in this commit (Phase B drift ruling, `CONCLUSIONS.md`). **P1:** In the same commit, retarget `tests/LamuFlix.UnitTests/ProviderKeyDocumentationTests.cs` to `Path.Combine(FindRepositoryRoot(), "docs", "operations", "docker-compose.md")` with path segments as `private const string`; rename only README-named items (constant, `ReadReadme` → `ReadComposeDoc`, `readme` local, `Readme_` → `ComposeDoc_`, failure message) following `Method_Condition_Expected`; leave assertions, `KeySetDocumentation`, `FindRepositoryRoot`, and `ApiSettingsExample_*` unchanged; keep AAA headers only and add no new comments; run the test before and after this commit (FR-017; L7). **P3:** In the same commit, re-point the one sentence at `src/LamuFlix.AppHost/README.md:33` to `../../docs/operations/library-relative-upgrade.md` (docs-only; no code changes under `src/`).
- [ ] T003 [US2] **Build lane**. In the **same commit** as T002's text move (and the P1/P3 edits): update `vocabulary-check.json` so each exception whose phrase moved with T002 gets `file:` re-pointed to the destination doc only; keep phrase and reason; add no new exceptions and do not widen any phrase (FR-014; Q10; per-commit vocab rule; F2). Leave any Subtitles-phrase exception on `README.md` until T004.
- [ ] T004 [US4] **Build lane**. In **one commit**: create `docs/operations/subtitles.md` from the README Subtitles section (H1 = old H2; subheads up one level); remove the Subtitles section from `README.md`; in `tests/LamuFlix.UnitTests/SubtitleSetupDocumentationTests.cs`, replace the README path with `Path.Combine(FindRepositoryRoot(), "docs", "operations", "subtitles.md")` using path segments as `private const string`; rename only README-named identifiers/messages (`ReadmeFileName` → path segments/constant, `ReadReadme` → `ReadSubtitlesDoc`, `readme` locals, `Readme_` → `SubtitlesDoc_`, failure messages naming `docs/operations/subtitles.md`) following `Method_Condition_Expected`; add no heading locator; leave assertion count/meaning, both documentation arrays, `FindRepositoryRoot`, and both `ApiSettingsExample_*` tests unchanged; keep AAA headers only and add no new comments; re-point any vocabulary exception whose phrase moved with Subtitles (`file:` to `docs/operations/subtitles.md`, same phrase and reason); run the test before and after this commit (FR-013–FR-014; Q9 amended; Q10; L7; `brief.md` Task ordering step 3). Keep the test green at every commit.

**Checkpoint**: Eight non-subtitle ops files + ProviderKey retarget + AppHost re-point + vocab committed together; then subtitles.md + test + Subtitles vocab committed together; both docs tests green against moved docs.

---

## Phase 3: User Story 3 - Modernization and C4 currency (Priority: P1)

**Goal**: Story and diagrams live under `docs/architecture/` and stale migration/OMDb-only/worker claims are fixed.
**Independent Test**: `docs/architecture/modernization.md` exists; README links to it; both C4 diagrams (modernization.md inline C4 and c4-container.md diagram) include TMDb and fold the worker into the API; story migration claim and `c4-container.md:15` count-free.

- [ ] T005 [US3] **Build lane**. After T004: Move the 2018–2026 modernization story and its inline C4 from `README.md` into new `docs/architecture/modernization.md`; leave a README link to that file; if any excepted vocabulary phrase moves with this step, re-point its `file:` in the same commit (FR-008; Q2; F2; per-commit vocab rule).
- [ ] T006 [US3] **Build lane**. After T005: In `docs/architecture/modernization.md` and `docs/architecture/c4-container.md`, make the modernization-story migration claim and the former `c4-container.md:15` claim count-free (path to Migrations folder; FR-007; Q2). Add TMDb beside OMDb in both C4 diagrams: the inline C4 in `docs/architecture/modernization.md` and the diagram in `docs/architecture/c4-container.md` (FR-007; Q2). Reconcile the inline C4 moved into `modernization.md` with `c4-container.md`: the Enrichment worker folds into the API container as consumer and sweeper (ADR 0021; P5). Apply the same currency fix to the README:37 "six boxes ... Worker" text and the README:59 enrichment-flow text as they live in/move with the modernization story (P5). If any excepted vocabulary phrase moves with this step, re-point its `file:` in the same commit (F2; per-commit vocab rule).

**Checkpoint**: Story/C4 relocated; named stale diagram/migration/worker claims corrected.

---

## Phase 4: Currency pass and command verification (Priority: P1 / P2)

**Goal**: Every retained command/port/key/path/service name matches HEAD; Q6 command table drafted from on-the-day runs; leftover volumes recorded.
**Independent Test**: Diff of corrected commands; command table rows for README and `docs/operations/*`.

- [ ] T007 [US1] **Build lane**. After T006: Run the currency pass across `README.md` and `docs/operations/*` (and architecture docs touched): fix wrong commands, ports, setting keys, file paths, and service names against pickup HEAD; ensure README opening sentence/enrichment line says "OMDb and TMDb" (FR-007; Wanted 3; Q6).
- [ ] T008 [US6] **Build lane**. After T007: Run read-only/idempotent on-the-day commands (build, test, gates, format, web lint/typecheck/test/build, Compose up and down without `-v`, version probes, observability endpoints). Mark not run with Q6 reasons: home-cluster/GitOps apply, Windows installs/services, library-relative upgrades against a real library, secrets, LocalPlay execution. Report mutation as `SKIPPED (scope-empty)` with reason "no production C# under src/ changed" (never N/A, never PASS; P4). If a doc shows Compose `-v`, keep the command and mark that flag not run. Record any volumes left after teardown without `-v` (F7). Record the command table for the PR body (FR-011).

**Checkpoint**: Docs match HEAD; command table complete; leftover volumes noted.

---

## Phase 5: User Story 1 + User Story 5 - README top, credits, screenshot, PRODUCT.md (Priority: P1 / P2)

**Goal**: README top matches Wanted 1 order with constitution.md:650 ADR phrase; credits and screenshot Done-when evidence; PRODUCT.md tracked.
**Independent Test**: Ordered README read; terms evidence; image size; `git` tracks `PRODUCT.md`.

- [ ] T009 [US1] **Build lane**. After T008: Rewrite the `README.md` top block in brief order: name + CI badge only + one sentence; screenshot with [assumed] caption; quick start ≤3 commands (`git clone`, `cd`, Compose up as verified; no tag checkout); CHANGELOG link naming `v0.1.0`; "What it does today" from CHANGELOG `v0.1.0`; "What it does not do" with Q7 DEV-572 wording from T001; operations links; "Data sources" credits (terms checked on the day per T010). Below top: link to `docs/architecture/modernization.md`, one-line `docs/adr/` link that carries the exact `constitution.md:650` phrase "ports and adapters, feature-organised core, explicit handlers with decorators" (P2; FR-018), remaining short sections. PRODUCT.md copy rule (FR-001–FR-003, FR-010, FR-018; Q5/Q7; `ASSUMPTIONS.md`). If any excepted vocabulary phrase moves with this step, re-point its `file:` in the same commit (F2; per-commit vocab rule).
- [ ] T010 [US5] **Build lane**. After T009 starts Data sources (same file `README.md`, not parallel): Check OMDb and TMDb terms pages on the day; quote verbatim credit wording in Data sources; record URLs, dates, and wording for the PR body; add an official logo under 1 MB in `docs/images/` only if terms require one in documentation; if terms require in-app attribution, stop for Patron→Rigger follow-up, else noted no ticket (FR-010; Q5).
- [X] T011 [P] [US5] **Build lane**. After T008 (may parallel T009–T010 once Compose/stand-in library is available): Seed against an isolated stand-in library root — the default `./docker/sample-library` or a temp root, never a real-media `Library:RootPath` — via the existing import API (ADR 0023; no new seeding script); verify that no real paths are visible before the capture; replace `docs/images/library.png` in place as PNG under 1 MB of the library grid; apply [assumed] caption (FR-009; Q3; F5; F7).
- [X] T012 [US5] **Build lane**. After T011: Copy `[historical-development-root]\LamuFlix\PRODUCT.md` verbatim to worktree root `PRODUCT.md`; read in full and scrub; if private data found, stop and report to Bernstein; do not merge with `specs/PRODUCT.md`; do not modify the main checkout; track the file (FR-012; Q8).

**Checkpoint**: README top complete; credits/screenshot/PRODUCT.md Done-when evidence ready.

---

## Phase 6: User Story 6 - Closing evidence, gates, and review (Priority: P2)

**Goal**: After inventory, links, vocabulary, tests, gates, and Size M three-axis review meet the closing bar.
**Independent Test**: PR-body nine Done-when evidence lines; green tests/gates/vocabulary; three axis reports; round cap 1+1.

- [X] T013 [US6] **Build lane**. After T009–T012: Take the "after" heading inventory and the after count of relative links and images; verify every relative link and image in `README.md`, `docs/operations/*`, `docs/architecture/modernization.md`, `docs/architecture/c4-container.md`, `docs/architecture/README.md`, and `src/LamuFlix.AppHost/README.md` resolves (hand or existing script; no new tooling); run a prose sweep for README section-name references across `docs/`, `src/**/README.md`, `docker/` and `scripts/` (ADR history exempt) (P3); search `README.md` for `ApiKey` and record the output in the PR body as a negative receipt (F1); paste the link-check output, or the manual checklist with before/after counts, into the PR body (F3); run `npm run check:vocabulary` in `web/` and report other web gates as scope-empty (never PASS; P4); run `dotnet test` naming both `SubtitleSetupDocumentationTests` and `ProviderKeyDocumentationTests`; run `./scripts/run-roslyn-analyzers.ps1`, `./scripts/run-cyclomatic-complexity.ps1` (harness default threshold, not a restated number), and `./scripts/run-jetbrains-inspectcode.ps1`, each with `-Files` for both changed `.cs` files, and report exit codes as PASS, FAIL, SKIPPED or Could not run (M4); run `dotnet format --verify-no-changes`; record mutation as `SKIPPED (scope-empty)` with reason "no production C# under src/ changed" (never N/A, never PASS; P4); at the pre-PR rebase, re-check the DEV-572 merge state — if DEV-572 is merged and rebased in, apply the Q7 "no video transcoding" wording because the docs describe HEAD (F6; no extra re-check on T009); record DEV-558 verified-vacuous (FR-005, FR-011, FR-014–FR-019; Closing bar).
- [X] T014 [US6] **Build lane**. After T013: Complete PR-body evidence for all nine Done-when lines (heading inventories; before/after relative link-and-image counts; command table; terms URLs/dates/wording; screenshot size; corrected lines; PRODUCT.md tracked commit; DEV-558 verified-vacuous; `ApiKey` negative receipt) (`brief.md` Closing bar item 1; F3).
- [ ] T015 [US6] **Size M review**. After T014: Produce Risk (Sentry), Standards (Ledger), and Spec (Compass) axis reports; remediate only within round cap 1 review + 1 remediation; residual blockers to Bernstein; no unresolved Critical/High; do not claim closure past the cap (`brief.md` Closing bar; Q10).

**Checkpoint**: Delivery ready for ship path after review clearance; Gate 1 already done at T000.

---

## Dependencies and execution order

- T000 blocks all Build work; T000 names the full-spec-package commit before Gate 1.
- T001 blocks T002+.
- T002 + T003 + P1 (ProviderKeyDocumentationTests) + P3 (AppHost README:33) land in one commit (nine ops files excl. `subtitles.md`, sections removed from README, vocab for those phrases); T004 one commit creates `subtitles.md`, removes Subtitles from README, retargets subtitle test, re-points Subtitles vocab.
- T005 → T006 → T007 → T008 → T009 → T010 (same-file README; T010 not `[P]` with T009). Per-commit vocab re-point also applies when steps 4 and 6 move excepted phrases; T005, T006 and T009 each carry the explicit vocabulary re-point line.
- T011 [P] after T008 (may parallel T009–T010 when stand-in library available); T012 stays after T011 (brief order: screenshot then PRODUCT.md; F5).
- T013 → T014 → T015.

## Parallel opportunities

- T011 `[P]` may run in parallel with T009–T010 once T008 is done and Compose/stand-in library is available (different files: `docs/images/library.png` vs README).
- T010 is **not** parallel with T009 (same file `README.md` Data sources).
- T005 is **not** marked `[P]` (sequential after T004; edits README).
- Axis authors (T015) may draft in parallel once T014 evidence exists, then consolidate.

## Implementation strategy

1. Gate 1 (T000), then read-only pickup (T001; Keel analyze, Wisp recon facts).
2. MVP slice: nine ops files + ProviderKey retarget + AppHost re-point + vocab (T002–T003), then subtitles.md + test + Subtitles vocab green (T004).
3. Architecture/currency (T005–T008), then README top and closing artifacts (T009–T014).
4. Size M review under round cap (T015).

## Notes

- DEV-558 is verified-vacuous — no implementation task (Q4 / FR-015).
- Missing `v0.1.0` git tag: noted, no ticket (Q7).
- Quill mirrors canonical `specs/DEV-559/plan.md` and `tasks.md` to the private Spec Kit ticket directory so IMPL_PLAN/TASKS resolve.
- Analyze fix round 1: T010 `[P]` removed (same-file as T009); T006 covers story migration claim + both named C4 diagrams; T011/T012 split screenshot then PRODUCT.md; T005 stray `[P]` removed; T013 link check includes `c4-container.md`.
- Analyze fix round 2: T002 creates eight ops files excl. `subtitles.md` and removes those sections; T004 creates `subtitles.md` + test + Subtitles vocab in one commit; T001/plan pickup analyze owner is Keel (Wisp supplies recon); FR-005 double negative fixed in spec; T011 `[P]` restored.
- Plan challenge fix round: applied all 14 items from `plan-challenge-fixes.md` (P1–P5, Sentry F1–F4/F7, F5/F6 partial, Ledger M4/L7). Rejected with no change: Sentry F5 request to make T012 independent of T011; Sentry F6 request for a T009 re-check. Compass: 0 findings.

- Phase B drift amendment: T002 moves nine operations sections, including Shared service fakes and operator test modes. T004 moves Subtitles, bringing the total to ten operations files.
