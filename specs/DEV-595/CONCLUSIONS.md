# DEV-595 grill conclusions

---

## Q1 of 12 — Phase A evidence required for spec freeze

**Keel’s question**

> [from Keel] /grill-with-docs DEV-595 in F:/Dev/LamuFlix.worktrees/feature-595-spec; read DEV-595, recon-DEV-595, specs/PRODUCT.md, and lamuflix-team-charter. Q1/12: Must the owner supply or authorize a scrubbed home-cluster probe and sanitized response bodies before the spec can be frozen? I recommend yes: recon lines 157-159 and 172-174 condition filename form, OpenSubtitles eligibility, and timeout handling on the probe; lines 184-195 require the Phase A run and real fixture bodies; line 230 records ruling 8, which requires the spec to name which providers run the step. Lines 231-232 document the evidence gap. The cost is one movie probe before freeze; a conditional draft would leave the provider selection unsettled. Please rule yes/no with cited rationale and the exact owner ask if yes. If no, explain how to satisfy the quoted ticket requirement without altering scope or inventing observed behavior. Keel will append the ruling to specs/DEV-595/CONCLUSIONS.md.

**Patron’s ruling**

> [from Patron] Q1/12 ruling: Yes - owner must supply or authorize the scrubbed home-cluster probe and sanitized bodies before DEV-595 spec freeze. Basis: ticket lines 157,173,184-191 condition filename form, OpenSubtitles eligibility and ruling 8 provider selection on recon; lines 193-195 require fakes from real bodies and line 159 requires the RequestTimeout owner question if extra steps do not fit. Without it the spec would invent observed behaviour or leave provider selection unsettled, contrary to PRODUCT.md section 3 ticket authority. Exact owner ask: Please supply or authorize one scrubbed home-cluster probe on one library movie whose file name carries a release name - SubDL file_name with stem and with extension plus languages, OpenSubtitles query with stem, recording narrowing, required params, request timing against 15s RequestTimeout with MinimumRequestGap, and sanitized real response bodies for the fakes. Append to specs/DEV-595/CONCLUSIONS.md.

**Disposition**

The owner needs to supply the evidence or authorize the probe so the results and sanitized fixture bodies can be recorded before spec freeze. Ruling 8 applies after the release-narrowing results are available. The budget comparison uses the configured whole-provider timeout and respects the request gap. The example settings specify 15 seconds. Basis: recon-DEV-595 lines 151–195 and 226–233, and specs/PRODUCT.md section 3.

