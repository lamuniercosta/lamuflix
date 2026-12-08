# Implementation Plan: Subtitle search: hash-exact stage first, then the existing broad fallback, exact hits listed first

**Branch**: `feature/595-spec` | **Date**: 2026-12-08 | **Spec**: `F:/Dev/LamuFlix.worktrees/feature-595-spec/specs/DEV-595/spec.md`

**Input**: Feature specification at `F:/Dev/LamuFlix.worktrees/feature-595-spec/specs/DEV-595/spec.md`, grounded in `brief.md` and `CONCLUSIONS.md` (Q1–Q7), the `DEV-595` and `recon-DEV-595` notes, `specs/PRODUCT.md`, and the owner evidence at `F:/Dev/lamuflix-player-rework/evidence-2026-12-08/EVIDENCE.md`.

## Summary

Split the subtitle search in `SearchSubtitlesQueryHandler` into two stages per language and provider. The exact stage issues one dedicated OpenSubtitles `moviehash` request when the provider declares the movie-hash capability and a video hash is available; the file-stem step is dropped by owner ruling. The broad stage — the existing supported IMDb id, then TMDb id, then title and year, stopping at its first language-valid result — runs after it whenever further calls remain permitted (after an exact hit, after a skipped exact stage, and after a non-blocking failure), and not at all once a quota/rate-limit failure or an expired shared deadline has already stopped calls for that provider. The two stages' rows are merged per provider and de-duplicated by provider and file id, keeping an explicit true `moviehash_match` flag from either stage. Ranking puts `hashMatch: true` first inside each language group and keeps the existing server tie-breaks inside each partition; the web ranking adds `hashMatch` as the leading key on both of its ranking paths and preserves server order on ties. Failures keep the accumulated language-valid rows, continue to the next permitted step after a non-blocking failure, stop on quota/rate limit or an expired shared deadline, propagate caller cancellation, and report exactly one classified provider outcome by the stated precedence. No new port input, no new DTO field, no generated-artifact change, no new badge.

## Technical Context

**Language/Version**: C# on .NET 10 for the backend (`src/LamuFlix.Core`, `src/LamuFlix.Infrastructure`); TypeScript with React and Vite for `web/`. No exact package versions are asserted here; `Directory.Packages.props` and `web/package.json` are the authorities.

**Primary Dependencies**: none added. The existing `SubtitleSearch` port, `SubtitleSearchInputKind`, `SubtitleSearchCapabilities`, `ISubtitleProvider`, `SubtitleCandidateBinder` and `SubtitleMatchScorer` are used as they are (`brief.md` Q2, Q5; `specs/PRODUCT.md` §5 item 1).

**Storage**: no schema, migration or persistence change.

**Testing**: the existing suites only — `tests/LamuFlix.UnitTests/Features/Subtitles/SearchSubtitlesQueryHandlerTests.cs`, `tests/LamuFlix.UnitTests/Features/Subtitles/SearchSubtitlesAggregationTests.cs`, `tests/LamuFlix.IntegrationTests/OpenSubtitlesSubtitleProviderTests.cs`, `tests/LamuFlix.IntegrationTests/SubDlSubtitleProviderTests.cs`, the existing subtitle route integration suite, and the existing web playback test suite. No second assertion or mocking library is introduced.

**SMOKE mapping**: SMOKE-001 is the user-visible exact-first ordering check. Patron approved one focused case in the existing `web/e2e` suite under Q5, run against the assembled app with controlled data (a usable video hash, marked and broad subtitle rows, one overlapping result), and mapped to its own web/e2e task (`CONCLUSIONS.md` "Phase 2 analyze — SMOKE-001 mapping"; `brief.md` Q5; `DEV-595` note lines 16–18). T020 remains the separate scrubbed before/after live receipt on the home cluster (original ticket copy Acceptance `recon-DEV-595:221–224`; `brief.md` Acceptance 4) and is never reported as the smoke case. The automated regressions stay in the existing handler, aggregation, route and web playback suites. No new `web/e2e` project, dependency or production file is introduced; only one focused case in the existing suite.

**Target Platform**: the existing API host and the existing React SPA; no new host, worker or surface.

**Performance Goals**: none stated by the ticket. The observed hash-plus-broad path fit the 15-second example `RequestTimeout` including the 2-second `MinimumRequestGap` (owner evidence; `CONCLUSIONS.md` Q2), so no timeout or gap value is raised.

**Constraints**: one hash request per language and provider at most; SubDL's request count does not go up; the whole-provider `RequestTimeout` and `MinimumRequestGap` keep applying; no API key in any URI; no new badge or API shape; production edits confined to the Q5 slice.

**Scale/Scope**: one handler, one web ranking function, one conditional adapter edit, focused fixtures and regressions in the existing suites, the Size M gates, and the before/after live receipt.

## Constitution Check

- **Principle I (ports and adapters, feature-organised core)**: no new port, no new capability member, no new project or folder, no new layer. `SubtitleSearchInputKind`, `SubtitleSearch`, `SubtitleSearchCapabilities` and `ISubtitleProvider.DeclaredCapabilities` are untouched (`brief.md` Q2, Q5), so `ArchitectureTests`' closed port enumeration is unchanged.
- **Principle II (explicit handlers and decorators)**: the change stays inside the existing `SearchSubtitlesQueryHandler`; no mediator, no new handler, no new decorator.
- **Principle V (validated inputs, consistent error responses)**: no route, request shape or status code changes; `SubtitleRequestRejectedException`, `SubtitleMovieNotFoundException` and `SubtitleProviderNotConfiguredException` behaviour is unchanged. Caller cancellation still propagates rather than being mapped to a provider timeout.
- **Principle VI (observability)**: the existing `SubtitleTelemetry` and `SubtitleDiagnostics` calls around the handler are preserved; no telemetry signal is added or removed by this plan.
- **Principle VII (configuration isolation, deterministic time)**: no options record, no secret, no `Features:LocalPlay`, no `Process.Start`. Time continues to come from the injected `TimeProvider` used by the existing registration timeout and request-gap code.
- **Principle VIII (ubiquitous language in English)**: no new domain term enters the code; `hashMatch` already exists. `CONTEXT.md` needs no edit. The repository vocabulary check runs as part of the web lint gate and its observed result is reported.
- **Principle IX (test pyramid with real infrastructure)**: the existing unit, integration and route suites are extended; provider behaviour that depends on real request shape and serialisation is exercised against WireMock-backed fakes derived from the owner's sanitized bodies, not against a mocked HTTP driver.
- **API and contract rules**: no endpoint, DTO field set or status code changes. `hashMatch` already flows C# DTO (`SearchSubtitlesResult.cs:24`) → OpenAPI (`web/src/api/openapi.json:3885,3917`) → generated TypeScript (`web/src/api/types.ts:466`), so `openapi.json` and `types.ts` are not touched and the web consumes the generated type.
- **Coding conventions (comments)**: the comment policy applies — no explanatory comments, only the three exemptions (AAA test headers, intentional empty-block justifications, narrowly scoped warning suppressions).
- **Documentation rules**: no architectural choice changes, so no ADR is drafted by this plan; the README is not touched.
- **Static-analysis and PR gates**: the Size M .NET gates — Roslyn analyzers, cyclomatic complexity, JetBrains InspectCode, property tests, vulnerable packages — and the web gates apply. `SearchSubtitlesQueryHandler.SearchInputsAsync` grows; the refactor complexity threshold applies at the refactor gate and no threshold is lowered.
- No constitution departure is identified in the brief or in Q1–Q7. No owner checkbox arose from the grill.

## Project Structure

### Documentation

```text
F:/Dev/LamuFlix.worktrees/feature-595-spec/specs/DEV-595/
├── spec.md
├── plan.md
├── tasks.md
├── brief.md
├── CONCLUSIONS.md
└── DRAFTING_RECEIPT.md
```

### Source Code (approved scope)

```text
src/LamuFlix.Core/Features/Subtitles/
└── SearchSubtitlesQueryHandler.cs        # two stages, merge and de-dupe, exact-first ranking, partial outcomes
src/LamuFlix.Infrastructure/Adapters/
└── OpenSubtitlesSubtitleProvider.cs      # conditional: dedicated hash request, language filter, explicit marker (line 188)
web/src/features/playback/
└── useSubtitleAcquisition.ts             # rankCandidates gains hashMatch as leading key on both call paths
```

Approved test files (existing suites, edited with focused fixtures and regressions):

```text
tests/LamuFlix.UnitTests/Features/Subtitles/SearchSubtitlesQueryHandlerTests.cs
tests/LamuFlix.UnitTests/Features/Subtitles/SearchSubtitlesAggregationTests.cs
tests/LamuFlix.IntegrationTests/OpenSubtitlesSubtitleProviderTests.cs
tests/LamuFlix.IntegrationTests/SubDlSubtitleProviderTests.cs
tests/LamuFlix.IntegrationTests/SubtitleSearchDownloadEndpointTests.cs  # existing route suite
web/src/features/playback/*.test.tsx                          # existing web playback suites
web/e2e/*.e2e.ts                                              # existing suite; one focused SMOKE-001 case only
```

Contract and read-only surfaces (read, never edited):

```text
src/LamuFlix.Core/Ports/SubtitleSearch.cs                     # input kinds and capabilities, unchanged
src/LamuFlix.Core/Ports/SubtitleCandidate.cs                  # ExplicitHashMatch, unchanged
src/LamuFlix.Core/Features/Subtitles/SearchSubtitlesResult.cs # HashMatch at line 24, unchanged
src/LamuFlix.Infrastructure/Adapters/SubDlSubtitleProvider.cs # broad only, unchanged
web/src/api/openapi.json                                      # generated, unchanged
web/src/api/types.ts                                          # generated, unchanged
```

**Structure Decision**: extend the existing handler pipeline in place. Today `SearchInputsAsync` (line 429) builds one flat input list in `BuildInputs` (line 465) — hash, IMDb, TMDb, title — and returns at the first input that yields candidates, so a hash hit ends the search and no broad request is made. `Rank` (line 616) and `CompareRanked` (line 666) already order by match score, downloads, provider index and release name, and already emit `HashMatch` from `ExplicitHashMatch == true`. The change splits that single sequence into an exact stage and a broad stage, accumulates across both, de-duplicates by provider and file id, and adds `hashMatch` as the leading ranking key. No new type, port, layer or file is required.

## Implementation Sequence

Each slice is red–green by behaviour: a slice's failing regression is recorded red before the implementation that turns it green, and no implementation starts before its regression exists. Two regressions span slices and follow the schedule stated in `tasks.md`: the Group F failure-case assertions (T006) are recorded red before step 3, stay red through steps 3 and 4, and are turned green only by step 5 (T013), which owns the failure continuation and the quota and deadline behaviour; the route contract regression (T014) records its Part 1 red observation against the pre-change handler before steps 3 and 4 edit the handler, and its Part 2 green observation after step 5 and before step 6 starts. Nothing starts before Gate 1.

1. **Pickup verification and baseline.** Re-verify DEV-594 language behaviour and DEV-593 ranking integration against main. If either is absent, stop as `needs recon` and do not rebuild it here (`brief.md` Q6). Capture the current-main live run for the release-named library movie, with the same movie and language inputs that the delivery run will use.
2. **Fixtures from the owner evidence.** Derive sanitized WireMock bodies: OpenSubtitles hash-only hits carrying explicit `moviehash_match`, a larger OpenSubtitles broad response that shares one file id with the hash body, and a SubDL broad-only body. Record no credential in any fixture.
3. **Handler stage split.** Replace the single flat sequence with an exact stage (one dedicated hash request when the capability and a hash exist) and a broad stage that runs after it — after an exact hit and after the exact stage was skipped — stopping at the first language-valid broad result or at input exhaustion. This step is limited to normal-stage behaviour and preserves the existing safeguards: the whole-provider timeout, the request gap and independent provider settlement. The failure continuation and the quota and deadline stop behaviour belong to step 5, not here. T006 Group F is recorded red before this step and stays red through it and step 4, and T014 Part 1's red observation is recorded against the pre-change handler before this step edits the handler.
4. **Merge and ordering.** Accumulate both stages' rows per provider, de-duplicate by provider and file id keeping an explicit true flag from either stage, and rank `hashMatch: true` first inside each language group while keeping the existing tie-breaks inside each partition.
5. **Partial outcomes.** This step owns the failure continuation and the quota and deadline behaviour: keep accumulated language-valid rows after a failure, continue after a non-blocking failure while calls remain permitted, stop on quota/rate limit or an expired shared deadline with no call issued after a stop condition, propagate caller cancellation, treat a wrong-language-only response as empty for that step, report one classified outcome by precedence, and settle Empty when no broad step yields a language-valid row and no classified failure occurred. This step turns T006 Group F green, and T014 Part 2 is rerun after it and recorded green before step 6 starts.
6. **Route contract, then web.** Starts only after T014 Part 2's green observation is recorded. Assert the serialized `hashMatch`, exact-first ordering per language group, stable server tie-breaks, duplicate removal and partial provider diagnostics in the fake-backed route response. Then add `hashMatch` as the leading key in `rankCandidates` for both call paths (lines 343 and 605) and prove it with the existing web playback suite.
7. **Gates, receipt and review bar.** Run the applicable Size M .NET and web gates, collect the after-run on the home cluster, and apply the Q7 closing bar with at most two remediation rounds of up to two fix commits each.

## Verification

- Backend gates, exactly the constitution and task-pipeline gate list: `scripts/run-roslyn-analyzers.ps1` (exit 0), `scripts/run-cyclomatic-complexity.ps1` (exit 0), `scripts/run-jetbrains-inspectcode.ps1` with no arguments (exit 0; exit 2 scope-empty SKIPPED is non-blocking), `scripts/run-mutation.ps1` (M tier, whenever the diff changes production C# under `src/`), `scripts/run-property-tests.ps1` (exit 0; exit 2 "no tests tagged" accepted only when the task note records `propertyTests: opt-out — <reason>`), `scripts/run-vulnerable-packages.ps1` (exit 0), `dotnet format --verify-no-changes` (exit 0), and `dotnet test` (exit 0). Record each command and its exit code; record a scope-empty exit with the pipeline's skip vocabulary and never as a pass; report a gate that could not run as `Could not run`.
- Web gates: `scripts/run-web-gates.ps1` (exit 0 when `/web` changed, exit 2 = SKIPPED otherwise), which runs ESLint, TypeScript type checking, Vitest and the Vite build. Its observed subcheck results — including the vocabulary and API checks — are reported as observed.
- Named handler and aggregation coverage: the dedicated hash request; hash plus language; absence of keys in URIs; no usable hash or capability; no stem request; broad requests after an exact hit; fallback past empty and wrong-language-only rows; termination after the first valid broad step; dedupe by provider and file id with true retained; independent provider settlement; retained rows and status precedence after failures; bounded requests; caller cancellation.
- Route coverage: serialized `hashMatch`, exact-first ordering within each language group, stable server tie-breaks, duplicate removal, and partial provider diagnostics in the fake-backed response.
- Web coverage: exact-first ordering with the current tie-breaks on both ranking paths, using generated types.
- E2E coverage: the one focused SMOKE-001 case in the existing `web/e2e` suite, run against the assembled app with controlled data (usable hash, marked and broad rows, one overlapping result).
- No-further-call regression: after a quota or rate-limit failure or an expired shared deadline, no further request is issued for that provider and the accumulated rows are returned.
- Regressions: DEV-594 language rules, DEV-552 grouping, provider line and quota line, DEV-553 labels and download provenance, DEV-501 write guard and uninterrupted video, DEV-593 side panel and Find popup, and viewer-selected downloads.
- Live receipt: sanitized per-provider request counts, the first three results in each relevant language group, and whether the top release matches the video file's release, for both the before and the after run on the same movie and language inputs. Keep the raw receipts outside tracked source and link them from the delivery PR body.
- Two existing expectations change meaning and must be revised deliberately rather than deleted: `SearchSubtitlesAggregationTests.CapabilityPriority_AdvancesOnlyAfterASuccessfulEmptySearch` and `FailureAndTimeout_StopTheProviderWithoutFurtherFallback` describe the single-sequence behaviour that the two-stage design replaces.

## Complexity Tracking

No constitution violations and no justified complexity exceptions.
