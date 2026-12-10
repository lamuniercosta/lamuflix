# DEV-584 grill conclusions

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
