# Implementation Plan: Subtitle search: hash-exact stage first, then the existing broad fallback, exact hits listed first

**Branch**: `feature/595-spec` | **Date**: 2026-12-08 | **Spec**: `F:/Dev/LamuFlix.worktrees/feature-595-spec/specs/DEV-595/spec.md`

**Input**: Feature specification at `F:/Dev/LamuFlix.worktrees/feature-595-spec/specs/DEV-595/spec.md`, grounded in `brief.md` and `CONCLUSIONS.md` (Q1–Q7), the `DEV-595` and `recon-DEV-595` notes, `specs/PRODUCT.md`, and the owner evidence at `F:/Dev/lamuflix-player-rework/evidence-2026-12-08/EVIDENCE.md`.

## Summary

Split the subtitle search in `SearchSubtitlesQueryHandler` into two stages per language and provider. The exact stage issues one dedicated OpenSubtitles `moviehash` request when the provider declares the movie-hash capability and a video hash is available; the file-stem step is dropped by owner ruling. The broad stage — the existing supported IMDb id, then TMDb id, then title and year, stopping at its first language-valid result — runs after it whenever further calls remain permitted (after an exact hit, after a skipped exact stage, and after a non-blocking failure), and not at all once a quota/rate-limit failure or an expired shared deadline has already stopped calls for that provider. The two stages' rows are merged per provider and de-duplicated by provider and file id, keeping an explicit true `moviehash_match` flag from either stage. Ranking puts `hashMatch: true` first inside each language group and keeps the existing server tie-breaks inside each partition; the web ranking adds `hashMatch` as the leading key on both of its ranking paths and preserves server order on ties. Failures keep the accumulated language-valid rows, continue to the next permitted step after a non-blocking failure, stop on quota/rate limit or an expired shared deadline, propagate caller cancellation, and report exactly one classified provider outcome by the stated precedence — on both caller paths, including the non-streaming single-registration path, where zero retained rows keep the existing legacy exception and attached outcome for the classified failure selected under Q4 precedence, while an ordinary zero-result search with no classified failure settles Empty. DEV-594 language validity is enforced per step, before accumulation and before any step may stop the broad stage. The existing `MatchesMovieHash` score fallback stays for scoring only; the explicit marker alone governs the exact-first partition. For a shared provider and file id, the first language-valid row in stage order supplies display and score inputs. No new port input, no new DTO field, no generated-artifact change, no new badge.

## Technical Context

**Language/Version**: C# on .NET 10 for the backend (`src/LamuFlix.Core`, `src/LamuFlix.Infrastructure`); TypeScript with React and Vite for `web/`. No exact package versions are asserted here; `Directory.Packages.props` and `web/package.json` are the authorities.

**Primary Dependencies**: none added. The existing `SubtitleSearch` port, `SubtitleSearchInputKind`, `SubtitleSearchCapabilities`, `ISubtitleProvider`, `SubtitleCandidateBinder` and `SubtitleMatchScorer` are used as they are (`brief.md` Q2, Q5; `specs/PRODUCT.md` §5 item 1).

**Storage**: no schema, migration or persistence change.

**Testing**: the existing suites only — `tests/LamuFlix.UnitTests/Features/Subtitles/SearchSubtitlesQueryHandlerTests.cs`, `tests/LamuFlix.UnitTests/Features/Subtitles/SearchSubtitlesAggregationTests.cs`, `tests/LamuFlix.IntegrationTests/OpenSubtitlesSubtitleProviderTests.cs`, `tests/LamuFlix.IntegrationTests/SubDlSubtitleProviderTests.cs`, the existing subtitle route integration suite, and the existing web playback test suite. No second assertion or mocking library is introduced.

**SMOKE mapping**: SMOKE-001 is the user-visible exact-first ordering check. Patron approved one focused case in the existing `web/e2e` suite under Q5, run against the assembled app with controlled data (a usable video hash, marked and broad subtitle rows, one overlapping result), and mapped to its own web/e2e task (`CONCLUSIONS.md` "Phase 2 analyze — SMOKE-001 mapping"; `brief.md` Q5; `DEV-595` note lines 16–18). T020 remains the separate scrubbed before/after live receipt on the home cluster (original ticket copy Acceptance `recon-DEV-595:221–224`; `brief.md` Acceptance 4) and is never reported as the smoke case. The automated regressions stay in the existing handler, aggregation, route and web playback suites. No new `web/e2e` project, dependency or production file is introduced; only one focused case in the existing suite.

**Target Platform**: the existing API host and the existing React SPA; no new host, worker or surface.

**Performance Goals**: none stated by the ticket. The observed hash-plus-broad path fit the 15-second example `RequestTimeout` including the 2-second `MinimumRequestGap` (owner evidence; `CONCLUSIONS.md` Q2), so no timeout or gap value is raised.

**Constraints**: one hash request per language and provider at most; SubDL's request count does not go up; the whole-provider `RequestTimeout` and `MinimumRequestGap` keep applying, and a queued gap wait for a shared registration consumes that whole-provider deadline (`CONCLUSIONS.md` Sentry F5); no new numeric concurrency bound is introduced; no API key in any URI; no new badge or API shape; production edits confined to the Q5 slice. Tracked fixtures use sanitized, representative release labels and the linked receipt keeps only the scrubbed release identifiers needed to verify ordering and match; credentials, host secrets, raw paths and unrelated identifying data stay out of tracked source (`CONCLUSIONS.md` Sentry F8).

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
web/e2e/dev595-subtitle-hash.e2e.ts                          # existing suite; one focused SMOKE-001 case file (T022)
web/e2e/stub.mjs                                              # existing e2e provider fake; focused hash fixture only (T022)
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

**E2E fixture wiring (observed, T022)**: the assembled-app provider responses come from the existing Node fake `web/e2e/stub.mjs` (`handleSubtitleSearch`, `searchEntry`), served by the `service-fakes` service in `web/e2e/compose.e2e.yml`; there is no WireMock service in the e2e Compose stack. Media is staged by `web/e2e/fixtures.mjs` (`SUBTITLE_FIXTURES.listed`, `copyMovie`) from `docker/sample-library/Big Buck Bunny (2008).mp4` (202,927 bytes, above `MovieHash.MinimumEligibleLength` of 131,072), so the assembled app's `MovieHashReader.ReadAsync` on the resolved primary file produces a usable hash. The e2e stub records every provider request through `recordSubtitleRequest`, which is how T022 proves the hash request was actually issued.

**Structure Decision**: extend the existing handler pipeline in place. Today `SearchInputsAsync` (line 429) builds one flat input list in `BuildInputs` (line 465) — hash, IMDb, TMDb, title — and returns at the first input that yields candidates, so a hash hit ends the search and no broad request is made. `Rank` (line 616) and `CompareRanked` (line 666) already order by match score, downloads, provider index and release name, and already emit `HashMatch` from `ExplicitHashMatch == true`. The change splits that single sequence into an exact stage and a broad stage, accumulates across both, de-duplicates by provider and file id, and adds `hashMatch` as the leading ranking key. No new type, port, layer or file is required.

## Implementation Sequence

Each slice is red–green by behaviour: a slice's failing regression is observed red before the implementation that turns it green, and no implementation starts before its regression exists. Per `task-pipeline` Phase 3 step 2 and `CONCLUSIONS.md` Ledger M1, the pre-change red observations are recorded, but each red regression is committed together with the implementation that turns it green in the same code-phase commit: no committed red test and no skipped placeholder test is published. One backend code phase covers the adapter marker edit, the stage split, the merge and ordering, the failure handling and the route verification. Group N and Group F remain separate logical checkpoints inside that phase, and the route regression must be green before any web work starts. Nothing starts before Gate 1.

1. **Pickup verification and baseline.** Re-verify DEV-594 language behaviour and DEV-593 ranking integration against main, record how the DEV-594 validity rule is enforced on main and which ranking entry point and call paths the web uses. If either prerequisite is absent, stop as `needs recon` and do not rebuild it here (`brief.md` Q6). Capture the current-main live run for the release-named library movie, with the same movie and language inputs that the delivery run will use.
2. **Fixtures from the owner evidence.** Derive sanitized WireMock bodies: OpenSubtitles hash-only hits carrying explicit `moviehash_match`, a larger OpenSubtitles broad response that shares one file id with the hash body, a hash response whose attribute is absent so the score fallback is exercised, and a SubDL broad-only body. Use sanitized, representative release labels that preserve the ordering comparison and the overlap; record no credential, host secret, raw path or unrelated identifying data in any fixture.
3. **Backend code phase — stages, merge and ordering.** Replace the single flat sequence with an exact stage (one dedicated hash request when the capability and a hash exist) and a broad stage that runs after it — after an exact hit and after the exact stage was skipped — stopping at the first language-valid broad result or at input exhaustion. Enforce the DEV-594 validity rule on every step, before accumulation and before a step may stop the broad stage. Accumulate both stages' rows per provider, de-duplicate by provider and file id keeping the first language-valid row in stage order with its release name and score inputs, retain an explicit true flag from either stage, keep the existing `MatchesMovieHash` score fallback for scoring only, and rank `hashMatch: true` first inside each language group while keeping the existing tie-breaks inside each partition. The adapter marker edit, if the pickup observation requires it, lands in this phase. Preserve the existing safeguards unchanged: the whole-provider timeout, the request gap and independent provider settlement.
4. **Backend code phase — partial outcomes.** Keep accumulated language-valid rows after a failure, continue after a non-blocking failure while calls remain permitted, stop on quota/rate limit or an expired shared deadline with no call issued after a stop condition, propagate caller cancellation, treat a wrong-language-only response as empty for that step, report one classified outcome by precedence, and settle Empty when no broad step yields a language-valid row and no classified failure occurred. The same rule applies on the non-streaming single-registration path, where zero retained rows keep the existing legacy exception and attached outcome for the classified failure selected under Q4 precedence, and an ordinary zero-result search with no classified failure settles Empty and raises no exception. Queued gap waits for a shared registration consume the whole-provider deadline. This step turns Group F green.
5. **Route contract verification.** Assert the serialized `hashMatch`, exact-first ordering per language group, stable server tie-breaks, duplicate removal, partial provider diagnostics, the legacy and streamed paths, cancellation, the existing zero-rows error contract when a classified failure selected under Q4 precedence leaves zero rows and the Empty outcome when no classified failure occurred, and that a candidate offered during the merged search stays downloadable by its displayed id. The route regression must be green before web work starts.
6. **Web ranking.** Add `hashMatch` as the leading key in `rankCandidates` for both call paths and prove it with the existing web playback suite, in the file the pickup verification named.
7. **Refactor and property coverage.** Run the mandatory Cog `/refactor` after the code phases and before the gates (`task-pipeline` Phase 3 step 3; `CONCLUSIONS.md` Ledger M2), decomposing inside the approved handler to meet the existing threshold, and add focused tagged FsCheck coverage for dedupe identity, true-marker preservation and stable partition ordering as part of that refactor (`CONCLUSIONS.md` Ledger M3). No new helper type, abstraction, layer or threshold change.
8. **Gates, receipt and review bar.** Run the applicable Size M .NET and web gates including the pre-PR mutation gate, route any surviving mutant to a test fix rather than a threshold change, collect the after-run on the home cluster, and apply the Q7 closing bar with at most two remediation rounds of up to two fix commits each.

## Verification

- Backend gates, exactly the constitution and task-pipeline gate list: `scripts/run-roslyn-analyzers.ps1` (exit 0), `scripts/run-cyclomatic-complexity.ps1` (exit 0), `scripts/run-jetbrains-inspectcode.ps1` with no arguments (exit 0; exit 2 scope-empty SKIPPED is non-blocking), `scripts/run-mutation.ps1` (M tier, whenever the diff changes production C# under `src/`), `scripts/run-property-tests.ps1` (exit 0; exit 2 "no tests tagged" accepted only when the task note records `propertyTests: opt-out — <reason>`), `scripts/run-vulnerable-packages.ps1` (exit 0), `dotnet format --verify-no-changes` (exit 0), and `dotnet test` (exit 0). Record each command and its exit code; record a scope-empty exit with the pipeline's skip vocabulary and never as a pass; report a gate that could not run as `Could not run`.
- Web gates: `scripts/run-web-gates.ps1` (exit 0 when `/web` changed, exit 2 = SKIPPED otherwise), which runs ESLint, TypeScript type checking, Vitest and the Vite build. Its observed subcheck results — including the vocabulary and API checks — are reported as observed.
- Named handler and aggregation coverage: the dedicated hash request; hash plus language; absence of keys in URIs; no usable hash or capability; no stem request; broad requests after an exact hit; fallback past empty and wrong-language-only rows; a wrong-language-only broad step followed by a valid step with invalid rows excluded from the result; termination after the first valid broad step; dedupe by provider and file id with true retained; the conflicting-duplicate metadata rule; a hash-response row with a null attribute that keeps its score but gains no marker; independent provider settlement; retained rows and status precedence after failures; the legacy single-registration path with its zero-rows error contract for a Q4-selected classified failure and its Empty outcome when no classified failure occurred; bounded requests; caller cancellation. Gap, deadline and contention assertions use the injected `FakeTimeProvider` with no wall-clock sleep.
- Download regression: a candidate offered during the controlled merged search remains selectable by its displayed id after the final response, through the existing viewer-selected download path.
- Route coverage: serialized `hashMatch`, exact-first ordering within each language group, stable server tie-breaks, duplicate removal, and partial provider diagnostics in the fake-backed response.
- Web coverage: exact-first ordering with the current tie-breaks on both ranking paths, using generated types.
- E2E coverage: the one focused SMOKE-001 case in the existing `web/e2e` suite, run against the assembled app with controlled data (usable hash, marked and broad rows, one overlapping result).
- No-further-call regression: after a quota or rate-limit failure or an expired shared deadline, no further request is issued for that provider and the accumulated rows are returned.
- Contention regression: two language searches sharing one registration show the `MinimumRequestGap` spacing, the timeout classification and zero calls after the deadline expires, asserted with the injected fake clock.
- Property coverage: tagged FsCheck properties for dedupe identity, true-marker preservation and stable partition ordering, added as part of the Cog refactor before the gates.
- Scrub boundary: tracked fixtures and the linked receipt carry sanitized, representative release labels only; credentials, host secrets, raw paths and unrelated identifying data are absent, and raw receipts stay outside tracked source.
- Regressions: DEV-594 language rules, DEV-552 grouping, provider line and quota line, DEV-553 labels and download provenance, DEV-501 write guard and uninterrupted video, DEV-593 side panel and Find popup, and viewer-selected downloads.
- Live receipt: sanitized per-provider request counts, the first three results in each relevant language group, and whether the top release matches the video file's release, for both the before and the after run on the same movie and language inputs. Keep the raw receipts outside tracked source and link them from the delivery PR body.
- Two existing expectations change meaning and must be revised deliberately rather than deleted: `SearchSubtitlesAggregationTests.CapabilityPriority_AdvancesOnlyAfterASuccessfulEmptySearch` and `FailureAndTimeout_StopTheProviderWithoutFurtherFallback` describe the single-sequence behaviour that the two-stage design replaces. Each revised assertion is committed in the same code-phase commit as the implementation that changes its expectation, still-valid coverage is preserved, and the changed expectations are explained in the delivery report (`CONCLUSIONS.md` Ledger L6).
- Mutation: the pre-PR mutation gate stays the single mutation gate; a surviving mutant is routed to a test fix under AGENTS.md and pipeline Phase 3 steps 4–6, never to a threshold change, and the Stryker rule about mutable static initialisation still applies (`CONCLUSIONS.md` Ledger M3).

## Complexity Tracking

No constitution violations and no justified complexity exceptions.
