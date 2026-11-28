# Status / API / UX Requirements Checklist: DEV-560

**Purpose**: Unit tests for English — validate clarity, completeness, and consistency of Status-page, reason-code, and health-pin requirements before Gate 1
**Created**: 2026-11-28
**Feature**: [spec.md](../spec.md), [plan.md](../plan.md), [tasks.md](../tasks.md)

**Depth**: Standard  
**Audience**: Spec PR reviewer (Gate 1)  
**Focus**: Status API contracts, cheap/live split, reason codes, UI sort/copy, health non-regression, secret/quota safety

## Requirement Completeness

- [ ] CHK001 Are all twelve Wanted-2 checks named as required Status entries with owner-facing summary and fix? [Completeness, Spec §Scope / FR-008]
- [ ] CHK002 Are both status routes and their always-200 success rule documented? [Completeness, Spec §FR-001–FR-002]
- [ ] CHK003 Are LocalPlay and library-root reason codes documented with HTTP status and `reason` values? [Completeness, Spec §FR-014–FR-015]
- [ ] CHK004 Are DEV-547/DEV-548 field inclusion rules and the no-placeholder rule stated for Phase B pickup? [Completeness, Spec §Scope]
- [ ] CHK005 Are `/health/live` and `/health/ready` non-change requirements and the ready name pin listed? [Completeness, Spec §FR-009]

## Requirement Clarity

- [ ] CHK006 Is "cheap" vs "live" defined so a reader can tell which outside calls are forbidden on page load? [Clarity, Spec §Domain vocabulary / FR-005]
- [ ] CHK007 Is the no-metered-quota rule explicit for OMDb title lookup and OpenSubtitles download on live status? [Clarity, Spec §FR-006]
- [ ] CHK008 Is the 5 s per-check live timeout and failing-on-timeout behaviour quantified? [Clarity, Spec §FR-007]
- [ ] CHK009 Is ffmpeg Process.Start confined to a fixed config path, fixed `-version` argument, and Enabled=false → off with zero process starts? [Clarity, Spec §FR-013]
- [ ] CHK010 Is subtitle live behaviour explicit when no account/info endpoint exists (last-result only)? [Clarity, Spec §FR-006, research R3]

## Requirement Consistency

- [ ] CHK011 Do status DTO fields in Spec, data-model, and contracts match without extras or omissions? [Consistency, Spec §FR-003 / data-model / contracts]
- [ ] CHK012 Do UI sort and button label requirements match ASSUMPTIONS Q11 and Spec FR-016? [Consistency, Spec §FR-016 / ASSUMPTIONS]
- [ ] CHK013 Do LocalPlay UI copy rules keep the existing disabled text while defining a distinct not-local text and reasonless fallback? [Consistency, Spec §Assumptions / FR-017]
- [ ] CHK014 Does the plan’s authorized file envelope match Spec Scope and brief Files touched without unauthorized rewrites? [Consistency, plan.md / brief §5.2]

## Acceptance Criteria Quality

- [ ] CHK015 Can each closing-bar item (bars 1–10) be traced to at least one SC or FR? [Measurability, Spec §Success Criteria / brief §1]
- [ ] CHK016 Are secret-leak and no-outbound requirements objectively testable (sentinel / WireMock or failing handler)? [Measurability, Spec §SC-002–SC-003]
- [ ] CHK017 Are SMOKE-001–SMOKE-004 written as Given/When/Then on the screen for Compose verification? [Acceptance Criteria, Spec §Smoke Test]

## Scenario / Edge Coverage

- [ ] CHK018 Are requirements defined for a throwing check that must not fail the whole status response? [Coverage, Spec §Edge Cases]
- [ ] CHK019 Are requirements defined for empty subtitle last-result ("no result recorded yet" + config-based state)? [Coverage, Spec §FR-012]
- [ ] CHK020 Are library readable/writable (subtitle-saving-on) and cleanup-in-finally requirements present? [Coverage, Spec §FR-010]
- [ ] CHK021 Are consumer-off → `off` with flag-key fix requirements present? [Coverage, Spec §FR-011]
- [ ] CHK022 Is out-of-scope (settings edits, alerts, OTel/Prometheus, sign-in, schema, new deps/layers) explicitly bounded? [Coverage, Spec §Scope]

## Dependencies & Assumptions

- [ ] CHK023 Are recon-resolved planning facts (subtitle persistence, process runner, OpenSubtitles endpoints, MapApiEndpoints) recorded as facts rather than new decisions? [Assumption, research.md / Spec Clarifications]
- [ ] CHK024 Is ADR authorship (Keel) and number assignment (Bernstein) explicit so Quill does not invent an ADR id? [Dependency, Spec §FR-020 / plan Approach]
- [ ] CHK025 Is the home-cluster screenshot required as PR-time evidence and not as a CI gate? [Assumption, Spec §FR-019 / Q12]

## Ambiguities & Conflicts

- [ ] CHK026 Does any FR conflict with the frozen rule that `/health/*` registrations and tags stay untouched? [Conflict, Spec §FR-009 / Frozen scope]
- [ ] CHK027 Is "metadata pipeline result not split per provider" clear enough to prevent inventing per-OMDb/TMDb last-result fields without data? [Ambiguity, Spec §FR-012 / Q4]
- [ ] CHK028 Are placeholder DTO fields for unmerged DEV-547/548 explicitly forbidden? [Ambiguity, Spec §Scope / research R6]

## Notes

- Checklist tests requirements writing quality for Gate 1; it does not verify runtime behaviour.
- Interactive checklist questions skipped: Conductor asked for all Spec Kit steps in one ask; defaults Depth=Standard, Audience=Reviewer, Focus=top risk clusters (API/UX/safety).
