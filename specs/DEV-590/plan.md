# Implementation Plan: Not in your library yet batches and Show different picks

**Branch**: `feature/590-spec` | **Date**: 2026-12-06 | **Spec**: `[historical-development-root]/LamuFlix.worktrees/feature-590-spec/specs/DEV-590/spec.md`

**Input**: Feature specification at `[historical-development-root]/LamuFlix.worktrees/feature-590-spec/specs/DEV-590/spec.md`, grounded in `[historical-development-root]/LamuFlix.worktrees/feature-590-spec/specs/DEV-590/brief.md` and the `recon-DEV-590` note. Resolved private planning mirrors: `C:/Users/lamun/AppData/Local/LamuFlix/artifacts/LamuFlix/DEV-590/plan.md` and `.../tasks.md`.

## Summary

Partition the deterministic outside-library ranking into batches of up to 20 while preserving exact batch-1 order, cards, and legacy evidence priority. Use one forward ranking traversal and one request budget. Retain the ranked prefix skipped solely because its collection is represented in batch 1, then process that prefix before the suffix for later placement without re-evaluating failed candidates. Continue cached/local evaluation when outbound allowance is exhausted. Allocate batch workspace only for realized placements and collection membership per realized batch; retained prefix storage is bounded by input ranking, never by raw requested N. Return a nonempty requested batch even when short, or retained batch 1 if requested batch remains empty. Keep both DEV-571 quota limits and the existing atomic shared allowance gate.

Carry requested batch and a Core served-batch result through query, handler, candidate source and endpoint. Validate the raw optional query before all short-circuits, preserve decorator 422 semantics, map Core result to an API DTO, prove runtime JSON, then regenerate OpenAPI and TypeScript. Add page-local navigation from generated types, update approved fixtures/mocks and affected tests, and preserve both existing row e2e assertions while adding exhaustible navigation coverage. Implementation waits for owner Gate 1 and the DEV-589 delivery merge.

## Technical Context

**Language/Version**: C# on .NET 10; TypeScript with React 19 and Vite.

**Primary Dependencies**: Existing LamuFlix dependencies and React Query; no new dependency.

**Storage**: No persisted batch state or schema change. Batch selection and page navigation are request/page state.

**Testing**: Existing xUnit, FluentValidation, integration, property, web and Playwright e2e suites identified in recon-DEV-590. Contract generation is C# DTO → OpenAPI → generated TypeScript. Refresh the exact existing Verify baseline through `OpenApiContractTests.DriftMatchesCommittedBaseline` and its normal `LAMUFLIX_REGENERATE_OPENAPI=true` workflow.

**Target Platform**: Existing .NET Web API and web application.

**Project Type**: Multi-project web application with vertical-slice .NET backend and React frontend.

**Performance Goals**: Preserve batch-1 output and evidence priority; do one ranking traversal and one budget pass. Batch workspace is bounded by realized placements; retained-prefix storage is bounded by input ranking. Neither workspace nor work scales with raw N. The deep-request regression uses fixed-small-pool `int.MaxValue`, observable bounded allocation/workspace, and counters for evidence passes, budget charges and candidate resolution to detect re-traversal or re-resolution.

**Constraints**: Keep DEV-571 per-request and shared daily OMDb allowances unchanged, including the existing atomic shared allowance gate. A cold later batch may be short. Preserve cached/local evaluation after outbound exhaustion. Validate invalid input before empty or disabled/missing-key returns. Use normal FluentValidation for positive Core query invariant, retaining decorator 422. Reuse architecture, dependencies, schema and playback boundaries. No randomness or persisted batch preference.

**Scale/Scope**: Up to 20 admitted titles per batch. The traversal processes batch-1 candidates under legacy evidence priority, retains only candidates skipped solely for a represented batch-1 collection, and then places that retained prefix before the suffix in later batches. Failed/inadmissible candidates are never re-evaluated. The requested nonempty batch is served even when short; when it remains empty, return retained batch 1.

## Constitution Check

- **Principles I and II (architecture and query handling):** retain the feature-organized Core, ports/adapters and explicit handler/decorator path; extend the existing query and admission flow without a new layer.
- **Principle V (request/error handling):** parse raw optional `batch` using adjacent invariant integer conventions. Malformed, repeated, blank, nonpositive and overflow values use the existing `BadHttpRequestException` → 400 RFC 7807 `ProblemDetails` path with `traceId`, before any short-circuit. Normal FluentValidation validates the positive Core query invariant and decorator failures remain 422. No exception text is exposed. Declare 200 API DTO and 400 ProblemDetails metadata.
- **Principle VII (configuration and quota):** preserve both DEV-571 limits and existing atomic shared allowance; no magic configuration, quota adjustment or secret changes.
- **Principles VIII and IX (vocabulary and test strategy):** use established recommendation vocabulary and xUnit/FsCheck/WebApplicationFactory/Testcontainers layers; prove parity, invariants, admission budget, actual JSON/error behavior and navigation.
- **API and Contract Rules:** ticket approves public API shape. Keep a distinct Core result and map it to an endpoint-local transport DTO in `RecommendationEndpoints.cs`; flow C# DTO → OpenAPI → generated TypeScript. Web consumes generated types only.
- No constitution departure or unresolved structural decision is identified in the brief or challenge dispositions.

## Project Structure

### Documentation

```text
[historical-development-root]/LamuFlix.worktrees/feature-590-spec/specs/DEV-590/spec.md
[historical-development-root]/LamuFlix.worktrees/feature-590-spec/specs/DEV-590/plan.md
[historical-development-root]/LamuFlix.worktrees/feature-590-spec/specs/DEV-590/tasks.md
[historical-development-root]/LamuFlix.worktrees/feature-590-spec/specs/DEV-590/brief.md
C:/Users/lamun/AppData/Local/LamuFlix/artifacts/LamuFlix/DEV-590/plan.md
C:/Users/lamun/AppData/Local/LamuFlix/artifacts/LamuFlix/DEV-590/tasks.md
```

### Source Code and approved supporting files

```text
src/LamuFlix.Core/Features/Recommendations/
├── OutsideLibraryCollectionSelection.cs
├── GetOutsideLibraryRecommendationsQuery.cs
└── GetOutsideLibraryRecommendationsQueryHandler.cs
src/LamuFlix.Infrastructure/Persistence/EfRecommendationCandidateSource.cs
src/LamuFlix.Api/Endpoints/RecommendationEndpoints.cs
src/LamuFlix.Api/HandlerRegistration.cs                 # generic result wiring only
web/src/features/for-you/
├── OutsideLibrarySection.tsx
└── outsideLibraryApi.ts
web/src/api/
├── openapi.json
└── types.ts                                            # generated only
web/src/mocks/fixtures.ts
web/src/mocks/handlers.ts
web/e2e/zz-dev561-outside-library.e2e.ts
web/e2e/zz-dev571-outside-library.e2e.ts
```

Focused tests are assigned explicitly in `tasks.md`, including existing endpoint handler substitutes, named current mock/page tests, both row e2e consumers, and the existing Verify snapshot. Do not edit `web/e2e/run.mjs`; recon does not establish API response coupling there. Any other outside-envelope caller requires a cited ruling before edits.

**Structure Decision**: Extend the existing recommendation feature slice and For You page in place. No architectural layer, project, schema, dependency or top-level folder is needed.

## Implementation Sequence

1. After owner Gate 1 and DEV-589 delivery merge, establish the post-merge batch-1 fixture. Partition in one forward traversal and one request budget. First preserve legacy batch-1 evidence priority, even for deep and wrap requests. Retain in rank order only the prefix skipped solely because its TMDb collection is represented in batch 1; after batch 1 is settled, process that prefix before the suffix for later placement. Never re-evaluate failed/inadmissible candidates. Continue cached/local evaluation on outbound exhaustion. Stop once requested N has 20 admitted titles, or when ranking/evaluable evidence is exhausted; exhausting outbound allowance alone does not stop cached/local evaluation. Keep both quota limits and atomic shared gate. Use per-realized-batch collection membership, allocate workspace only for realized placements, and retain prefix storage bounded by ranking input. Serve requested nonempty N, even short, else retained batch 1.
2. Add a cold-budget collision parity regression and fixed-small-pool `int.MaxValue` wrap regression. Observe bounded allocation/workspace and assert evidence-pass, budget and resolution counters so another traversal or re-resolution fails. T004–T005/T008 carry these obligations.
3. Add positive Core query validation with normal FluentValidation and focused coverage. Carry requested and served batch in the Core query/result through handler and generic registration at `src/LamuFlix.Api/HandlerRegistration.cs:82`, and pass requested batch into the source.
4. At the endpoint, parse raw optional `batch` using adjacent invariant integer conventions. Reject malformed, repeated, blank, nonpositive and overflow values through existing `BadHttpRequestException` mapping before any empty, disabled or missing-key shortcut. Keep decorator 422 semantics. Map Core result to an endpoint-local API DTO. Declare 200 DTO and 400 ProblemDetails metadata. Assert actual JSON, `traceId`, no exception text and normal/disabled/missing-key states. Include empty, whitespace, fractional, overflow, repeated-parameter and the adjacent convention for encoded sign/whitespace padding.
5. Refresh `web/src/api/openapi.json` and exactly `tests/LamuFlix.IntegrationTests/Snapshots/OpenApiContractTests.DriftMatchesCommittedBaseline.verified.json` through the existing Verify refresh workflow around `OpenApiContractTests.DriftMatchesCommittedBaseline`; review the generated schema and refreshed baseline. Only then regenerate `web/src/api/types.ts` and review its diff and affected consumers. Never hand-edit generated outputs.
6. Update web request/cache typing and both `web/src/mocks/fixtures.ts` and `web/src/mocks/handlers.ts`, plus affected named current page/mock tests, honoring generated contract ownership. Keep cards and indicator committed from one served response. Cover current-batch choice refetch, duplicate-pending advance suppression, no extra wrap request, failure retry, single-batch proof, pre-populated batch-1 cache overwrite on wrap, and controlled overlap where a late refetch of the previously viewed batch cannot replace the new view (including shared cache-key wrap).
7. Update both DEV-561 and DEV-571 e2e fetch helpers and route mock envelopes. Preserve and run both existing row assertions. Make the navigation fixture exhaustible to prove differing titles, wrap, hidden indicator and next request for batch 2. Keep separate For You regression in T018. Gather home-library batches 1–3 evidence for delivery.
8. Run the brief's size-M closing bar on the delivery head: required local gates and distinct exit-2 verdicts, hosted checks and repository mergeability, plus Sentry/Ledger/Compass findings closure through Low within two rounds and at most two fix commits per round.

## Complexity Tracking

No constitution violations or justified complexity exceptions.
