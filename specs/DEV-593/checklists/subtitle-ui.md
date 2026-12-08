# Subtitle UI Requirements Checklist: Subtitle side panel and Find subtitles popup

**Purpose**: Unit tests for the requirements writing — validate that the DEV-593 requirements are complete, clear, consistent and unambiguous before planning and Build.
**Created**: 2026-12-08
**Feature**: [spec.md](../spec.md)
**Audience**: reviewer (plan challenge, Gate 1, PR review)
**Depth**: Standard

Every item asks whether the requirement text is well written, not whether the code works. Sources: `spec.md`, `brief.md`, `CONCLUSIONS.md`, `recon-DEV-593:28–104` and `:109–140` (current note lines; the ticket-internal numbers in the note headings are historical).

## Panel layout and responsiveness

- [ ] CHK001 Are the side panel's position, vertical extent and width stated as concrete values rather than adjectives (docked right, player top to just above the control bar, about 22rem)? [Clarity — FR-001]
- [ ] CHK002 Is the narrow-player breakpoint for the full-width rule stated with a single number, so two implementers cannot read different thresholds? [Clarity — FR-001]
- [ ] CHK003 Is "inside the player at every tested size and in fullscreen" tied to the named receipt sizes rather than left as an open-ended claim? [Completeness — FR-003, SC-005]
- [ ] CHK004 Is the Options tab's required change bounded ("unchanged apart from the taller panel") so no reviewer can read it as permission to restyle it? [Boundary — FR-002]
- [ ] CHK005 Are the removed Subtitles-tab controls enumerated exhaustively rather than described as "acquisition controls"? [Completeness — FR-007]
- [ ] CHK006 Is the no-tracks state specified with both its message and its button, not just "an empty state"? [Edge case — FR-006]

## Popup geometry, dismissal and video behaviour

- [ ] CHK007 Are the popup's width, maximum width and maximum height each stated numerically, with the narrow-player fill rule? [Clarity — FR-009]
- [ ] CHK008 Is the popup title format specified exactly, including the separator and the year parentheses? [Clarity — FR-010]
- [ ] CHK009 Are all three dismissal methods named, and does each carry the same focus-return requirement and the same "playback state and position unchanged" requirement? [Consistency — FR-011]
- [ ] CHK009a Is page-delivered Escape specified as closing only the dialog and never requesting a fullscreen exit, and is native fullscreen exit with the popup open specified as closing it once through the same dismiss path with the CC panel retained, **Find more subtitles** focused and playback uninterrupted? [Completeness — FR-011, ADR 0058]
- [ ] CHK009b Is the dismissing outside click specified as not reaching the player's pause or seek handling? [Boundary — FR-011, FR-012]
- [ ] CHK010 Is "the video keeps playing" stated as a prohibition on pausing, so a pause-on-open implementation cannot pass review? [Clarity — FR-012]
- [ ] CHK011 Is the hotkey suppression specified per key (Space ticks a checkbox, arrows do not seek) rather than as "hotkeys are off"? [Clarity — FR-013]

## Search session semantics

- [ ] CHK012 Is "one search session" defined as one session per opening, scoped to the movie and the dialog, so that dismissal ends that session's dialog-only search work while a later opening may start a new session — and does the text avoid reading "one session" as a ban on a new dialog session after dismissal? [Clarity — FR-014]
- [ ] CHK013 Are the only two ways to extend a session — Add language and per-language Retry — stated as explicit actions, distinguishing them from the automatic open-time search? [Completeness — FR-014, FR-015, FR-020]
- [ ] CHK014 Is the dismiss behaviour for in-flight search stated separately from the dismiss behaviour for a submitted batch, so the two cannot be conflated? [Consistency — FR-014, FR-026]
- [ ] CHK015 Is the cross-movie guard stated as a requirement on the batch and the session, not only as an edge case? [Edge case — FR-026, spec Edge Cases]
- [ ] CHK015a Is the per-opening identity stated so a late provider answer can populate neither a reopened popup for the same movie nor a newly shown movie? [Edge case — FR-014]

## Results table

- [ ] CHK016 Are group ordering rules stated for both preferred and added languages, with the configured order named as the source? [Clarity — FR-016]
- [ ] CHK017 Is the within-group ranking stated as an ordered pair of keys, matching today's behaviour, with no third key left implicit? [Clarity — FR-016]
- [ ] CHK018 Does each of the five columns carry its own content rule, including the "Exact file" mark and the compact download form? [Completeness — FR-017]
- [ ] CHK019 Is "never cut short" for Release expressed both as a wrapping rule and as a measurable check (`scrollWidth <= clientWidth`, no ellipsis), including an arbitrary unbroken token? [Measurability — FR-017, SC-003]
- [ ] CHK019a Is provider- and release-supplied text, row reasons and reset text specified as plain text that is never treated as markup? [Boundary — FR-017, FR-019]
- [ ] CHK020 Is the row-click toggle requirement paired with the checkbox label requirement, so an unlabelled checkbox cannot satisfy it, and is each action (row click, checkbox click, label click, Space) specified as toggling exactly once? [Consistency — FR-018, FR-030]
- [ ] CHK020a Do the stacked narrow rows keep their table and header associations and accessible checkbox names? [Completeness — FR-018, FR-030]
- [ ] CHK021 Are the ineligibility reasons specified with their exact placements — the out-of-quota reset reason on the row, and the read-only library reason as one line above the table with every tick disabled — and does the text distinguish that in-row reset reason from quota totals, and that read-only reason from a quota or provider summary? [Completeness — FR-019]

## Provider line, quota and states

- [ ] CHK022 Is the restriction on where quota and provider text may appear stated as an allow-list for quota **totals** and provider summaries (footer provider line, Details, spend line), with the required content named as not being a summary — the installed track labels `release name · provider`, the per-result Provider cell, the in-row out-of-quota reset reason, and the read-only reason line above the table — plus the explicit SC-004 prohibition on quota or provider text in the side panel and above the first result group? [Boundary — FR-007, FR-019, FR-021, SC-004]
- [ ] CHK023 Are the per-provider states enumerated (answered, failed with reason, off, out of quota) rather than described as "state"? [Completeness — FR-021]
- [ ] CHK024 Are all three group states — answering progress, no results, failed with Retry — specified with the surface that carries each? [Completeness — FR-020]
- [ ] CHK025 Is "where known" applied consistently to reset times and download counts, so an unknown value is not rendered as zero? [Clarity — FR-019, FR-021]

## Batch lifecycle

- [ ] CHK026 Is the display-order snapshot stated as taken at submission, so later selection changes cannot alter a running batch? [Clarity — FR-023]
- [ ] CHK027 Is serial processing stated together with the existing route, so a parallel implementation cannot pass? [Clarity — FR-023]
- [ ] CHK028 Are the per-row states enumerated, including the expired candidate, with the failure-isolation rule stated separately? [Completeness — FR-023]
- [ ] CHK029 Is "the track list reloads once" stated as an exact count after the whole batch settles, rather than "refreshes"? [Measurability — FR-024]
- [ ] CHK029a Is the one-running-batch claim specified as taken before any download work starts, with submit disabled while it runs? [Completeness — FR-023, FR-026]
- [ ] CHK030 Is the activation rule tied to popup display order, and to the first successful row, with captions showing? [Clarity — FR-024]
- [ ] CHK031 Are the two post-batch outcomes (all success, any failure or expiry) each specified with the popup state and the side-panel state? [Completeness — FR-025]
- [ ] CHK032 Is duplicate-submission prevention on reopen stated as a requirement, not only implied by "shows progress"? [Clarity — FR-026]
- [ ] CHK033 Is the button label rule stated for both the one-row and the n-row case, with the count text specified? [Clarity — FR-022]

## Accessibility and preserved behaviour

- [ ] CHK034 Is the keyboard-only flow enumerated step by step, with Escape named as the closing key? [Completeness — FR-030]
- [ ] CHK035 Are the three screen-reader announcements specified — every tick labelled, the button announcing the count, the popup announced as a dialog? [Completeness — FR-030]
- [ ] CHK036 Is each "must keep working" behaviour from DEV-552 / DEV-553 / DEV-501 / DEV-507 carried into the requirements rather than left only in the ticket? [Completeness — FR-028, FR-029, SC-009]
- [ ] CHK037 Is "downloads stay viewer-selected and are never automatic" stated as a standing constraint, separate from the batch mechanics? [Boundary — FR-027]

## Scope, evidence and boundary

- [ ] CHK038 Is the file envelope stated with the exact six production files, the new dialog file, the three test surfaces, the three rebound e2e specs named by the supplemental Q3 ruling and the new e2e file, with the e2e runner configuration excluded and an explicit instruction to return to Patron for anything outside it? [Boundary — FR-032]
- [ ] CHK039 Are the out-of-scope technical surfaces (API shape, generated artifacts, databases, dependencies, configuration, `Features:LocalPlay`, backend tests) enumerated rather than summarised? [Boundary — FR-031]
- [ ] CHK040 Is the receipt evidence specified per size and per screenshot, with the total count, the 1366×768 first-screen checks, the Release-cell check including an unbroken token, and the separate native-fullscreen-exit interaction receipt? [Measurability — SC-001–SC-007]
- [ ] CHK041 Is the automated e2e specified as a separate artifact from the Chromium receipts, with its own steps and observations? [Clarity — SC-008]
- [ ] CHK042 Are the gate-result semantics stated so a scope-empty result cannot be read as proof that the web changes were checked? [Clarity — spec Assumptions, `brief.md` Chromium receipts and gates]
- [ ] CHK043 Is Gate 1 stated as a precondition for production work rather than as a task inside the implementation? [Boundary — FR-033]
- [ ] CHK044 Are the assigned artifacts (Palette `design.md`, the numbered ADR, the `ui:` tag recording) named as owned elsewhere, so no reader expects this spec to produce them? [Boundary — spec Owner question, `brief.md` Q1–Q2]

## Notes

- This checklist tests the requirement text only. It does not verify implementation behaviour; that is the web suites, the e2e and the Chromium receipts.
- Items marked incomplete require `spec.md` (or the owning brief) updates before plan challenge, not Build changes.
