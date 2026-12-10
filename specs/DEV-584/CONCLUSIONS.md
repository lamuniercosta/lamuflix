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
