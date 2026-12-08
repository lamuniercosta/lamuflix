# DEV-559 conclusions (Patron rulings)

Grill: Keel with Patron, two rounds, 10 of 12 questions used. Worktree `feature/559-spec` at `e1649d533018ee7311144c8c3953895c8cfcb0e2`. Facts are from `recon-DEV-559`. Patron also verified some facts directly, as noted.

## §2.3 items

- **Item 2 (new top-level folder):** not triggered. `docs/operations/` is a subfolder of the existing `docs/` and is named in the ticket file map (Q1).
- **Item 5 (LocalPlay, secrets, Process.Start):** not triggered. No LocalPlay command is executed and no secrets are used during command verification (Q6).
- **Item 6 (deleting or rewriting an unnamed file):**
  - `PRODUCT.md` is named by Wanted 7. Adding it is not a rewrite (Q8).
  - `vocabulary-check.json` is unnamed, but editing it is forced by the CI vocabulary gate, so it is in scope. The edit is limited to re-pointing `file:` on the existing exceptions (Q10).
  - `docs/architecture/README.md` is not named in the file map. It receives architecture-decisions prose only if that section contains prose beyond links (Q1). This follows "no section text lost".
- **Items 1, 3, 4 (dependency, schema, API):** not triggered. No dependency is added, there is no schema or API change, and no link-check tooling is introduced (Q10).
- **Owner checkboxes:** one, the constitution departure in the Analyze Fix 1 ruling below.

## Rulings

| Q | Ruling | Basis |
|---|---|---|
| Q1 | ACCEPT with two corrections. Layout: one file per moved section, H1 = the old H2 text, no index file. Architecture-decisions prose beyond links goes to the existing `docs/architecture/README.md`, because `docs/adr/README.md` does not exist (Patron verified). `observability.md` must re-point relative image links (`../observability/aspire-dashboard-traces.jpg`); a broken image counts as lost content. | Wanted 1–2; Done-when "one click away / no text lost" |
| Q2 | ACCEPT. The story and its inline C4 go to `docs/architecture/modernization.md`. TMDb is added in both diagrams and at README :5. Migration wording becomes count-free, a correction of a stale fact (ticket 18 vs actual 21). | Wanted 3–4; ADR 0030 |
| Q3 | ACCEPT. Library grid, seeded through the existing import API per ADR 0023, with no new seeding script. The image replaces `docs/images/library.png` in place as a PNG under 1 MB. Caption wording is [assumed]. | Open point 1; Out of scope "Changes to the app" |
| Q4 | ACCEPT. CI badge only. DEV-558 never touched README.md: `git log --grep=DEV-558 -- README.md` returns 0 commits (Patron verified). The survival line is satisfied vacuously and is not a task. | Open point 2; Done-when last line |
| Q5 | ACCEPT. Credit wording is quoted verbatim from each terms page on the day, with the URL and date in the PR body. A logo is added only if the terms require one in documentation. A missing in-app attribution is out of scope: it gets a follow-up via Rigger only if the terms make it a requirement, otherwise noted, no ticket. | Wanted 6; Out of scope |
| Q6 | ACCEPT with one addition. Read-only and idempotent commands are run on the day. Host, cluster, real-library, secret and LocalPlay commands are marked not run, with the reason. Mutation testing is marked not run ("runtime cost; covered by CI"). Addition: Compose teardown runs without `-v`. If the doc shows `-v`, the doc keeps the command and the PR marks that flag not run. | Done-when 4; Wanted 3; §2.3 item 5 |
| Q7 | ACCEPT. The quick start has no tag checkout, because no `v0.1.0` tag exists. The missing tag is the user's release act: noted, no ticket. DEV-572 caveat ruled YES: if DEV-572 is merged when Phase B starts, the list says "no video transcoding", otherwise it keeps the ticket's five gaps verbatim. Docs describe HEAD as shipped, not plans. | Wanted 1; Problem bullets; PRODUCT.md copy rule |
| Q8 | ACCEPT. Copy the root `[historical-development-root]\LamuFlix\PRODUCT.md` verbatim, read it in full and scrub it before commit. Do not merge it with `specs/PRODUCT.md`. The main checkout stays untouched. If the scrub finds private data, stop and report to Bernstein; do not edit the owner's text silently. | Wanted 7; worktree rule |
| Q9 | ACCEPT. Change only the path constant and the heading-level helper. Assertions stay unchanged in count and meaning. The three gates run on that one .cs file. **Amended (Keel, drafting):** there is no heading-level helper at HEAD; the test does whole-file `Contains` (recon-DEV-559 line 15), so no locator is changed or added. Scope is the path (as `Path.Combine` segments to `docs/operations/subtitles.md`) plus renaming README-named identifiers and failure messages; assertions unchanged. See brief Q9. | Wanted 5; recon-DEV-559 line 15 |
| Q10 | ACCEPT with one addition. Round cap: 1 review and 1 remediation round, then residual blockers go to Bernstein. The `vocabulary-check.json` exceptions are file-scoped to README.md (entries at lines 16, 21, 63, 68 and 132; Patron verified). Each moved phrase gets its exception re-pointed to the new file, with the same phrase and reason. No new exceptions and no widened phrases. Local command: `npm run check:vocabulary` in `web/` (workflow `.github/workflows/vocabulary.yml`). | Done-when; CI gate; §2.3 item 6 |

Follow-ups: none filed. Noted, no ticket: the missing `v0.1.0` git tag.

## Analyze Fix 1 ruling (step 3.3): README Documentation Rule

**Verdict: (b) constitution departure. `blocked: structural`, one owner checkbox on the spec PR. Gate 1 stays closed until the owner answers.**

- `constitution.md:1072-1073` says the README MUST *carry* the modernisation narrative, C4 container diagram, trace screenshot, compose run, gate run and ADR links. A link to another file does not carry the content, so ruling (a) would read a MUST as a SHOULD. Patron does not loosen a constitution MUST by interpretation.
- The ticket (Wanted 2 and 4, brief Q1 and Q2) explicitly moves the narrative, C4 and operations sections (including the trace screenshot via `docs/operations/observability.md`) to `docs/`, leaving links and the quick start. Ticket text is approved, so Patron judges the departure necessary and keeps it. The ADR links and the compose quick start stay in the README; the narrative, C4, trace screenshot, full compose section and gate commands become links.
- `plan.md:55` cited a CONCLUSIONS ruling that did not exist. This section is now that ruling. Keel re-points the plan row to it and changes its verdict from PASS to `departure, owner checkbox`.

**Owner answer:** approved. The owner ticked the checkbox on draft PR #526 (task note DEV-559 line 16, 2026-11-28). The structural block is cleared. Ordinary Gate 1, the merge of the Spec Kit PR, is still pending.

Owner checkbox text: `- [ ] DEV-559 departs from constitution Documentation Rules (constitution.md:1072-1073): README links to the modernisation narrative, C4 diagram, trace screenshot, full compose and gate instructions in docs/ instead of carrying them. Approve the departure, and amend the rule to README MUST carry or link to these items (amendment is a separate owner act, not part of DEV-559).`
## Plan challenge rulings (step 6)

Keel adjudicated Sentry (4 Medium, 3 Low), Ledger (2 High, 3 Medium, 2 Low) and Compass (0 findings). Keel verified each accepted finding at file:line. Patron ruled P1-P5 on 2026-11-28. None of them changes the ticket text, and none needs an owner checkbox. Follow-ups: none.

| P | Finding | Ruling | Basis |
|---|---|---|---|
| P1 | Ledger H1 | ACCEPT. Retarget `tests/LamuFlix.UnitTests/ProviderKeyDocumentationTests.cs` in the T002 commit, using the Q9 rule. The path becomes `Path.Combine` segments to `docs/operations/docker-compose.md`. Only README-named identifiers and messages are renamed (constant, `ReadReadme` → `ReadComposeDoc`, `readme` local, `Readme_` → `ComposeDoc_`, failure message). Assertions stay unchanged. The three .NET gates run on both `.cs` files. The T001 sweep for README readers stays; a new hit stops Build for a ruling. | Gate-forced edit (the named T002 move turns `dotnet test` red), §2.3 item 6 carve-out; Q9/Q10 precedent |
| P2 | Ledger H2 | ACCEPT, no departure. The one-line `docs/adr/` link below the README top block carries the exact `constitution.md:650` phrase: "ports and adapters, feature-organised core, explicit handlers with decorators". Add an FR and T009 acceptance for it. The plan's Principle I row becomes PASS-with-condition. | `constitution.md:650`; brief Decisions already plans the line |
| P3 | Ledger M5 | ACCEPT. In the T002 commit, re-point the one sentence at `src/LamuFlix.AppHost/README.md:33` to `../../docs/operations/library-relative-upgrade.md`. ADR history (ADR-0001:21, 0040:27) stays untouched. T013 adds a prose sweep for README section-name references. | Done-when "one click away / no text lost"; Q1; re-point, not rewrite (§2.3 item 6) |
| P4 | Ledger M3 | ACCEPT. Q6 amended: mutation is reported as `SKIPPED (scope-empty)`, with the reason "no production C# under src/ changed". Web gates other than `check:vocabulary` are also reported scope-empty. Never N/A, never PASS. | `AGENTS.md:125,133-134`; Q6 intent unchanged |
| P5 | Ledger L6 | ACCEPT. T006 reconciles the inline C4 with `docs/architecture/c4-container.md`: the worker folds into the API container as consumer + sweeper, and TMDb is added. The README:37 and README:59 text gets the same currency fix as it moves to `modernization.md`. | Wanted 3; Q2; Q7; ADR 0021 |

Keel-adjudicated without a Patron ruling, all within the brief. Keel amended the brief:

- **Sentry F1 (Medium), ACCEPT.** After the move, T013 searches `README.md` for `ApiKey` and records the output in the PR body as a negative receipt.
- **Sentry F2 (Medium), ACCEPT.**
  - T001 re-derives the vocabulary mapping as phrase → destination file. Line numbers are not pinned.
  - T005, T006 and T009 each carry the explicit vocabulary re-point line.
  - T002, T003 and the P1/P3 edits land in one commit.
- **Sentry F3 (Medium), ACCEPT.** T001 records the count of relative links and images next to the before inventory. T013 records the after count and pastes the check output, or the manual checklist with counts, into the PR body.
- **Sentry F4 (Medium), ACCEPT.** The Keel and Quill spec edits are committed before Gate 1. T000 names that commit.
- **Sentry F5 (Low), PARTIAL.**
  - Accepted: T011 runs after T008, so the screenshot reflects the currency-passed Compose commands.
  - Rejected: making T012 independent of T011. They are a sequential pair for one Build lane, and there is no gain in loosening the round-1 order.
- **Sentry F6 (Low), PARTIAL.** Q7 pins the DEV-572 check at Phase B start, so no re-check is added at T009. At the pre-PR rebase, T013 re-checks DEV-572. If DEV-572 is merged and rebased in, the Q7 wording applies, because the docs describe HEAD.
- **Sentry F7 (Low), ACCEPT.**
  - T011 seeds against an isolated stand-in library root, such as the default `./docker/sample-library` or a temp root, never a real-media `Library:RootPath`. It confirms that no real paths are visible before the capture.
  - T008 records any volumes left after teardown without `-v`.
- **Ledger M4 (Medium), ACCEPT.**
  - T013 names `./scripts/run-roslyn-analyzers.ps1`, `./scripts/run-cyclomatic-complexity.ps1` and `./scripts/run-jetbrains-inspectcode.ps1`, each with `-Files` for both changed `.cs` files.
  - It reports exit codes with PASS/FAIL/SKIPPED/Could not run semantics.
  - The complexity threshold is cited as the harness default rather than restated.
- **Ledger L7 (Low), ACCEPT.**
  - Path segments are `private const string`.
  - The tests keep the AAA headers only and get no new comments.
  - The renames follow `Method_Condition_Expected`.
  - Each retargeted test is run before and after its move commit, to show the assertions still hold.

## Phase 2 step 7 gate1 ruling (Patron, 2026-11-28)

- **gate1: provisional.** Basis: /speckit-analyze round 3 CLEAN (DEV-559:20); plan challenge adjudicated and all 14 plan-challenge-fixes.md items verified, package FROZEN (DEV-559:24,27); constitution.md:1072-1073 departure owner-approved on PR #526 (DEV-559:16); checklists/requirements.md User-Visible Outcome items ticked.

## Phase B pickup drift ruling: Shared service fakes section (Patron, 2026-12-01)

- **Ruling: move it to a 10th operations file, `docs/operations/shared-service-fakes.md`, in the T002 commit. No structural escalation.**
  - Basis: FR-004 (spec.md:192) requires every README operations H2 to become its own `docs/operations/` file. The H2 `Shared service fakes and operator test modes` (README.md:434-513 at aa3bb4e7; recon-DEV-559:86-87) is an operations H2 that reached main after the Phase A base, so the rule covers it. The counts of nine and eight in brief.md:77, plan.md:13/33/71 and T002 are counts derived from that rule, not a closed list. Keeping the section in README would break FR-004, and folding it into another file would break the one-file-per-H2 rule.
  - Shape: the H1 is the old H2 verbatim, subheads move up one level, and all 80 lines move (FR-005 heading inventory). The README:73 self-anchor link is re-pointed to `docs/operations/shared-service-fakes.md` (FR-006). No vocabulary entry or test names the section (recon-DEV-559:88), so T003 is unchanged.
  - Not structural: the ticket already delivers the operations move into the planned `docs/operations/` folder. There is no new dependency, project, schema, API, LocalPlay, secret or `Process.Start` change, and the ticket text is unchanged. Keel applies the count and file-list amendment (nine to ten and eight to nine in brief, plan and T002, plus the file name) before Build.
- **T000 note:** recon-DEV-559:85 names `32b52713` (spec package freeze) as being in origin/main, which is an ancestor of HEAD (recon-DEV-559:7). That satisfies the requirement to name the full-package commit. Keel records the Gate 1 receipt.

## T000 Gate 1 receipt

- **Ordinary Gate 1 complete.** The Conductor confirmed that Spec Kit PR #526 merged.
- **Spec package freeze commit** `32b52713413914aa0385c64dacef106dd3997387` is in the pickup branch ancestry (`recon-DEV-559:85`, with ancestry verified at `ce940ffc`).
- T001 pickup analysis is required before T002+.

## T010 TMDb in-app attribution (Patron, 2026-12-01)
Ruling: follow-up ticket needed; DEV-559 stays docs-only and is unblocked.
- TMDb API terms section 3 requires the quoted notice prominently in or on the application plus the TMDB logo (specs/DEV-559/pr-evidence.md:90,94,96); the app has the notice only in OutsideLibrarySection and no logo, so this is a terms-compliance gap (broken behaviour), which qualifies for a follow-up per Patron duties.
- T010 (tasks.md:104) routes in-app attribution to a Patron to Rigger follow-up; adding app UI here would break the docs-only frozen scope (recon-DEV-559:13), so no change to DEV-559 ticket text and no structural escalation.
- Follow-up: frontend-only, no dependency, API, or schema change; size:S, filed by Rigger under the DEV-559 parent epic. OMDb needs no in-app credit (pr-evidence.md:89,96): noted, no ticket.
