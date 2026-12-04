# DEV-557 — Patron rulings (grill with Keel, HEAD e1649d53)

Sources: ticket DEV-557 (`get-task.ps1`), `recon-DEV-557`, task note `DEV-557`, `specs/PRODUCT.md` §5, DEV-551 frozen `specs/DEV-551/plan.md` @ `d115a12e` (branch `feature/551-spec`, not on main).

## Q1 — Shared harness with DEV-551
**Ruling: accept Keel (1), with one forced-edit clause.** DEV-557 consumes the harness DEV-551 lands and defines no rival harness; spec.md names the contract cases and adapter fixtures only; Phase B pickup is blocked until DEV-551 implementation merges to main; Phase B drift check re-verifies harness type names on main and repins the plan to them.
- Ticket *Wanted* 4 ("shares one harness with the subtitle contract suite from DEV-551") and *Needs* ("Run after DEV-551") are ticket text, so the sequencing is already decided — not a §2.3 escalation.
- DEV-551 plan.md (`d115a12e`) freezes only a "shared abstract WireMock suite through real typed HttpClients" and names no generic harness types, so the spec must not hard-code names before main has them.
- If the merged DEV-551 harness is subtitle-bound, extracting the provider-agnostic part (WireMock server lifetime, DI host build, telemetry capture) into a base both suites use is in scope: forced by *Wanted* 4 (charter §2.3 item 6 forced-edit carve-out). Any change to DEV-551's subtitle assertions is not.

## Q2 — Run against `ChainedMetadataProvider`
**Ruling: no** (ticket default).
- Ticket *Open points*: "Default: no. The chain has its own tests for fallback order"; *Out of scope*: changing chain selection.

## Q3 — 401 reporting
**Ruling: accept ticket default.** spec.md records each adapter's current 401 outcome with file:line; if they differ the suite asserts OMDb behaviour, TMDb is brought to it only if the ticket's "reported as a key problem" requires it, and the PR body states the difference.
- Ticket *Open points*, second bullet, verbatim default.

## Q4 — What leaves the adapter classes
**Ruling: accept Keel (4).** Only cases present in both families (lookup, resilience, telemetry — not resilience alone) move to the suite; single-adapter cases (TMDb cancel-during-request, `TmdbSignal`, `Trailer`, `Mapping`, composition and chain-composition tests) stay. Where a twin carries an adapter-specific assertion the contract cannot express, only that residual assertion stays in the adapter class.
- Ticket *Wanted* 3 and *Done when* 2.

## Q5 — Stryker and line count
**Ruling: accept Keel (5), measurement defined.** Stryker before (on base) and after (on head) mutating `OmdbMetadataProvider.cs` and `TmdbMetadataProvider.cs` with identical config/settings; receipts recorded; score must not drop per file. Line-count drop is measured over the 12 recon files (5,072 at e1649d53) **plus** every new DEV-557 contract/fixture file; harness lines that DEV-551 merged are excluded, harness lines DEV-557 adds are counted.
- Ticket *Done when* 3–4; recon-DEV-557 lines 19–32 (12-file baseline).

## Q6 — Charter §2.3 care items
**Ruling: none triggered.** No new dependency (WireMock.Net, xUnit v3 already in IntegrationTests per DEV-551 plan), no new project/layer (lands in existing `tests/LamuFlix.IntegrationTests/`), no schema, no public API, no LocalPlay/secrets/`Process.Start`. Test-file deletes and rewrites are limited to twin-case removal in the named families; edits outside them other than the Q1 harness clause need a new ruling.
- Ticket *Where it lands*; `specs/PRODUCT.md` §5; recon-DEV-557 line 9.
- WireMock key/token values in tests are fake literals only; no real key is committed (scrub rule).

## Q7 — Baseline InspectCode warnings
**Ruling: fix them if `SecondaryMetadataProviderTelemetryTests.cs` is in the diff at all** (not only if the two lines are touched); otherwise leave them, noted, no ticket.
- The InspectCode gate analyses changed files, so any edit to that file surfaces `MethodHasAsyncOverloadWithCancellation` at :98,:102 and fails the gate (task note DEV-557, Gauge baseline) — gate-forced edit. Likely, since telemetry twins leave that file.

Grill closed at 7 questions; no taste item arose, so no `ASSUMPTIONS.md` entry.

## Plan challenge adjudication (Keel, step 6, HEAD c8a1b696)

Inputs: findings-DEV-557-Sentry (8), findings-DEV-557-Ledger (10), findings-DEV-557-Compass (0, clean). All three Size M axes present. 0 Critical, 0 High. No ticket-text change and no constitution departure, so no owner checkbox. Decision changes recorded first in `brief.md` "Plan challenge decisions" P1-P11.

| Finding | Ruling | Basis | Fix item |
|---|---|---|---|
| Sentry F1 harness capabilities | Accept (P4) | brief Test strategy; FR-001; Q1 | 1 |
| Sentry F2 isolation / timing | Accept (P5) | plan Technical Context no invented SLA; FR-001, FR-006 | 2 |
| Sentry F3 draft inventory all families | Accept (P6) | brief Contract case set; ticket Wanted 3, Done when 2 | 3 |
| Sentry F4 ordinary-401 stub excludes quota body | Accept (P7) | FR-003; recon OMDb :414, :452-455 | 4 |
| Sentry F5 cancel twin vs stay | Accept (P6), checklist line only | Q4 | 3 |
| Sentry F6 harness line attribution | Accept (P3) | Q5 | 5 |
| Sentry F7 Stryker receipt completeness | Accept, merged into P8 | Q5; pipeline mutation honesty | 6 |
| Sentry F8 Q7 likely | Noted, no change; plan already orders it | Q7 | none |
| Ledger M1 OMDb in Q3 carve-out | Accept (P1) | Q3 brings TMDb to OMDb only; Q6 | 7 |
| Ledger M2 stay files editable | Accept (P2) | Q4 names them stay; Q6 | 8 |
| Ledger M3 open-ended DEV-551 extraction | Accept (P3) | Q1 forbids subtitle assertion changes; Q6 | 5 |
| Ledger M4 mutation gate handling | Accept (P8) | Q5; Done when 3 | 6 |
| Ledger M5 repin ownership | Accept (P9) | Q1 repin; charter commit format | 9 |
| Ledger L1 line-count comparator | Accept (P10) | brief ordering step 2 | 10 |
| Ledger L2 inventory location | Accept (P11) | FR-004 order | 11 |
| Ledger L3 commit format | Accept (P11) | charter commit rule | 11 |
| Ledger L4 story labels | Accept, cosmetic note | Spec Kit tasks format | 12 |
| Ledger L5 expected Q3 outcome none | Accept (brief Files touched) | recon OMDb :452-455, TMDb :537-540 | 7 |
| Compass | Clean, nothing to adjudicate | — | none |

Ledger M4 cites `run-mutation.ps1` SKIPPED/exit 2 and maxKillShare 50% / killFileSpan 15. The ruling does not depend on those values: Gauge reports whatever verdict and kill-share/span lines the script prints. Fix list: `specs/DEV-557/plan-challenge-fixes-r1.md` (12 items, routed to Quill via Bernstein). Plan freezes after Quill applies the list and Keel verifies it.

## Plan freeze (Keel, step 6 verify)

Quill applied fix list r1, 12/12; Keel verified each item read-only. `/speckit-analyze` result: 0 CRITICAL, 0 HIGH, 0 MEDIUM, 2 LOW; FR 9/9 and SC 5/5 covered; private IMPL_PLAN/TASKS byte-identical to canonical. The two LOWs, both non-blocking, are deferred to the Phase B repin commit (names and paths only): I1, plan.md Scale/Scope cites 5,072 without "historical context only" (P10 comparator is correct elsewhere); U1, the plan.md Documentation tree omits `twin-inventory.md`. **PLAN FROZEN** at the commit that adds this section.

## Gate 1 (Patron, step 7, frozen HEAD 808063d7)
**Ruling: gate1: provisional; no owner checkbox.** Spec, plan and tasks are ready for the Spec PR.
- `/speckit-analyze` 0 CRITICAL/HIGH/MEDIUM, FR 9/9, SC 5/5; plan challenge adjudicated (Sentry/Ledger/Compass, table above), fix list r1 12/12 landed (task note DEV-557 lines 14-20). Two LOWs (I1, U1) deferred to the Phase B repin, names only.
- User-visible outcome: spec.md states "Nothing visible" with reason (no `ui` tag); no checklist required.
- No ticket-text change and no constitution departure (Q6, adjudication header), so neither §2.3 escalation applies.

## Phase B harness-name repin (Keel, T001)

- Pickup base `a6d75ea78afdd36f6af05535b5efbf84b7f078ca` on main. The repin is recorded by the commit `DEV-557 - Repin harness names to DEV-551 main`.
- Q1 extraction candidate: `tests/LamuFlix.IntegrationTests/SubtitleProviderContractSuite.cs` (`SubtitleProviderContractSuite`), blob `1dea444fba9ff25250cca3c527569f2fbe2c7ab9`, 547 lines at pickup. `tests/LamuFlix.IntegrationTests/LoopbackWireMock.cs` is a supporting helper outside the Q1 extraction. Basis: `recon-DEV-557` lines 47–58. The Q5 history stat is 637 additions against `e1649d53`, attributable to DEV-551 and excluded from DEV-557's measure (line 65).
- DEV-557 pins `MetadataProviderContractSuite`, `MetadataProviderContractTests` (OMDb fixture), and `SecondaryMetadataProviderContractTests` (TMDb fixture) to matching `.cs` files under `tests/LamuFlix.IntegrationTests/`. The test family names in `recon-DEV-557` line 64 and constitution VIII supply the naming pattern.

## Phase B Q5 mutation receipt ruling (Keel, T012)

- Gauge recorded the T002 baseline at `b6387f3a224e` and the first T012 receipt at `b709bcc9`. OMDb rose from 109/111 (98.20%) to 110/111 (99.10%). TMDb fell from 66/171 (38.60%) to 62/171 (36.26%). The Q5 line count passed at 5,860 against 5,892. The reported empty diff under `src/` and `tests/LamuFlix.UnitTests/` warrants checking reproducibility. It does not establish why the scores differ. Evidence: DEV-557 task note, lines 14 and 19.
- Gauge should rerun T012 once on `b709bcc9` in a clean run with the recorded T002 command and effective settings, including both adapter mutation targets, the UnitTests project, `since=false`, and `additional-timeout=90000`. Verify the settings match before comparing. Keep the first receipt and retain the rerun command, effective settings, and per-mutant report. Adding IntegrationTests changes the measurement and cannot be compared against the UnitTests baseline.
- T012 remains open. If the rerun falls below either baseline or conflicts with the first receipt, return the evidence for adjudication. Compare mutant identities and outcomes across the receipts and identify any input or execution difference before accepting a superseding receipt. If existing receipts cannot explain the discrepancy, seek a controlled comparison of the pinned base and head with identical inputs. Do not waive the per-file requirement as variance. Basis: ticket *Done when* 3, brief Q5/P8, plan Stryker / lines, and tasks T002/T012. T013's scope-empty mutation verdict is separate.

## Phase B Q5 final disposition (Keel, T012-T013)

**T012 PASS.** Accept Gauge's controlled pair as the Q5 comparison under the preceding ruling. The base was `b6387f3a224e1dbe38e36b5332c903b7897a0da8` and the measured head was `7bd7178593e46bb898f8c789f6b474b7cdb1d5b2`. Gauge ran both sequentially on the same machine from `src/LamuFlix.Infrastructure`, using `dotnet stryker -f <config> -p LamuFlix.Infrastructure`. Both configs target `Adapters/OmdbMetadataProvider.cs` and `Adapters/TmdbMetadataProvider.cs`, select only the worktree's UnitTests project, disable since filtering and coverage analysis, use MTP, and set `additional-timeout` to `90000`. The test-project path prefix is the only config difference. Recon found an empty diff for `src/`, `tests/LamuFlix.UnitTests/`, and `stryker-config.json`.

| Adapter | Paired base | Paired head |
|---|---:|---:|
| OMDb | 109/111 (98.20%) | 110/111 (99.10%) |
| TMDb | 61/171 (35.67%) | 71/171 (41.52%) |
| Combined | 170/282 (60.28%) | 181/282 (64.18%) |

Both files meet the per-file no-drop assertion, and both paired head scores also meet the original T002 baselines. The paired JSON reports have identical mutant identities and identical Ignored and CompileError sets. One OMDb outcome changed from Survived to Killed. TMDb had 20 Survived-to-Killed and 10 Killed-to-Survived changes. The earlier TMDb drop did not recur in either subsequent head receipt. The observed outcome variation has no established cause, and these measurements do not establish a coverage gain from the integration-test consolidation. Both direct Stryker runs exited 2 at the configured 80% break threshold and produced the Q5 comparison receipts. The Q5 line-count assertion also passed at 5,860 against 5,892.

**T013 complete.** Gauge's gate receipt at `b709bcc9` reports Roslyn, complexity (default and refactor threshold 6), InspectCode, property tests (181), vulnerable-package scan, format, and `dotnet test` passed. Web and harness mutation were `SKIPPED (scope-empty)`. The measured head adds only the prior conclusions entry, and this closure changes only the conclusions and task checkboxes. T013 completion uses the existing receipt for the unchanged implementation.

Evidence comes from the `DEV-557` task note (lines 14, 19-21, 25-26), `recon-DEV-557` (lines 83-89), and the worktree receipts in `tmp-stryker-paired/` (`summary.txt`, `base-mutation-report.json`, and `head-mutation-report.json`). Basis is ticket *Done when* 3-4, brief Q5/P8, and tasks T002/T012/T013.

## 2026-12-04 - PR #558 container-build red (Trivy fixable-critical API image scan) - ruling: option A

**Ruling:** DEV-557 follows the DEV-554 Option A standing ruling; PR #558 moves to awaiting-merge, no block, no park. Follow-up is DEV-586 (no new ticket).
- Basis: standing ruling specs/DEV-554/CONCLUSIONS.md:201-206 (same pre-existing main drift in the pinned aspnet:10.0 base image, already ticketed as DEV-586 at top of the ready queue per the Main-CI-red rule); cited once per chain, not re-ruled.
- Scope: PR #558 diff is tests and specs only (no src, Dockerfile, CI workflow, or package file), so the red check is not caused by this ticket; 8 of 9 checks incl. gitleaks green and all local gates pass (Conductor-supplied, not re-verified).
- Action: PR #558 gets a comment linking DEV-586 and comment 7417809002; the merge decision on the red non-ticket check stays with the user.
