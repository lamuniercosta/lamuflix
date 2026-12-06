# Implementation Plan: Outside-library Choices

**Branch**: `feature/588-spec` | **Date**: 2026-12-06 | **Spec**: [spec.md](spec.md)

**Input**: DEV-588 ticket summary, Scope and Technical Design, Acceptance Criteria, brief.md, CONCLUSIONS.md, ASSUMPTIONS.md, recon-DEV-588, and specs/PRODUCT.md.

## Summary

Add a local per-title choice to the existing Not in your library yet recommendation row. An accepted numbered ADR amending ADR-0049 is the first delivery change. After its Accepted receipt, update the Outside-library recommendation vocabulary in CONTEXT.md and make only the approved narrow PRODUCT.md §1 wording update. Confirm DEV-587 is merged before ranking-code changes. Persist one choice per TMDb movie ID with its available card snapshot and UTC time, expose the ticket-specified PUT/DELETE operations, and exclude chosen IDs before candidate evidence resolution. Then regenerate the C#-derived OpenAPI and TypeScript contract chain and add the three card actions with the approved single Undo notice and race behavior.

## Technical Context

**Language/Version**: C# on .NET 10; TypeScript with React 19 and Vite.

**Primary Dependencies**: Existing LamuFlix projects and current dependencies only; no new dependency is specified or authorized.

**Storage**: Existing Infrastructure persistence project and database, with one new choice table row per TMDb ID and its EF migration.

**Testing**: Existing API and recommendation tests, real-database integration tests, existing web component tests, and the specified Playwright e2e tests.

**Target Platform**: Existing LamuFlix API and web application, including the default Compose stack.

**Project Type**: Existing .NET API and web application.

**Performance Goals**: Chosen titles are removed before candidate-specific evidence work; each slot is filled by the existing row refetch when another eligible title exists.

**Constraints**: Local choice data only; only TMDb movie IDs are sent to TMDb under the amended policy. Use injected TimeProvider UTC. Preserve the ticket API shape and outcomes, existing project architecture, generated contract chain, and Features:LocalPlay boundary. Do not add choice seed weight in DEV-588.

**Scale/Scope**: One row per outside-library TMDb movie ID; three choice values; changes limited to the ticket’s listed files and approved PRODUCT.md/CONTEXT.md alignment.

## Constitution Check

- **Principle I (Architecture) and Principle II (Implementation Discipline):** use existing feature folders, project boundaries, and handler registration conventions; no new project, top-level folder, layer, or dependency. Gate: backend architecture and handler-registration checks.
- **Principle V (Validation):** per CONCLUSIONS.md Q7, ticket Wanted 4 and FR-008 require RFC 7807 400 ProblemDetails with `traceId` for ID ≤ 0 and unknown choice tokens. These are pre-dispatch checks before a valid typed command exists. Both routes reject zero and negative IDs; PUT rejects tokens outside the wire set before dispatch. Dispatched commands retain FluentValidation decorators and central `ValidationException` → 422 mapping. Gate: both-route ID-zero/negative tests, invalid PUT token and traceId tests, and dispatched validation mapping coverage.
- **Principle VII (Time):** use injected `TimeProvider` UTC for persisted recording timestamps; use deterministic fake client timers for the 10-second notice expiry and replacement reset. Gate: persistence timestamp and web client-timer tests.
- **Principle VIII (Terminology and Documentation):** T002 uses the established glossary format and `_Avoid_: rating, review, verdict`; use one closed-set Enumeration mapping for the exact stored values `liked`, `watched`, `not-interested` and wire values `liked`, `watched`, `notInterested`. Construct Enumeration values in a mutation-safe manner, following the supplied `EnrichmentFailureCategory` symbol example. Gate: glossary/ADR review and Verify OpenAPI drift check.
- **Principle IX (Testing):** migration, unique key, snapshot readback, and writes require real-infrastructure DB execution before dependent API work. Gate: real-database integration tests.
- The new table is the ticket’s explicitly named schema change. Choice persistence and filtering stay local. No LocalPlay, secret, or process execution work is in scope.
- Contract chain is C# DTO → generated `web/src/api/openapi.json` → generated `web/src/api/types.ts`; T019 owns all generated outputs. Verify the committed OpenAPI drift check and TypeScript generation check by purpose. T020 consumes generated types only.
- Applicable Phase 3 step 5 Size M delivery checks after Gate 1: Roslyn analyzers, cyclomatic complexity, JetBrains InspectCode, mutation for eligible changed production projects, property tests (including the idempotent-write invariant at the applicable refactor/property stage), vulnerable-package scan, `dotnet format --verify-no-changes`, full `dotnet test`, web gates, contract generation/drift checks, and required targeted real-database/API/provider and e2e evidence. Preserve each gate's harness verdict exactly (`PASSED`/pass, `FAILED`, `SKIPPED (scope-empty)`, `SKIP` opt-out, `N/A` mutation exclusion, or `Could not run`); scope-empty and opt-out statuses are never PASS. Keep mutation at Gauge's Phase 3 step 5 stage and do not run a separate architect/mutation stage. Thresholds remain those configured in `harness.yml`. This plan claims no gate has run.

## Research and Decisions

- The exact ticket text and acceptance criteria are included in recon-DEV-588. The frozen feature scope and delivery order are in brief.md.
- CONCLUSIONS.md records seven Patron rulings, including Q2 local persistence semantics and Q7 pre-dispatch validation. ASSUMPTIONS.md records approved notice placement and failure copy.
- The first delivery change is an amending ADR, using the next free ADR number assigned by the Conductor. No later delivery task starts before its Accepted receipt.
- After ADR acceptance, update CONTEXT.md and only the Not in your library yet wording in PRODUCT.md §1 together. For You and Related remain library-only.
- DEV-587 must be confirmed merged before shared ranking code is changed.
- Storage and real-database proof precede API/provider exclusion proof; those precede generated OpenAPI and TypeScript, which precede web consumers.
- Q2 requires available card metadata from the local persisted recommendation-contribution source; absent data yields nullable metadata, 204, and no provider work. A distinct choice replaces the same row atomically.
- T008 is persistence/store proof only: migration and unique ID; locally available snapshot readback; identical-repeat no-op preserving timestamp and snapshot after advancing injected UTC and varying available snapshot data; same-row distinct-choice replacement; nullable snapshot readback; concurrent first writes both succeeding; and a repeat racing replacement yielding a valid serialized outcome, one row, and no uniqueness failure. It has no HTTP assertions, loses its parallel marker, and executes after T007/T009 and before T013/T014. T016 owns HTTP 204 proof and consumes the passing T008 receipt.
- T009 uses a database-atomic insert/update or equivalent serialization with a true identical-write no-op. The handler/store resolves local snapshot metadata through the existing approved recommendation boundary and stores nullable fields if no local snapshot exists; no new port is introduced. The single closed Enumeration maps every wire value to its stored value and back; T010/T016/T019 prove all three exact wire-to-store/readback pairs and exact generated wire set.
- T013 owns the record/remove handlers and store dispatch path; the record handler/store performs local snapshot lookup and the no-snapshot nullable-field fallback through the existing approved recommendation boundary. T014 owns endpoint prechecks (including missing/null choice in a parsed object), wire-token mapping, and dispatch only. No new API transport, binding rules, or port is introduced.
- T015/T016 prove that a successful PUT with 204 is visible on the very next real-database row query and that its exact ID receives zero candidate-specific TMDb/OMDb calls in that query, while a same-collection sibling remains eligible and choices carry no seed weight.
- Web styling follows existing For You styles. No Palette handoff or new style system is in scope.

## Data and Behavior Design

### Outside-library choice

One row is keyed by TMDb movie ID. It stores one closed-set value (`liked`, `watched`, or `not-interested`), nullable title/year/poster snapshot, and UTC recording time. An identical repeated PUT is a no-op preserving snapshot and timestamp. A different valid choice atomically replaces the value and timestamp. Persistence reads available snapshot values from the local persisted recommendation-contribution source (CONCLUSIONS.md Q2); when it has no snapshot, nullable fields remain null. Keep exact wire representations (`liked`, `watched`, `notInterested`) distinct from stored representations (`liked`, `watched`, `not-interested`) under the existing closed-set Enumeration convention.

### Candidate selection

Read persisted choices into the recommendation snapshot and exclude each chosen TMDb ID before resolving candidate evidence. Exclusion applies only to that movie ID; same-collection siblings remain eligible. The choices add no seed weight in this ticket.

### API and web behavior

The API uses the ticket’s PUT and DELETE route and body shape, returning 204 for successful writes and idempotent delete. Per Q7, IDs ≤ 0 and unknown or missing/null choice tokens inside a parsed object are pre-dispatch checks returning RFC 7807 400 through shared ProblemDetails with `traceId`; dispatched FluentValidation decorator failures continue through the central `ValidationException` → 422 mapping. Both routes check zero and negative IDs; PUT checks the exact closed wire set. Existing host behavior for requests that cannot bind is unchanged. The endpoint performs prechecks, maps the wire value through the single Enumeration mapping, and dispatches. The handler/store obtains available snapshot metadata from the local persisted recommendation-contribution source; if absent, it persists nullable fields and returns 204 without provider work.

The card exposes the exact icon-and-label pairs “👍 Liked it”, “✓ Watched it”, and “✕ Not interested” as title-qualified accessible buttons. Correlate work by TMDb ID and per-click operation identity so same-named cards with different IDs stay isolated. Choice click removes the card immediately and starts the one 10-second notice directly below the section heading, including while the last card is removed and through refetch. Exact notice strings are `Hidden {Title} · Undo`, `Marked {Title} as liked · Undo`, and `Marked {Title} as watched · Undo`. PUT failure restores only its card, shows the save error independently of the notice, and clears the notice only if that failed operation owns it. Undo consumes its notice and restores the prior position immediately, waits for its PUT before DELETE, then refetches after DELETE success to drop the refill while retaining the restored card's old position by ID, even if results reorder. A PUT-success refetch cannot remove or move the restored card during Undo, including late completion after newer reconciliation. If the restored card is marked again while Undo is pending, serialize writes for that TMDb ID in user-action order: the older DELETE settles before sending the newer PUT; stale results cannot alter the newer card state or active notice. Writes for other IDs remain independent. A failed refetch after either committed write retains the last mutation-consistent state without duplicate restored/refill cards or a revived hidden card; existing row error and empty handling remain. DELETE failure re-hides the card. Use fake client timers for expiry and replacement reset; server UTC is storage-only.

## Project Structure

### Documentation (this feature)

```text
specs/DEV-588/
├── spec.md
├── plan.md
└── tasks.md
```

### Source Code (repository root)

```text
docs/adr/                                      # New numbered ADR amending ADR-0049
CONTEXT.md                                     # Vocabulary after ADR acceptance
specs/PRODUCT.md                               # Narrow §1 wording after ADR acceptance
src/LamuFlix.Infrastructure/Persistence/       # Choice mapping, store, migration, candidate source
src/LamuFlix.Core/Features/Recommendations/    # Record/remove slices and exact-ID exclusion
src/LamuFlix.Api/Endpoints/                    # Existing recommendation endpoints
web/src/features/for-you/                     # Existing row, API adapter, and styling
web/src/api/openapi.json                       # Generated OpenAPI
web/src/api/types.ts                           # Generated TypeScript contract types
tests/                                         # Existing backend test projects and fixtures
web/e2e/                                       # Existing outside-library e2e and new mark/Undo e2e
```

**Structure Decision**: Extend the existing Infrastructure persistence, Core recommendation feature, API endpoint, and For You web component. Keep tests in existing test projects/directories and regenerate the established C# DTO → OpenAPI → TypeScript chain.

## Delivery Sequence

1. **Phase B ADR-first prerequisite:** add the next-numbered ADR (number supplied by the Conductor) amending ADR-0049 and obtain its Accepted receipt. It must record the full ticket Wanted 1 scope: the three local choices hide that title; future policy allows Liked it and Watched it titles to seed from their own first-page TMDb recommendations fetched in the background, and reasons may name those marked titles as well as library seeds; DEV-589 owns this implementation; only movie IDs go to the provider while viewing history and taste remain local. Stop if it is not accepted; T002 onward is blocked until receipt.
2. Update CONTEXT.md and the narrowly approved PRODUCT.md §1 sentences together.
3. Verify DEV-587 is merged before modifying shared ranking code.
4. Implement choice storage, migration, and real-database proof.
5. Implement record/remove API behavior and exact-ID exclusion; prove API, provider-call absence, and sibling eligibility.
6. Regenerate OpenAPI from C# and TypeScript from OpenAPI.
7. Implement card controls, optimistic behavior, notice, Undo, and component coverage with existing styles.
8. Preserve the DEV-561/DEV-571 e2e behavior, add mark-and-Undo e2e, capture before/after home-library evidence, and run applicable Size M backend and web gates after Gate 1.

## Complexity Tracking

No constitution deviations are planned.
