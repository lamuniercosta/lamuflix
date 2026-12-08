# DEV-595 grill conclusions

---

## Q1 of 12 — Phase A evidence required for spec freeze

**Keel’s question**

> [from Keel] /grill-with-docs DEV-595 in F:/Dev/LamuFlix.worktrees/feature-595-spec; read DEV-595, recon-DEV-595, specs/PRODUCT.md, and lamuflix-team-charter. Q1/12: Must the owner supply or authorize a scrubbed home-cluster probe and sanitized response bodies before the spec can be frozen? I recommend yes: recon lines 157-159 and 172-174 condition filename form, OpenSubtitles eligibility, and timeout handling on the probe; lines 184-195 require the Phase A run and real fixture bodies; line 230 records ruling 8, which requires the spec to name which providers run the step. Lines 231-232 document the evidence gap. The cost is one movie probe before freeze; a conditional draft would leave the provider selection unsettled. Please rule yes/no with cited rationale and the exact owner ask if yes. If no, explain how to satisfy the quoted ticket requirement without altering scope or inventing observed behavior. Keel will append the ruling to specs/DEV-595/CONCLUSIONS.md.

**Patron’s ruling**

> [from Patron] Q1/12 ruling: Yes - owner must supply or authorize the scrubbed home-cluster probe and sanitized bodies before DEV-595 spec freeze. Basis: ticket lines 157,173,184-191 condition filename form, OpenSubtitles eligibility and ruling 8 provider selection on recon; lines 193-195 require fakes from real bodies and line 159 requires the RequestTimeout owner question if extra steps do not fit. Without it the spec would invent observed behaviour or leave provider selection unsettled, contrary to PRODUCT.md section 3 ticket authority. Exact owner ask: Please supply or authorize one scrubbed home-cluster probe on one library movie whose file name carries a release name - SubDL file_name with stem and with extension plus languages, OpenSubtitles query with stem, recording narrowing, required params, request timing against 15s RequestTimeout with MinimumRequestGap, and sanitized real response bodies for the fakes. Append to specs/DEV-595/CONCLUSIONS.md.

**Disposition**

The owner needs to supply the evidence or authorize the probe so the results and sanitized fixture bodies can be recorded before spec freeze. Ruling 8 applies after the release-narrowing results are available. The budget comparison uses the configured whole-provider timeout and respects the request gap. The example settings specify 15 seconds. Basis: recon-DEV-595 lines 151–195 and 226–233, and specs/PRODUCT.md section 3.


---

## Q2 of 12 — Owner release and provider sequence

**Keel’s question**

> [from Keel] /grill-with-docs DEV-595 in F:/Dev/LamuFlix.worktrees/feature-595-spec at 970cc63d. Q2/12. Does the owner release close Q1 and settle the provider plan as one OpenSubtitles moviehash exact request per language when the hash and capability are available, followed by the existing broad fallback on both providers, with the configured whole-provider timeout and request gaps retained? I recommend yes. DEV-595 note lines 12-13 records the owner dropping the stem and the YouTrack update. EVIDENCE.md reports real scrubbed bodies, 11 flagged hash matches, SubDL filename parity with IMDb, query failing to narrow, and timings within budget for the observed hash-plus-broad path. The owner ruling supersedes the older conditional wording in the evidence appendix and recon. The implication is no new port input or SubDL request, and the before/after runtime receipt remains due at delivery. Please confirm with cited basis. Keel will append the full exchange to specs/DEV-595/CONCLUSIONS.md. Facts come from recon-DEV-595 and the explicitly named owner-release evidence. If you need a missing fact, reply needs recon: <question> and stop there.

**Patron’s ruling**

> [from Patron] Q2/12 ruling: Yes - owner release closes Q1 and settles the provider plan as stated. Basis: DEV-595 note lines 12-13 records owner dropping the stem step, YouTrack update, and PR #590 hold released, with exact stage as OpenSubtitles moviehash only and SubDL broad only; EVIDENCE.md DEV-595 section shows 11/11 moviehash_match hits, SubDL file_name parity with imdb_id (no narrowing), OpenSubtitles query broadening to 19 IMDb ids, and hash-plus-broad timings within the 15s RequestTimeout with the 2s gap. Implication confirmed: no new port input and no new SubDL request; the before/after live receipt in ticket Acceptance lines 131-134 remains due at delivery.


---

## Q3 of 12 — Existing API mark and ordering

**Keel’s question**

> [from Keel] /grill-with-docs DEV-595 Q3/12. Which API field represents an exact hit under the owner-approved hash-only scope? I recommend the existing hashMatch boolean from moviehash_match, carried through merge by provider and file ID with true winning, and consumed first in web ranking, preserving the current tie-breaks within each partition. This keeps the contract additive work at zero and avoids a redundant exactMatch alias. Broad rows carrying an explicit provider hash-match flag can retain that signal; do not infer it from filename or from merely appearing in the hash response. Basis: DEV-595 note 12-13, recon-DEV-595 lines 19 and 162-166, evidence hash results, constitution API contract rules. Please give a cited charter 2.3 API ruling and resolve any tie-break distinction between the server and web. Facts come from recon-DEV-595 and the named owner evidence. If you need a missing fact, reply needs recon: <question> and stop there.

**Patron’s ruling**

> [from Patron] Q3/12 section 2.3 API ruling: Yes - existing hashMatch is the exact-hit field; no exactMatch alias and no additive contract work. Basis: SearchSubtitlesResult.cs line 24 already carries HashMatch through the C sharp DTO, openapi.json lines 3885 and 3917, and generated types.ts line 466 hashMatch, satisfying the contract chain; EVIDENCE.md shows all 11 moviehash hits carry moviehash_match true, and OpenSubtitlesSubtitleProvider.cs line 183 sources it from that explicit flag. Merge rule: dedupe by provider and file ID with true winning, and retain only an explicit provider flag on a broad row - never infer from filename or hash-response presence. Tie-break: server CompareRanked remains authoritative for provider order before release name; web rankCandidates adds hashMatch descending as the first key, then its current match, downloads and release keys within each partition, with stable sort preserving server order where web keys tie.


---

## Q4 of 12 — Partial results and provider status

**Keel’s question**

> [from Keel] /grill-with-docs DEV-595 Q4/12. What provider outcome should the existing provider line show if a stage fails after candidates have been collected? I recommend preserving language-valid candidates already collected, surfacing the existing classified failure/timeout/quota status even with candidates, and attempting broad after an exact-only failure if the shared deadline and current rate-limit policy still permit requests. If quota or the deadline precludes a call, report that condition and return accumulated rows. Continue independent provider settlement and propagate caller cancellation. Basis: recon-DEV-595 lines 154-160 and 197-203, owner ruling broad always runs, constitution V-VII. This keeps partial results visible without suppressing provider diagnostics or bypassing budgets. Please rule how to resolve two failures and how to treat wrong-language-only broad responses. Facts come from recon-DEV-595 and named owner evidence. If you need a missing fact, reply needs recon: <question> and stop there.

**Patron’s ruling**

> [from Patron] Q4/12 ruling: Yes - adopt the recommendation, with the two clarifications below. Basis: ticket lines 158-160 keep earlier results, report the problem on the provider line, and settle each provider independently under the whole-provider RequestTimeout; lines 198-201 retain DEV-594 language filtering and DEV-552 provider line. Two failures: keep language-valid candidates already collected, try the next permitted step after a non-blocking failure, and show one classified outcome by precedence quota or rate-limit, then timeout, then generic failure, last in class winning; quota or an expired shared deadline stops further calls and caller cancellation always propagates, never as timeout. Wrong-language-only: dropped rows count as no result for that step, so broad falls through to its next input and ends Empty if no step yields language-valid rows, with no failure status and no effect on preserved exact candidates.


---

## Q5 of 12 — Production and test file boundaries

**Keel’s question**

> [from Keel] /grill-with-docs DEV-595 Q5/12. Can we close the remaining charter 2.3 scope decisions by limiting the production slice to the existing SearchSubtitlesQueryHandler pipeline and useSubtitleAcquisition ranking, using the existing SubtitleSearch capabilities, adapters, DTO and generated contract as behavior and test surfaces? I recommend that slice: the owner release and Q3 eliminate new inputs and public shape, and recon-DEV-595 lines 14-35 identify the existing seams. No dependency changes, project/layer, schema changes, LocalPlay, secret or Process.Start changes, or file deletions/rewrites. Adapter edits are allowed only if required for the existing dedicated moviehash request, language filtering and explicit marker. Tests may add narrowly scoped fixtures and regression files under existing suites. The implication is a bounded change without architectural or constitution exceptions. Please rule with cited basis and identify any mandatory production files beyond those seams. Facts come from recon-DEV-595 and the named owner evidence. If you need a missing fact, reply needs recon: <question> and stop there.

**Patron’s ruling**

> [from Patron] Q5/12 section 2.3 ruling: Yes - the slice is closed as recommended, with no constitution exception and no mandatory production files beyond the named seams. Basis: recon-DEV-595 lines 14-20 identify SearchSubtitlesQueryHandler, the existing SubtitleSearch capabilities and both adapters as the seams, line 19 identifies useSubtitleAcquisition ranking, and lines 30-35 record no dependency, schema, LocalPlay, secret or Process.Start change in scope; DEV-595 note lines 12-13 and Q3 remove the new port input and any DTO or generated-contract change. Mandatory production edits are the handler pipeline and web ranking only; OpenSubtitles adapter edits are permitted solely if required for the dedicated moviehash request, language filtering or the explicit marker at OpenSubtitlesSubtitleProvider.cs line 188, and SubDL, port, DTO and generated files need no edit. Narrow fixtures and regression tests under the existing suites in recon lines 22-27 are in scope; any file beyond this triggers a fresh section 2.3 ruling.


---

## Q6 of 12 — Test strategy and task order

**Keel’s question**

> [from Keel] /grill-with-docs DEV-595 Q6/12. Can we close the plan and acceptance sequence with DEV-594 language behavior and DEV-593 ranking as pickup prerequisites, then provider fakes and handler/route coverage, then web ranking, then full Size M backend/web gates and the scrubbed before/after receipt? I recommend deriving the OpenSubtitles hash and larger overlapping broad WireMock bodies and the SubDL broad-only body from the owner-supplied sanitized responses. Exercise dedicated hash and language requests, no key in URIs, SubDL broad-only, no hash/capability, broad fallback even after a hit, same-provider dedupe and exact-first, preserving candidates and diagnostics on failure, rate limit or deadline, cancellation and independent settlement. Route checks existing hashMatch JSON and per-language order, and web tests both ranking paths with existing tie-breaks and no badge. Capture the main baseline before the change and the same movie/inputs after, with request counts, first three per relevant group and top-release match. Basis: recon-DEV-595 lines 22-27 and 184-225 as amended by owner release and Q2-Q5. This sequences contract behavior ahead of web consumption and reserves live acceptance for delivery. Please rule with any correction. Facts come from recon-DEV-595 and the named owner evidence. If you need a missing fact, reply needs recon: <question> and stop there.

**Patron’s ruling**

> [from Patron] Q6/12 ruling: Yes - close the plan and acceptance sequence as recommended, with one correction. Basis: recon-DEV-595 lines 22-27 name the existing handler, aggregation, adapter and web suites for the fake, handler, route and ranking coverage; lines 197-203 and 205-225 as amended by the owner release and Q2 to Q5 require DEV-594 language rules, dedupe and exact-first ordering, no key in URIs, failure and cancellation preservation, Size M gates, and the scrubbed before and after receipt with request counts, top three and top-release match. Correction: DEV-594 and DEV-593 are pickup prerequisites to re-verify against main at implementation start, not facts assumed from recon; if either is absent, stop as needs recon rather than rebuilding it inside DEV-595. Within that bound, derive the OpenSubtitles hash and overlapping broad WireMock bodies and the SubDL broad-only body from the owner sanitized responses, sequence contract before web ranking with no badge, and reserve the live receipt for delivery.


---

## Q7 of 12 — Grill closure and review loop

**Keel’s question**

> [from Keel] /grill-with-docs DEV-595 Q7/12. Can we close the grill with this review loop? I recommend that confirmed Critical, High, Medium and Low in-scope findings must be closed with evidence or given an explicit allowed disposition with rationale, with zero open in-scope findings at the bar, all three Size M axes and the required gates. Cap remediation at two rounds; if the bar is still unmet, report blocked with remaining findings. Freeze the scope to owner-approved hash-only exact, existing broad fallback, merge/order/status, associated tests and delivery receipt in Q2-Q6; anything else is a follow-up issue, not a finding in this round. Basis: task-pipeline Phase 2 step 3.1 and Phase 4 steps 2-4, owner-release lines 12-13 and ticket acceptance. This ends the Phase 2 grill and lets Quill draft from brief.md, with plan challenge and Gate 1 still ahead. Please confirm the closing bar, cap and shared understanding, or name the remaining decision. Facts come from recon-DEV-595 and the named owner evidence. If you need a missing fact, reply needs recon: <question> and stop there.

**Patron’s ruling**

> [from Patron] Q7/12 ruling: Yes - grill closes on that bar, cap and frozen scope; no remaining Patron decision. Basis: task-pipeline Phase 2 step 3.1 requires brief.md to carry the closing bar, frozen scope, round cap and every grill answer before Quill drafts; Phase 4 steps 2-4 require all three Size M axes and Keel adjudication, and the owner release at DEV-595 lines 12-13 plus Q2 to Q6 freeze hash-only exact, broad fallback, merge, order, status, tests and the delivery receipt. Bar: zero open in-scope Critical, High, Medium or Low findings, each closed with evidence or an explicit allowed disposition with rationale, and all required gates green as defined in Q6. Correction on the cap: two remediation rounds with the pipeline limit of two fix commits per round; if the bar is still unmet, report blocked with the remaining findings, and any genuinely new third-round finding goes to user review on the PR per the pipeline review cap, not into a third remediation round.

---

## Phase 2 analyze — SMOKE-001 mapping

**Question**

> DRAFTING_RECEIPT.md:23 maps SMOKE-001 to T020, while spec-template.md:25-31 requires an assembled-app e2e smoke task. Keel recommends approving one focused existing-suite web/e2e case under Q5 using controlled data (usable hash, marked and broad rows, overlapping result), while keeping T020 as the separate ticket-mandated live receipt.

**Patron's ruling**

> [from Patron] Approved: add one focused smoke case in the existing web/e2e suite for SMOKE-001, and keep T020 as the separate delivery live receipt; the T020-only mapping does not stand.
> - Basis: .specify/templates/spec-template.md lines 25-31 require one e2e check per visible change, run against the assembled app and turned into a web/e2e task; DRAFTING_RECEIPT.md line 23 records that no ruling had authorized that file and that T020 is the live receipt, so the two are distinct obligations, not substitutes.
> - Scope basis: Q5 and brief.md line 17 allow focused fixtures and regressions under existing suites, and web/e2e already exists, so one controlled-data case (usable hash, marked and broad rows, one overlapping result) adds no dependency, project, layer, schema, API, LocalPlay, secret or Process.Start change under specs/PRODUCT.md section 5; no production file beyond Q5 is authorized by this ruling.
> - Keel and Quill apply this in the analyze fix round (brief.md, spec.md, plan.md, tasks.md and DRAFTING_RECEIPT.md): SMOKE-001 maps to the new e2e task, T020 remains the scrubbed before/after home-cluster receipt from Q2 and Q6, and neither is reported as the other.

