# DEV-584 Phase 2 brief

**Ticket:** Stabilize the BrowserPlayer test for playback recovery when a bound source becomes ineligible.
**Tier / worktree:** Size M; `F:/Dev/LamuFlix.worktrees/feature-584-spec`, `feature/584-spec`.
**Evidence:** DEV-584 live ticket description, `recon-DEV-584` lines 8–18, `specs/PRODUCT.md` §§3–5, charter §2.3, and the rulings below. The reported CI failures sampled a paused fresh video after `loadedmetadata`. Recon traced the path; the runtime cause remains open for Build to resolve.

## Frozen scope and files

- Required delivery file: `web/src/features/playback/BrowserPlayer.test.tsx`, target case “recovers on a fresh native element when a bound source becomes ineligible.” Keep full continuity coverage on the replacement element: current time, resumed playback (`paused === false`), volume, muted state, and playback rate.
- Conditional delivery file: `web/src/features/playback/useBrowserPlayer.ts`. Q1 authorizes a minimal restoration fix only after deterministic evidence proves restoration fails with prerequisites satisfied. For early sampling, synchronize the test with observed resumption using existing test facilities.
- Exclude `BrowserPlayer.tsx`, unrelated tests and playback paths, retries as remediation, fixed wall-clock sleeps, weaker assertions, deletions, broad rewrites, and new dependencies, architectural layers, schema, API contracts, or LocalPlay, secret or process-launch changes.
- Anything else is a follow-up issue, not a finding in this round. Under Charter §2.3, Patron routes Critical/High findings, broken behavior, or user-requested follow-ups to Rigger for ticketing. Other out-of-scope observations are recorded as “noted, no ticket.”

## Build order and evidence

1. Capture the focused baseline and distinguish events on the old and replacement elements. Confirm replacement identity and metadata listener readiness, dispatch `loadedmetadata` on the replacement, and explicitly drive any actual asynchronous restoration prerequisite. Before delivery edits, compare the target case and restoration path at pickup with the pre-edit Build head after the main drift check. If that path or its behavior differs, repeat the baseline and ordered observation on the pre-edit Build head, record both SHAs, and base the diagnosis on the refreshed evidence. Reconfirm the replacement identity and listener readiness immediately before dispatch, in the same synchronous turn with no intervening await.
2. Record whether complete continuity is observed and when relative to the original assertion. If restoration succeeds and sampling was early, stabilize the test against the observable resume condition. If playback remains paused after prerequisites are met, capture a deterministic failing regression before making the Q1-authorized hook fix. A green baseline by itself cannot establish either diagnosis. Record the play request outcome alongside paused state, including settlement, rejection, or that no promise outcome was observable. Observe any rejection in the probe so its outcome is distinguishable from a timing failure. On the early-sampling branch, wait for `paused === false` on the confirmed replacement with existing async test facilities.
3. During the web TDD loop, prove resume sensitivity. In the target test, temporarily suppress only the replacement element’s play/resume effect using test-side control. Keep metadata handling and restoration of current time, volume, muted state and playback rate active. Record a red specifically at the `paused === false` check or its wait, and record the other four observed values against their expectations. Remove the temporary suppression and record the same case green with all five checks. Recheck the approved diff after cleanup and commit green checkpoints.
4. Run the target case in 20 separate Vitest processes on the final fix. Record each invocation and exit code, the effective worker and seed configuration (including defaults), and the failure count. Return to diagnosis if any run fails. The 20/20 result is bounded evidence, and the single full gate separately checks the web suite. After the focused runs, run `scripts/run-web-gates.ps1` with exit 0. Record the diagnosis, event order, red/green results, focused executions, and full-gate receipt within the standing stage clock box.

## Review and gate closing bar

- Require the diagnosis and all Q2 receipts, passing applicable gates, and all three Size M axes: Risk, Standards, and Spec. Close every in-scope Critical, High, Medium, and Low finding with fix evidence or an explicit allowed disposition and rationale.
- Cap the grill at 12 questions and review/remediation at two rounds with at most two fix commits per round. Report blocked if the closing bar is unmet at round two. Genuinely new third-round findings go to the user's PR review. Three grill questions were used and no assumptions were needed.
- Apply the regular Phase 3 step 5 matrix, including Roslyn, complexity, InspectCode, mutation applicability, property tests, vulnerable packages, format, .NET tests, and required web gates. Record tool-emitted scope-empty exit 2 as non-blocking `SKIPPED (scope-empty)`. A property-test exit 2 requires `propertyTests: opt-out — <reason>` in the task note. Re-verify gates at the exact rebased Phase 5 PR head.
- This is the Phase 2 planning handoff. Build diagnosis, execution receipts and gate results belong to their later stages.

## Full grill exchange

The following is the recorded exchange from `specs/DEV-584/CONCLUSIONS.md` (Q1 `7d6831e7`, Q2 `05d63e82`, Q3 `1e764954`).

---

## Q1 of 12 — Diagnosis-first scope and conditional §2.3 file-scope ruling

**Keel’s question**

> [from Keel] /grill-with-docs DEV-584 — Phase 2 in F:/Dev/LamuFlix.worktrees/feature-584-spec, branch feature/584-spec, task note DEV-584. Q1/12: May the brief freeze a diagnosis-first scope, with the build required to distinguish early sampling from a production race before choosing a fix? I recommend starting in the ticket-named BrowserPlayer.test.tsx with a controlled loadedmetadata/playback-restoration check. Permit a minimal change in the recon-named useBrowserPlayer.ts only if a deterministic reproduction shows that the fresh element still fails to resume after the real restoration prerequisites are satisfied, and give an explicit §2.3 file-scope ruling for that branch of the plan. This keeps the ticket’s two possible diagnoses open without recording either as established. Please give your ruling, rationale and cited basis. Facts come from recon-DEV-584. If you need one that is not there, reply needs recon: <question> and stop there.

**Patron’s ruling**

> [from Patron] Q1/12 ruling: Approved — freeze a diagnosis-first scope starting in BrowserPlayer.test.tsx, with conditional §2.3 item 6 authorization for a minimal restoration fix in useBrowserPlayer.ts only if deterministic reproduction proves a production restoration race.
> - Diagnosis-first rationale & basis: DEV-584 description paragraph 4 requires determining whether BrowserPlayer.test.tsx samples before playback restoration finishes or whether playback restoration itself races while keeping resumed-playback coverage; under specs/PRODUCT.md §3 and lamuflix-team-charter Workspace boundary (lines 10-12, with recon-DEV-584 line 18 observational-only), Spec must keep both ticket-named diagnoses open rather than pre-judging either without runtime evidence.
> - §2.3 item 6 file-scope ruling: Ticket-named web/src/features/playback/BrowserPlayer.test.tsx (:2770-2781, :3116-3146 per recon-DEV-584 lines 9-10) is in scope for the controlled loadedmetadata/playback-restoration check; unnamed web/src/features/playback/useBrowserPlayer.ts (:306-314 recoverElement, :394-439 onMetadata per recon-DEV-584 line 12) is permitted for a minimal fix under Charter §2.3 item 6 and specs/PRODUCT.md §5 item 6 solely if deterministic reproduction proves the fresh element still fails to resume after real restoration prerequisites are satisfied.
> - Scope boundary: If reproduction shows early sampling in the test, useBrowserPlayer.ts stays untouched; BrowserPlayer.tsx, any file deletion or broad rewrite, and Charter §2.3 items 1-5 (dependencies, architecture/layer, schema, API/DTO, Features:LocalPlay/secrets/Process.Start per recon-DEV-584 lines 16-17) are out of scope without a fresh Patron ruling.

---

## Q2 of 12 — Diagnostic evidence order and bounded repeat budget

**Keel’s question**

> [from Keel] DEV-584 Q2/12 — What evidence should distinguish the two Q1 diagnoses and close the regression? I recommend one ordered acceptance sequence: record the focused baseline and event/order observations for the old and replacement elements; dispatch loadedmetadata on the confirmed replacement, drive any actual asynchronous restoration prerequisite explicitly, and observe restored time, paused=false, volume, muted, and rate on that same element. If restoration completes and only the original assertion sampled early, synchronize the target test with observable resumption using existing test facilities. If restoration never completes despite satisfied prerequisites, require a reproducible failing regression before fixing only the hook authorized in Q1. In either case, prove sensitivity by withholding the resume effect so the test fails, then restore it and run the focused case repeatedly and the full web suite through the normal web gate. Fixed sleeps, retries as a fix, and weakened paused assertions are excluded. A green baseline alone does not resolve the cause. May the brief use that evidence and order, and what bounded repeat budget should apply? I recommend 20 fresh focused runs of the final fix and one complete web gate run, with no failures. Please record your complete ruling with sources in CONCLUSIONS.md as in Q1. Same pinned worktree and task note. Facts come from recon-DEV-584. If you need one that is not there, reply needs recon: <question> and stop there.

**Patron’s ruling**

> [from Patron] Q2/12 ruling: Approved — adopt the ordered diagnostic and red-green acceptance sequence, with a bounded repeat budget of 20 fresh focused runs (0 failures) plus 1 full scripts/run-web-gates.ps1 run (exit 0).
> - Ordered diagnostic evidence: Record baseline and old-vs-replacement element event/order observations (waitForFreshElement :2770-2774, onMetadata :394-439 and listener attach :434 per recon-DEV-584 lines 9-12), dispatch loadedmetadata on the confirmed replacement, explicitly drive any asynchronous restoration prerequisite, and verify full expectPlaybackContinuity (currentTime, paused=false, volume, muted, rate at :2776-2781); a single green baseline does not close the diagnosis because DEV-584 paragraph 3 documents intermittent pass/fail behavior on main.
> - Branch fix & exclusions: Synchronize BrowserPlayer.test.tsx (:3116-3146) using existing test facilities if restoration completes and only sampling was early, or require a deterministic failing regression before applying the minimal Q1-authorized useBrowserPlayer.ts fix if restoration fails despite satisfied prerequisites; prove red-to-green sensitivity against the resume effect during the task-pipeline Phase 3 step 2 web-implement TDD loop (committing only green checkpoints), and exclude fixed wall-clock sleeps, test retries as a fix, or any weakening of paused=false / resumed-playback assertions (DEV-584 paragraph 4; specs/PRODUCT.md §3).
> - Repeat & suite budget: Run 20 fresh focused executions of the target test on the final fix with 0 failures plus 1 complete full-suite run via scripts/run-web-gates.ps1 exiting 0, satisfying DEV-584 paragraph 4 (verify focused test and full web suite) and task-pipeline Phase 3 steps 2 and 5 within the §2.2 stage clock box.

---

## Q3 of 12 — Closing bar, gate policy, and review cap

**Keel’s question**

> [from Keel] DEV-584 Q3/12 — What closing rule should the brief bind to the Q1/Q2 frozen scope? I recommend closing only when the diagnosis and Q2 receipts are recorded, applicable Phase 3 gates pass, and the Size M Risk, Standards and Spec axes are present with no unresolved Critical, High or Medium findings and every Low explicitly dispositioned. Use the charter maximum of two review rounds and two fix commits per round, with any third-round findings going to the user on the PR. Scope is the named recovery test and Q1’s conditional minimal hook correction; anything else is a follow-up issue, not a finding in this round. For the gates, run the regular Size M Phase 3 matrix with web gates required, report tool-emitted scope-empty SKIPPED verbatim and non-blocking, and preserve the standard property-test exit-2 policy and exact-head Phase 5 proof. This keeps in-scope regression and gate failures from closing the round while bounding rework. Please confirm or amend this closing rule and record the full exchange in CONCLUSIONS.md. Same pinned worktree and task note. Facts come from recon-DEV-584. If you need one that is not there, reply needs recon: <question> and stop there.

**Patron’s ruling**

> [from Patron] Q3/12 ruling: Confirmed with standing-chain alignment — bind the DEV-584 brief to the Q1/Q2 frozen scope under the chain's standing closing bar, gate matrix, and 2-round / 2-commit cap (specs/DEV-595/CONCLUSIONS.md Q7; task-pipeline §2.2, Phases 3-5).
> - Frozen scope & receipts: Close only when the diagnosis and all Q2 receipts (ordered observation, red-green sensitivity, 20/20 fresh focused runs, and full web gate) are recorded within Q1's frozen scope (BrowserPlayer.test.tsx plus conditional minimal useBrowserPlayer.ts restoration fix); out-of-scope observations are never in-round findings and follow Charter §2.3 follow-up policy (ticket via Patron/Rigger only for Critical/High, broken behavior, or user request; otherwise noted, no ticket).
> - Standing review bar & cap (cited from specs/DEV-595/CONCLUSIONS.md Q7 and task-pipeline §2.2, Phase 4 steps 2-4): Require all three Size M axes (Risk, Standards, Spec) with zero open in-scope Critical, High, Medium, or Low findings (each closed with fix evidence or an explicit allowed disposition with rationale), capped at 2 remediation rounds and 2 fix commits per round (report blocked if unmet at round 2; genuinely new third-round findings go to user PR review).
> - Gate matrix (task-pipeline Phase 3 step 5, Phase 5 steps 2 & 6): Run the full Size M Phase 3 gate suite with scripts/run-web-gates.ps1 required exit 0, report tool-emitted exit-2 scope-empty results verbatim as non-blocking SKIPPED (scope-empty) (never PASS), enforce the task-note propertyTests: opt-out — <reason> requirement before accepting run-property-tests.ps1 exit 2, and re-verify gates on the exact rebased Phase 5 PR head.
