# Implementation Plan: README overhaul and operations docs move

**Branch**: `feature/559-spec` (worktree `[historical-development-root]/LamuFlix.worktrees/feature-559-spec`) | **Date**: 2026-11-28 | **Spec**: `specs/DEV-559/spec.md`

**Input**: Grill-closed `brief.md` (Q1–Q10, Q9 Keel amendment; plan-challenge amendments); `CONCLUSIONS.md` (Analyze Fix 1; Plan challenge rulings P1–P5); `ASSUMPTIONS.md`; Maestri notes `DEV-559`, `recon-DEV-559`; `specs/PRODUCT.md`; `.specify/memory/constitution.md` (cite only).

**Status**: Gate 1 complete (T000 receipt in `CONCLUSIONS.md`). T001 pickup analysis required before T002+. Owner approved constitution Documentation Rules departure on PR #526 (`CONCLUSIONS.md` Analyze Fix 1). Plan challenge P1–P5 ACCEPT; no new owner checkbox.

**Artifacts**: `spec.md`, `plan.md`, `tasks.md`, `checklists/requirements.md` (specify quality only), `DRAFTING_RECEIPT.md`, `plan-challenge-fixes.md`. No `research.md` / `data-model.md` / `quickstart.md` / `contracts/` — grill freezes inventable unknowns; no schema or API change. Conductor ask omitted `/speckit-clarify` and `/speckit-checklist`.

## Summary

Overhaul `README.md` so the top is short, current, and honest; move operations H2s into ten `docs/operations/*.md` files; relocate the modernization story and inline C4 to `docs/architecture/modernization.md` and currency-fix `c4-container.md` (worker folds into API); credit OMDb/TMDb; replace the library screenshot from an isolated stand-in library; re-point `SubtitleSetupDocumentationTests` and `ProviderKeyDocumentationTests` plus vocabulary exceptions; re-point the AppHost README library-relative sentence; keep the constitution.md:650 phrase on the README `docs/adr/` line; track root `PRODUCT.md` after scrub. Docs-only: no app code under `src/` or `web/src/` changes (AppHost README sentence is docs-only).

## Technical Context

**Language/Version**: Markdown documentation; two C# unit-test files under .NET 10 (`tests/LamuFlix.UnitTests`). No production C# or TypeScript changes.

**Primary Dependencies**: Existing repo docs layout (`README.md`, `docs/architecture/`, `docs/images/`, `docs/adr/`), `vocabulary-check.json` + `npm run check:vocabulary`, ADR 0023 import path for screenshot seeding, CHANGELOG `v0.1.0`. No new NuGet/npm dependency or tooling (`brief.md` Frozen scope; `PRODUCT.md` §5 item 1).

**Storage**: N/A — no database or migration change. Migration *wording* in docs becomes count-free (`recon-DEV-559`: 21 migration files).

**Testing**: Existing `SubtitleSetupDocumentationTests` and `ProviderKeyDocumentationTests` (path + README-name renames only, Q9/P1/L7). Manual/scripted link resolution, heading inventory, and relative link/image counts (no new tooling). On-the-day command table. Vocabulary check. Three static gates with `-Files` for both changed `.cs` + format. Mutation `SKIPPED (scope-empty)` (no production C# under `src/` changed).

**Target Platform**: Repository documentation consumed by the home-cluster owner; local Compose quick start.

**Project Type**: Documentation overhaul with two unit-test path retargets inside an existing .NET / React personal streaming platform.

**Performance Goals**: N/A (docs). Screenshot and any required logo each under 1 MB.

**Constraints**: Charter §2.3 items ruled in CONCLUSIONS; Analyze Fix 1 constitution departure approved by owner on PR #526. Plan challenge P1–P5 ACCEPT. No LocalPlay execution, secrets, or Compose `-v` teardown during verification (Q6). Round cap 1 review + 1 remediation. Size M requires Risk (Sentry), Standards (Ledger), Spec (Compass). PRODUCT.md scrub stop-to-Bernstein on private data.

**Scale/Scope**: Size M; README + ten operations files + modernization.md + c4/README touch + one image (+ optional logo) + two test files + AppHost README one-sentence re-point + vocabulary re-points + tracked PRODUCT.md. Parent DEV-100.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

Gates checked against `.specify/memory/constitution.md` (worktree current). Structural owner checkbox for Documentation Rules departure: approved on PR #526 (`CONCLUSIONS.md` Analyze Fix 1).

| Principle | Gate | Plan response |
|---|---|---|
| I (Ports and Adapters) | Named ports; ArchitectureTests | **PASS-with-condition** — no production/Core change; ArchitectureTests unchanged; the README one-line `docs/adr/` link carries the exact `constitution.md:650` phrase "ports and adapters, feature-organised core, explicit handlers with decorators" (`CONCLUSIONS.md` Plan challenge P2). |
| II (Explicit Handlers) | Handlers + AddHandler | **N/A** — no use case. |
| III–V | MovieQuery / mutators / ProblemDetails | **N/A** — no domain or API change. |
| VI (Observability) | Safe diagnostics | **PASS** — observability doc moves with re-pointed image; no new telemetry; no secrets in docs. |
| VII (Configuration / LocalPlay / Process.Start) | Options; LocalPlay gated | **PASS** — Q6 marks LocalPlay and secret-bearing commands not run; no Process.Start; Compose teardown without `-v`. |
| VIII (Ubiquitous Language) | CONTEXT.md | **PASS** — vocabulary exceptions re-pointed only (Q10); no CONTEXT.md expansion; no new banned phrases. |
| IX (Test Pyramid) | Meaningful layers | **PASS** — existing unit tests retargeted; no new test framework; assertions unchanged (Q9 amended; P1). |

### Stack / workflow checks

| Check | Plan response |
|---|---|
| Documentation Rules (constitution.md:1072-1073: README MUST carry modernisation narrative, C4, trace screenshot, compose, gates, ADR links) | **departure, owner approved (PR #526)** — Wanted 2/4 and brief Q1–Q2 place narrative/C4/operations under `docs/` with README links and quick start retained; a link does not *carry* content, so this is a constitution departure (`CONCLUSIONS.md` Analyze Fix 1). Owner ticked the structural checkbox on draft PR #526. Trace screenshot remains reachable via `docs/operations/observability.md`. Constitution amendment to "carry or link" is a separate owner act, not part of DEV-559. |
| Static-analysis gates | Both changed `.cs` files must pass `./scripts/run-roslyn-analyzers.ps1`, `./scripts/run-cyclomatic-complexity.ps1` (harness default threshold), and `./scripts/run-jetbrains-inspectcode.ps1`, each with `-Files` for both files; report exit codes as PASS, FAIL, SKIPPED or Could not run; `dotnet format --verify-no-changes`. |
| Web gates | Only `npm run check:vocabulary` in `web/` (`.github/workflows/vocabulary.yml`); other web gates reported **scope-empty** (`web/src` unchanged) — never N/A, never PASS (P4). |
| Mutation | **`SKIPPED (scope-empty)`** — reason "no production C# under src/ changed"; never N/A, never PASS (P4). |
| OpenAPI / contract chain | Untouched. |

### Complexity Tracking

Approved constitution Documentation Rules departure only (`CONCLUSIONS.md` Analyze Fix 1; PR #526). No new architectural layer or dependency. Plan challenge P2 keeps Principle I satisfied via the README ADR phrase (no second departure).

## Approach

- **Phase A** — Quill drafts Spec Kit artifacts; Keel analyzes; plan challenge + remediation; Bernstein/Rigger Spec Kit PR; user Gate 1 merge; Build after receipt and pickup.
- **Phase B pickup** (`brief.md` Task ordering step 1): **Keel** re-runs `/speckit-analyze` against `main` (Phase B drift check). **Wisp** supplies recon facts: DEV-572 merge state for Q7 wording; `vocabulary-check.json` path and phrase→destination mapping (line numbers not pinned); "before" heading inventory from README at pickup base; before count of relative links and images; sweep for every test or doc that reads `README.md` or names a README section (new hit stops Build for a Patron ruling). Read-only; stop `needs recon:` / cited Patron ruling on protected expansion.
- **Task order** (`brief.md` Task ordering; analyze round 2 + plan challenge amendments):
  1. Pickup (above). T000 names the commit that contains the full spec package, including Keel's `brief.md` and `CONCLUSIONS.md` edits, before Gate 1 (F4).
  2. One commit: create the nine `docs/operations/*` files **other than** `subtitles.md` from README; **remove those sections** from README (Compose keeps quick start); re-point links/images; update `vocabulary-check.json`; retarget `ProviderKeyDocumentationTests` to `docker-compose.md` (P1); re-point `src/LamuFlix.AppHost/README.md:33` (P3). Move all 80 lines of “Shared service fakes and operator test modes” (`README.md:434–513`) to `docs/operations/shared-service-fakes.md` and re-point the `README.md:73` self-link to that file (T002, FR-004–FR-006, `CONCLUSIONS.md` Phase B drift ruling). Run each retargeted test before and after the commit (L7).
  3. One commit: create `docs/operations/subtitles.md`, remove Subtitles from README, point `SubtitleSetupDocumentationTests` at `subtitles.md` (path + README renames only; `private const string` segments), and re-point any Subtitles vocabulary exception; test stays green every commit; run before and after (L7).
  4. Move story/C4 to `modernization.md`; make the story migration claim and `c4-container.md:15` count-free; add TMDb to both C4 diagrams; reconcile inline C4 with `c4-container.md` so the Enrichment worker folds into the API as consumer and sweeper (P5); apply the same currency fix to README:37 "six boxes" and README:59 enrichment-flow text; per-commit vocab re-point if any excepted phrase moves.
  5. Currency pass + on-the-day command runs; fix docs; record volumes left after Compose teardown without `-v` (F7); mutation marked `SKIPPED (scope-empty)`.
  6. Rewrite README top (lists, quick start, credits with terms checked on the day, operations links; `docs/adr/` line carries constitution.md:650 phrase); per-commit vocab re-point if any excepted phrase moves.
  7. Capture screenshot against isolated stand-in library root; replace `library.png`.
  8. Track `PRODUCT.md` after scrub (after screenshot; separate task).
  9. After inventory, link check (including `c4-container.md` and AppHost README:33), prose sweep, before/after link-image counts, README `ApiKey` negative receipt, vocabulary, gates/tests for both classes, pre-PR DEV-572 re-check, PR-body evidence (incl. DEV-558 verified-vacuous).
  - **Per-commit vocab rule** (brief analyze round 2): each commit that moves an excepted phrase out of a file re-points that phrase's `file:` in the same commit (applies to steps 2, 3, 4, and 6).
  - **Same-commit rule (F2)**: T002, T003, and the P1/P3 edits land in one commit.
- **Do not**: edit app code under `src/` or `web/src/` (carve-out: AppHost README one-sentence re-point only); add tooling/deps; use main-checkout untracked `docs/operations/`; run LocalPlay/secrets/Compose `-v`; invent marketing copy; merge PRODUCT.md into `specs/PRODUCT.md`; touch main checkout; claim the missing `v0.1.0` tag; report mutation or unused web gates as PASS or N/A.

## Verification Approach

- Heading inventory before/after in PR body (FR-005 / SC-002).
- Before/after relative link-and-image counts; paste check output or manual checklist with counts into PR body (F3; FR-019).
- Command table: file, command, ran or not run, result or reason (Q6 / FR-011); volumes left after teardown without `-v`.
- Terms URLs, check dates, verbatim credit wording in PR body (FR-010).
- Screenshot size under 1 MB + visual library-grid check against isolated stand-in root (FR-009).
- Corrected README :5, modernization-story migration claim, `c4-container.md:15` (FR-007); TMDb and worker-into-API fold in both C4 diagrams (modernization.md inline C4 and c4-container.md diagram); README:37/59 currency (P5).
- `PRODUCT.md` tracked commit after scrub (FR-012).
- DEV-558 verified-vacuous recorded (FR-015 / Q4).
- `dotnet test` naming `SubtitleSetupDocumentationTests` and `ProviderKeyDocumentationTests` (FR-013, FR-017).
- `./scripts/run-roslyn-analyzers.ps1`, `./scripts/run-cyclomatic-complexity.ps1` (harness default threshold), `./scripts/run-jetbrains-inspectcode.ps1`, each with `-Files` for both changed `.cs`; report PASS/FAIL/SKIPPED/Could not run; `dotnet format --verify-no-changes`.
- `npm run check:vocabulary` in `web/`; other web gates scope-empty.
- Mutation `SKIPPED (scope-empty)` — "no production C# under src/ changed".
- Every relative link/image in README, `docs/operations/*`, `docs/architecture/modernization.md`, `docs/architecture/c4-container.md`, `docs/architecture/README.md`, and `src/LamuFlix.AppHost/README.md` resolves; prose sweep for README section-name references across `docs/`, `src/**/README.md`, `docker/` and `scripts/` (ADR history exempt); README `ApiKey` search as negative receipt (hand or existing script; no new tooling).
- Pre-PR rebase re-check of DEV-572 merge state (F6).
- Three axis reports; round cap 1+1; no unresolved Critical/High.

## Project Structure

### Documentation (this feature)

```text
specs/DEV-559/
├── brief.md
├── CONCLUSIONS.md
├── ASSUMPTIONS.md
├── spec.md
├── plan.md              # This file (mirrored to private IMPL_PLAN)
├── tasks.md             # Mirrored to private TASKS
├── DRAFTING_RECEIPT.md
├── plan-challenge-fixes.md
└── checklists/
    └── requirements.md  # specify quality checklist only
```

Private Spec Kit mirrors: `C:\Users\lamun\AppData\Local\LamuFlix\artifacts\LamuFlix\DEV-559\plan.md` and `tasks.md` (byte-identical to canonical `specs/DEV-559/` copies).

### Source Code (authorized envelope — brief Files touched)

```text
README.md
PRODUCT.md                                          # newly tracked (copy from main checkout path)
vocabulary-check.json                               # file: re-points only
docs/operations/
├── docker-compose.md                               # new
├── windows-daily-driver.md                         # new
├── home-deployment.md                              # new
├── subtitles.md                                    # new
├── ollama-embeddings.md                            # new
├── library-relative-upgrade.md                     # new
├── verification.md                                 # new
├── observability.md                                # new
└── local-dotnet-tools.md                           # new
docs/architecture/
├── modernization.md                                # new
├── c4-container.md                                 # update
└── README.md                                       # only if architecture-decisions prose
docs/images/
├── library.png                                     # replace in place
└── (optional official provider logo under Q5)
tests/LamuFlix.UnitTests/SubtitleSetupDocumentationTests.cs
tests/LamuFlix.UnitTests/ProviderKeyDocumentationTests.cs   # retarget to docker-compose.md (P1)
src/LamuFlix.AppHost/README.md                      # one-sentence docs re-point only (P3); no code
```

**Structure Decision**: Existing docs tree plus new `docs/operations/` subfolder (ticket file map; §2.3 item 2 not triggered). No app-code edits under `src/` or `web/src/`; the AppHost README sentence is a docs-only re-point carved out of the "nothing under src/ changes" wording.

## Phase 0 / Phase 1 Spec Kit outputs

- **research.md**: omitted — grill Q1–Q10 (incl. Q9 amendment) and plan-challenge rulings freeze inventable unknowns.
- **data-model.md / contracts/**: omitted — no schema or public API change.
- **quickstart.md**: omitted — verification is the brief Done-when evidence list and Q6 command table.
