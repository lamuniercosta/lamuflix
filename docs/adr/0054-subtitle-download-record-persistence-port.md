---
status: accepted
---

# Subtitle download record persistence port

**Ticket** DEV-553

**Acceptance** Delivered atomically with the Core port, its EF adapter and the governance updates in the Build PR.

## Context

DEV-553 records provider and release provenance for downloaded subtitles while keeping file discovery authoritative for which tracks are available. Q6 assigns metadata persistence to a dedicated Core port so the subtitle handlers can use the existing Infrastructure persistence layer and the sidecar store can focus on publishing bytes. [Grill conclusions, Q6](../../specs/DEV-553/CONCLUSIONS.md#q6--persistence-port-and-governance)

## Decision

Introduce one port, `LamuFlix.Core.Ports.ISubtitleDownloadRecordStore`, under `src/LamuFlix.Core/Ports/`. It supports an upsert after successful file publication and a batch read scoped to one movie. Implement one EF adapter under `src/LamuFlix.Infrastructure/Persistence/` and bind it in `PersistenceServiceCollectionExtensions.cs`. The adapter owns the PostgreSQL persistence model, with an EF entity, configuration, migration and snapshot for the ticket-owned table. This ADR fixes the Core port name. Build names the table and EF types using the existing Persistence conventions. [Brief, Q6](../../specs/DEV-553/brief.md) · [Plan, Constitution Check](../../specs/DEV-553/plan.md#constitution-check)

Key each record by movie identity and the exact published path relative to the movie folder. Use the existing discovery filename representation as the canonical relative key for the stored row, list join and existing track token input. Map publication separators to the discovery convention while preserving path segments, casing and Unicode. The unique key distinguishes adjacent `Film-en.srt` from `Subs\Film-en.srt`. Persist the canonical DEV-551 provider ID, release name, candidate language, hash-match evidence, nullable match percent and download UTC from the injected `TimeProvider`. Atomically replace the record if a successful publication reuses the same key. A successful publication with an unknown score still writes a row with null match percent. The list handler discovers eligible files first, then joins the batch result by the canonical key. Discovery supplies the track language for ranking and the wire. The recorded candidate language is provenance. Missing files are excluded even when their records remain. [Grill conclusions, Q7](../../specs/DEV-553/CONCLUSIONS.md#q7--publication-when-a-path-is-reused) · [Plan, Build order](../../specs/DEV-553/plan.md#approach)

File publication and metadata persistence have separate outcomes. On a failed, cancelled or ambiguous upsert, keep the published file, return the existing successful download response with the filename-derived label and null provenance, and log at Error with the movie ID and relative path. A later list reflects the last committed row for that path if one exists. After path reuse, a replacement write that fails to commit can leave the previous record visible. A manual replacement at the same path can also retain the prior metadata until a successful download records new provenance. [Brief, Q2, Q7 and Q9](../../specs/DEV-553/brief.md)

## Governance and verification

This ADR is accepted with the DEV-553 Build delivery. The Core port, its EF adapter, this ADR status, the Principle I MINOR amendment and the matching `PortWhitelistPattern` entry ship atomically; `LamuFlix.ArchitectureTests` must pass. Review `.specify/templates/*` for amendment follow-up before the Build PR merges, as required by constitution governance. The Spec Kit PR contained only the ticket's `specs/DEV-553/` artifacts and excluded this file. This follows Principle I's amendment process and ordinary owner Gate 1. [Constitution](../../.specify/memory/constitution.md) · [Plan, Constitution Check](../../specs/DEV-553/plan.md#constitution-check) · [Tasks, T000–T004](../../specs/DEV-553/tasks.md)

The ADR number claim was checked at pickup against `docs/adr/` and again at Build pickup; no collision was found. Constitution version and last-amended values and the current whitelist were revalidated before the amendment. T002 adds real PostgreSQL coverage for the composite key, adjacent and `Subs\` path separation, atomic same-key replacement and round trips. Concurrent same-key writes from separate contexts both complete and leave one complete row from one writer. T003 makes the T002 persistence tests pass. T004 verifies registration and migration through the existing persistence startup path before handler wiring. The later T012 endpoint proof checks that a Subs download and list return the same ID and provenance. [Tasks, T001–T004](../../specs/DEV-553/tasks.md)
