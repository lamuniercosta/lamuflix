# Implementation Plan: Marked-title recommendations in outside-library discovery

**Branch**: `feature/589-spec` | **Date**: 2026-12-06 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/DEV-589/spec.md`

## Summary

Persist page-1 TMDb recommendations for eligible DEV-588 marked titles, safely consume choices on Undo or library enrichment, and combine marked-title and library contributions in the existing outside-library ranking path. Keep the existing row, response and ranking rules. The implementation sequence begins by confirming DEV-588 is merged, proves the ticket-owned schema with a real database, then builds the write/consumer/carry-over path, ranking and home-library acceptance proof.

## Technical Context

**Language/Version**: C# / .NET 10; existing React 19, TypeScript and Vite web client

**Primary Dependencies**: Existing solution dependencies and TMDb/RabbitMQ/EF Core integrations; no new dependency

**Storage**: Existing relational database and EF persistence; one ticket-owned marked-title recommendation table and migration, keyed by marked TMDb ID first and recommended TMDb ID; release year and poster path are nullable provider-optional metadata; normalize page results and keep the first occurrence per recommended ID. Undo and carry-over each explicitly delete recommendation rows in the same transaction as their corresponding choice cleanup. Determine the FK against the merged DEV-588 model at pickup and record it in `CONCLUSIONS.md` before implementation.

**Testing**: Existing xUnit unit and integration test projects, real database for migration/transaction behavior, fake TMDb handler for consumer cases, existing property tests for ranking invariants

**Target Platform**: Existing LamuFlix API-hosted background worker and home-library application

**Project Type**: .NET API with React web client; existing worker is hosted in `LamuFlix.Api`

**Performance Goals**: No new target specified; fetch remains asynchronous and outside the database replacement transaction

**Constraints**: No public API shape changes, added dependencies, new projects/layers, extra tables, or changes to Features:LocalPlay, secrets or Process.Start. Use existing outbox, consumer retry, TMDb request, enrichment save and ranking conventions. Choice recheck and cleanup must serialize for a marked title.

**Scale/Scope**: One page of TMDb recommendations per marked title; existing ranking limits and discovery population remain in force

## Constitution Check

- **I. Ports and Adapters with a Feature-Organised Core**: preserve existing Core/Infrastructure dependency direction, handler boundaries, and architecture; broker/consumer code transports and invokes existing decisions and does not own enrichment decisions. No new Core port or architectural layer.
- **II. Explicit Handlers and Decorators**: retain existing handler dispatch and registration conventions; no new mediator or dispatch mechanism.
- **IV. Enrichment Is an Explicit State Machine** and **Enrichment Reliability Rules**: verify at T002 the actual category classifier, bounded attempt cap, delay and terminal/dead-letter behavior, then match bounded category-driven retry and settlement. Terminal failure preserves the prior page and creates no Movie or marked-title settlement state. Do not add a retry pipeline or move state/retry decisions into broker code. T002 also records the existing relay/routing path, provider-supported transaction primitive and existing seam extension/payload wiring needed for atomic PUT. Stop for Patron if compatible retry behavior requires a new Core port/pipeline or the existing behavior is incompatible.
- **VI. Observability Across Processes**: preserve the existing API-to-RabbitMQ-to-consumer/provider trace conventions for the new message.
- **VIII. Ubiquitous Language in English**: update the existing outside-library seed glossary in root `CONTEXT.md`.
- **IX. Test Pyramid with Real Infrastructure**: use real database tests for migration and transactional persistence behavior; retain unit/property and fake-provider tests at their appropriate boundaries.
- **V. Validated Inputs, Consistent Error Responses** and **API and Contract Rules**: no route, DTO, status code, OpenAPI or TypeScript contract change.
- **VII. Configuration Isolation and Deterministic Time**: no configuration/secrets or process execution change; preserve configuration isolation.
- **Q4 and charter §2.3**: reuse existing dependencies and projects, with no new top-level folder or architectural layer. The single table is the ticket-owned schema. Any deletion or substantial rewrite of an unnamed tracked file returns to Patron; minimum unnamed-file wiring is limited to its mapped acceptance criteria.

## Project Structure

### Documentation (this feature)

```text
specs/DEV-589/
├── spec.md
├── plan.md
└── tasks.md
```

### Source Code (repository root)

```text
src/
├── LamuFlix.Core/
│   ├── Domain/Movie.cs
│   └── Features/Recommendations/OutsideLibraryRanking.cs
├── LamuFlix.Infrastructure/
│   ├── Adapters/TmdbMetadataProvider*.cs
│   ├── Persistence/              # marked-title model/DbContext mapping, candidate source, outbox integration, enrichment cleanup
│   │   └── Migrations/           # ticket-owned migration
│   └── RabbitMq/                 # thin consumer transport following existing conventions
└── LamuFlix.Api/                  # existing host: minimum DI/host registration only
tests/
├── LamuFlix.UnitTests/Features/Recommendations/
└── LamuFlix.IntegrationTests/
CONTEXT.md                        # existing root glossary
```

**Structure Decision**: Q4 permits the ticket-owned persistence and consumer work, DbContext mapping under Infrastructure, and minimum DI/host registration in the existing API host. No new project, folder or layer. Concrete unnamed file paths remain for Phase B: at pickup, after confirming DEV-588 merged, perform recon and read-only drift analysis against the implementation base and record the actual paths. Map every minimum unnamed-file wiring change to its acceptance criterion in `CONCLUSIONS.md`; if the required wiring exceeds that boundary or needs a missing relay, stop for recon and a Patron ruling.

## Delivery Order and Validation

1. **Pickup anchor**: Verify DEV-588 merged with its choice table, PUT/DELETE and ADR. Then perform Phase B recon and read-only drift analysis, re-anchoring choice persistence, outbox/consumer and ranking wiring points in the implementation base. Do not proceed against assumptions if it is not merged; if required wiring exceeds Q4 or a missing relay would need creation, return for recon and a Patron ruling.
2. **Durable storage first**: Add the ticket-owned marked-title record, EF mapping and migration. Run a real-database migration test that applies the migration and reads/writes recommendation rows before integrating writes.
3. **Joint durable write path**: Build PUT/outbox, consumer/replacement, Undo cleanup and carry-over as one phase before ranking. T002 records actual retry classifier, attempt cap, delay, terminal/dead-letter behavior, existing relay/routing, provider-supported transaction primitive and the minimal existing seam extension/payload wiring needed for atomic PUT. Eligible same-value PUT stages refresh; a stored page, if present, may contribute under the current choice and ranking rules until replacement commits. Not interested stages nothing and retains stored rows without ranking contribution. Fetch outside transaction; use the current choice row as shared coordination point. Race tests explicitly synchronize independent transactions after authoritative recheck and control both commit orders for Undo and carry-over: cleanup first means replacement no-op; replacement first means cleanup commit leaves no rows. Preserve rollback/retry. Stop for Patron if retry parity requires a new port/pipeline or behavior is incompatible.
4. **Ranking and glossary**: After the complete durable path, add marked contributions to the existing candidate snapshot and ranking path, preserving source-aware seed identity and current admission/exclusion behavior. Update the existing outside-library row definition and applicable seed wording in `CONTEXT.md`. Keep the next-load Undo acceptance assertion here, after ranking is available.
5. **Acceptance and gates**: After ranking, capture the home-library before/after proof first; then run or rerun applicable implementation verification on the final diff. Close against Q8: Gauge and Sentry, Ledger and Compass evidence tied to the same reviewed head; applicable Phase 3 and hosted checks; rebased-head receipts; every confirmed in-scope finding explicitly dispositioned; and the two-round cap.


## Complexity Tracking

No constitution violations or new abstractions are proposed.
