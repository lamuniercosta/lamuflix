# Specification Quality Checklist: SubDL language filtering (DEV-594)

**Purpose**: Validate specification completeness and quality before proceeding to planning
**Created**: 2026-12-08
**Feature**: [spec.md](../spec.md)

## Content Quality

- [x] No implementation details (languages, frameworks, APIs)
- [x] Focused on user value and business needs
- [x] Written for non-technical stakeholders
- [x] All mandatory sections completed

## Requirement Completeness

- [x] No [NEEDS CLARIFICATION] markers remain
- [x] Requirements are testable and unambiguous
- [x] Success criteria are measurable
- [x] Success criteria are technology-agnostic (no implementation details)
- [x] All acceptance scenarios are defined
- [x] Edge cases are identified
- [x] Scope is clearly bounded
- [x] Dependencies and assumptions identified

## Feature Readiness

- [x] All functional requirements have clear acceptance criteria
- [x] User scenarios cover primary flows
- [x] Feature meets measurable outcomes defined in Success Criteria
- [x] No implementation details leak into specification

## User-Visible Outcome

- [x] "What the User Will See" names each visible change by page or component, or says "Nothing visible" with a reason
- [x] Each visible change has a SMOKE-### check in user terms that can run against the Compose stack
- [x] What each visible change needs to show up in a plain `docker compose up` is listed (config, data, services)

## Evidence record (Q1 closed, Q2-47 ruled)

- [x] The five verified mappings, the case-insensitive request codes, the uppercase `subtitles[].language` response field with display-only `lang`, the unknown-code behaviour and confirmed `BR_PT` availability are recorded in `spec.md` from the owner live probe, not settled by inference
- [x] The 47 catalog entries with no verified SubDL mapping are recorded as sitting out under the Patron Q2 disposition, with provider support undetermined and no code entered
- [x] The three sanitized fixture inputs are staged under `specs/DEV-594/fixtures/subdl/` with provenance and SHA-256 values recorded in `spec.md`
- [x] FR-022 records the Brazilian Portuguese contingency as resolved by the verified `BR_PT` code, with the positive `pt-BR` acceptance examples standing

## Plan-challenge repair round (applied)

- [x] The terminal settlement is carried by the existing explicit per-registration outcome entry, with the computed whole-result outcome and the port record shape unchanged, and zero outbound SubDL HTTP is distinguished from internal dispatch bookkeeping
- [x] The mapped-empty case is specified as terminal for that SubDL registration, with the route-level request-budget proof against a working sibling provider and no claim from adapter tests alone
- [x] Ordinary empty results from other providers keep their existing fallback, the title-and-year prerequisite lookup is unchanged, and the unavailable, invalid and no-input precedence is preserved
- [x] The binder is preserved: the post-guard ranked and bound language invariant is verified rather than re-implemented
- [x] The About Time and Parasite captures stay separate, body filenames are storage labels with explicit matcher selection, and unstaged owner controls are labelled as evidence citations
- [x] The five exact request codes, the case-insensitive response decoding, first-page-only processing and the DEV-554 download credential rules are specified
- [x] The live receipt pairs scrubbed upstream responses with the route run, correlates rows, counts both runs with the same decoder, and reports unresolved and uncorrelated rows

## Notes

- The evidence-request checklist item is retired: the probe is received and recorded, and no §2.3 owner-decision checkbox remains on the draft spec PR.
- Gate 1 stays pending Keel's independent reread of the repaired head and the owner merge of the specs-only PR. The scrubbed live before/after delivery receipt remains owed to delivery.
- Items marked incomplete require spec updates before `/speckit-clarify` or `/speckit-plan`.
