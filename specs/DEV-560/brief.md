# DEV-560 brief: Status page, every dependency with its cause and its fix

Author: Keel (Thinker). Size: L. Worktree `[historical-development-root]\LamuFlix.worktrees\feature-560-spec`, branch `feature/560-spec`, base HEAD `e1649d533018ee7311144c8c3953895c8cfcb0e2`.
Sources: ticket DEV-560 (`scripts/get-task.ps1 -TaskId DEV-560`), note `recon-DEV-560`, `specs/PRODUCT.md`, Patron rulings in `specs/DEV-560/CONCLUSIONS.md` and `specs/DEV-560/ASSUMPTIONS.md`, questions in `specs/DEV-560/grill-questions.md`.
If a decision is not in this file, it is not decided. Quill drafts `spec.md`, `plan.md` and `tasks.md` from it.

## 1. Closing bar

The ticket's *Done when* list, verbatim in substance, is the closing bar. Every item below must be true and shown by a test or PR artifact:

1. A test per check shows each state it can return (`ok`, `warning`, `failing`, `off`), with its summary and fix line.
2. A test shows that no secret value appears in the status response when every key is set.
3. A test shows that a cheap status call (`GET /api/status`) makes no outside HTTP call (WireMock, or a handler that fails on any request).
4. A test shows that live checks (`POST /api/status/live`) spend no metered quota: no OMDb title lookup and no OpenSubtitles download.
5. An integration test shows that the play endpoint returns reason `local_play_disabled` when LocalPlay is off, and `local_play_not_local` for a refused origin. Web tests show the two texts.
6. An integration test shows that bulk import with a missing root returns 409 with reason `library_root_missing`, not a 500.
7. `/health/ready` returns the same checks as before. A test pins the list: `postgres`, `rabbitmq`, `outbox-relay`, plus `enrichment-consumer` and `features-consumer` when those consumers are on. `/health/live` keeps `Predicate = _ => false`.
8. An e2e test opens the Status page and sees the checks listed.
9. A screenshot of the page on the home cluster, with the real settings, is in the PR (PR-time step; see 5.5 step 7).
10. All gates pass (section 6).

## 2. Frozen scope

In scope: ticket *Wanted* 1-7 as ruled below. Out of scope (ticket): changing settings from the page (read-only), alerts or notifications, Prometheus or OpenTelemetry changes, sign-in for the page.
Also out of scope unless merged at Phase B pickup: DEV-547 version and commit on the page; DEV-548 key-set name (`test`/`prod`). Phase B drift check decides (Q2). If out, the DTO has no placeholder fields for them.
No new NuGet or npm dependency. No new project, top-level folder or layer. No schema change or migration. No change to `/health/live`, `/health/ready`, their registrations or their tags.

## 3. Round cap

- Quill drafting: at most 3 fix-list rounds from Keel after `/speckit-analyze`. A 4th round goes to Bernstein as `blocked`.
- Plan challenge: one round of Challenger findings, one adjudication, then the plan freezes.
- Review (Steps 7-8): at most 2 remediation rounds. Anything left after that becomes a follow-up ticket through Patron and Rigger.

## 4. Grill answers (Patron rulings, cited in CONCLUSIONS.md)

- **Q1 Routes (§2.3 API).** `GET /api/status` runs cheap checks only. `POST /api/status/live` runs live checks. Both return 200 whatever the check states are. Basis: ticket open points (default path), Wanted 3.
- **Q2 DTO (§2.3 API).** Envelope `StatusResponse { checks: StatusCheck[], checkedAt }`. `StatusCheck { name, kind (cheap|live), state (ok|warning|failing|off), summary, fix, lastResultAt? }`. `state` and `kind` are string enums in OpenAPI. Keys show only set or not set, never values. DEV-547/548 fields: see section 2.
- **Q3 Check source.** A separate `IStatusCheck` list. Each check calls an existing `IHealthCheck` instance where one fits. The interface lives in `LamuFlix.Api` unless an Infrastructure implementation needs it lower. `/health/ready` stays untouched and is pinned by a test.
- **Q4 Last result (§2.3 schema).** No schema change. OMDb/TMDb last result comes from persisted `Movie.EnrichedAt` / `Movie.LastFailureCategory` (`src/LamuFlix.Core/Domain/Movie.cs:49,53`). It is reported as the metadata pipeline result, not split per provider unless existing data tells them apart. Subtitles: a per-process in-memory last-result recorder in the Api, where search and download run (ADR 0041). If ADR 0041 observed-quota data is already persisted, use that instead (unverified; see 6.1 item 1). With nothing recorded, the summary says "no result recorded yet" and the state follows configuration (`ok` when configured, `off` when not).
- **Q5 Live checks, no metered quota (§2.3).**
  - OMDb: no live call; last result and its time.
  - TMDb: one configuration call that is not a title lookup.
  - OpenSubtitles: never a download. A live call only to an account or info endpoint the adapter already supports; otherwise last result only.
  - Ollama: reachability plus one embed call on the configured model.
  - Postgres and RabbitMQ: reuse the existing health checks.
  - Each live check has a 5 s timeout, and they run in parallel. A timeout reports `failing` and names the timeout in the summary.
- **Q6 ffmpeg (§2.3 Process.Start).** Live check only.
  - Executable from `Thumbnails:FfmpegPath` only, with the single fixed argument `-version`.
  - `UseShellExecute=false`; no shell and no request input. Output is redirected, and the summary uses at most its first line.
  - 5 s timeout; kill the process tree on timeout.
  - Reuse the existing ffmpeg launch path if one exists (see 6.1 item 2).
  - `Thumbnails:Enabled=false`: state `off` and no process started. The cheap check reports on/off and the configured path only.
- **Q7 LocalPlay reasons (§2.3 LocalPlay, API).** The 403 and the gate stay unchanged. `FeatureDisabledException` carries a reason: `local_play_disabled` from `DisabledMediaPlayerLauncher`, `local_play_not_local` from `PlayRequestBoundary`. `GlobalExceptionHandler` writes it as the ADR 0041 ProblemDetails `reason` extension. The Status LocalPlay check reads config only and never calls launch.
- **Q8 Missing root (§2.3 API).** A typed `LibraryRootMissingException` is thrown by `FileSystemLibraryFolderDiscovery.RequireRootDirectory`. It maps to **409 Conflict**, ProblemDetails `reason: library_root_missing`. The detail may name the configured path and must name the fix key `Library:RootPath`. Precedent: ADR 0041 `provider_not_configured` maps to 409.
- **Q9 Library folder check (cheap).**
  - Configured: `Library:RootPath` is set and absolute.
  - Exists.
  - Readable: enumerate one entry.
  - Writable (only when subtitle saving is on): create and delete a uniquely named temp file in the root, with cleanup in `finally`.
- **Q10 Consumers and outbox (cheap).** A consumer off by config is `off`, and the fix names the flag key. A consumer that is on reuses its in-process health check result.
- **Q11 [assumed] UI.**
  - Route `/status`; nav label "Status".
  - Sort: failing, warning, off, ok, then ticket Wanted 2 order within a state.
  - Button "Run live checks".
- **Q12 [assumed] Artifacts.** One ADR covers the status checks and the LocalPlay and library-root reason codes, extending ADR 0041 (the number comes from Bernstein). The Status-page e2e goes in the existing Playwright suite. The home-cluster screenshot is a PR-time step, still required in the PR.

## 5. Plan decisions

### 5.1 Approach

- **Backend: the check list.** One `IStatusCheck` per ticket check, in this order (Wanted 2):
  1. library folder;
  2. Postgres;
  3. RabbitMQ;
  4. outbox relay;
  5. enrichment consumer;
  6. features consumer;
  7. OMDb;
  8. TMDb;
  9. Ollama;
  10. subtitles;
  11. ffmpeg;
  12. LocalPlay.
- **Backend: the check contract.** Each check declares its kind, or both a cheap and a live part where the ticket needs both. Each returns name, state, summary, fix and an optional `lastResultAt`. Summary and fix text are owner-facing words. Fix lines name the setting key, the command or the README section (for example "Set `Library:RootPath` to a folder that exists", "Run `ollama pull <model>`"). Build on the existing wording (`RabbitMqHealthCheck.cs:10`, `EnrichmentFailureCategory.cs:39-43`).
- **Backend: the runner.** A small status service in Api runs the cheap set, or the live set in parallel with a 5 s timeout each. It also catches exceptions per check: a check that throws reports `failing` and does not fail the response.
- **Backend: the endpoints.** A new endpoint file in `src/LamuFlix.Api/Endpoints/` maps both routes inside the existing `MapApiEndpoints` wiring. The ticket's `Endpoints/Extensions.cs` reference is not found (recon line 18), so wire it where the other API endpoints are mapped.
- **Backend: no secrets.** No check reads or emits a secret value. Key presence is reported as set or not set.
- **Reason codes.** Add a reason to `FeatureDisabledException` and set it at the two throw sites. Map it in `GlobalExceptionHandler.MapAccessProblem` / `CreateForbiddenProblem` using the ADR 0041 `reason` extension. Add `LibraryRootMissingException` and its 409 mapping.
- **Web.**
  - A Status page at `/status` and a nav link in `web/src/App.tsx`.
  - The page shows state, summary and fix, failing first, and has a "Run live checks" button that calls the POST.
  - `movieDetailsLaunch.ts` maps the two reason codes to two texts. Keep the current disabled text for `local_play_disabled`; Quill drafts the `not_local` text and logs it as [assumed]. A 403 without a reason falls back to the disabled text.
  - `BulkImportDialog.tsx` shows the `library_root_missing` text, naming `Library:RootPath`.
- **Contract chain.** C# DTOs, then regenerated `web/src/api/openapi.json`, then generated `web/src/api/types.ts`. Web uses generated types only.

### 5.2 Files touched

Named by the ticket:
- `src/LamuFlix.Api/Endpoints/` (new status endpoint file)
- `src/LamuFlix.Infrastructure/Adapters/*HealthCheck.cs` (reused; summary and fix text added only where a check is reused, no tag changes)
- `src/LamuFlix.Api/ExceptionHandling/GlobalExceptionHandler.cs`
- `src/LamuFlix.Api/Endpoints/PlayRequestBoundary.cs`
- `src/LamuFlix.Infrastructure/Playback/DisabledMediaPlayerLauncher.cs`
- `src/LamuFlix.Infrastructure/FileSystem/FileSystemLibraryFolderDiscovery.cs`
- `web/src/App.tsx`, a new Status page under `web/src`, `web/src/features/movie-details/movieDetailsLaunch.ts`, `web/src/library/BulkImportDialog.tsx`
- `web/src/api/openapi.json`, `web/src/api/types.ts` (regenerated)

New files implied by the rulings:
- the status check types, the runner and the DTOs in Api
- `LibraryRootMissingException`
- the FeatureDisabledException reason type
- the subtitle last-result recorder
- the ADR in `docs/adr/`

Existing files outside the ticket list are touched only to edit them, never to rewrite or delete them (care item 6): `Program.cs` DI wiring, the `FeatureDisabledException` definition, the subtitle service hook for the recorder. Quill lists each one in `plan.md` with its reason.

### 5.3 Test strategy

- Unit tests (xUnit), per check: each reachable state with its summary and fix (bar 1).
- A secret-leak test: every key set to a sentinel value, and the serialized response must not contain any of them (bar 2).
- Cheap no-outbound test: a failing `HttpMessageHandler` or WireMock with zero expected requests (bar 3).
- Live quota test: WireMock asserts no OMDb title request and no OpenSubtitles download request, while TMDb, OpenSubtitles info and Ollama stubs answer (bar 4).
- Timeout test: a delayed stub gives `failing` within the bound, and the other checks still return.
- The ffmpeg check is tested with a fake process runner or a known-missing path, plus `Enabled=false` with zero process starts. Do not depend on ffmpeg on the CI agent.
- Library folder tests use a temp dir for missing, unreadable where the platform allows, writable and cleanup.
- Integration tests (WebApplicationFactory, existing harness):
  - LocalPlay off gives 403 `local_play_disabled`; a refused origin gives 403 `local_play_not_local` (bar 5).
  - Bulk import with a missing root gives 409 `library_root_missing` (bar 6).
  - A `/health/ready` check-name pin test (bar 7).
- Web tests (Vitest + RTL):
  - both LocalPlay texts and the reasonless fallback;
  - bulk import missing-root text;
  - Status page sort order, rendering of each state, and the live-check button calling the POST.
- E2E (existing Playwright suite): open `/status` and see the checks listed (bar 8).
- Mutation testing (Stryker) at least 80% on the changed backend code.

### 5.4 Gate expectations

- Baseline on e1649d53 is clean: Roslyn 0, cyclomatic 0 over 15, InspectCode 0 WARNING+ (note DEV-560 line 6).
- Every new or edited `.cs` file passes `run-roslyn-analyzers.ps1`, `run-cyclomatic-complexity.ps1` (15, and refactor gate 6) and `run-jetbrains-inspectcode.ps1`, with no suppressions.
- `dotnet format --verify-no-changes` and `dotnet test` must pass.
- The OpenAPI-to-TS contract drift check must pass.
- The DEV-564 vocabulary check must pass on the new UI copy, OpenAPI text and ADR against `CONTEXT.md`.
- Web lint, typecheck and tests must pass.
- Keep check classes small so the refactor gate at 6 holds: one class per check, and state selection through early returns.

### 5.5 Task ordering constraints

1. Reason-code slice first, because it is independent and small:
   - `FeatureDisabledException` reason and its two throw sites;
   - `LibraryRootMissingException`;
   - `GlobalExceptionHandler` mappings;
   - the integration tests.
2. Status contracts: DTOs, `IStatusCheck` and the runner, plus the `/health/ready` pin test before any health-check file is touched.
3. Cheap checks, then live checks (live after cheap, because live checks reuse cheap config reads). The ffmpeg Process.Start task follows the Q6 constraints exactly.
4. Endpoints and DI wiring, then OpenAPI regeneration and `types.ts` generation. This must happen before any web task that consumes the new types.
5. Web: LocalPlay and bulk-import texts (they depend on step 1 OpenAPI only), then the Status page and nav, then e2e.
6. ADR draft (Keel, number from Bernstein) runs in parallel with drafting and must be in the spec PR.
7. Home-cluster screenshot last, at PR time.

### 5.6 Plan decisions from analyze round 1 (Keel, 2026-11-28)

These bring the plan into line with `.specify/memory/constitution.md`. None of them changes ticket scope.
- **D1 File system (stack table: File system; Principle IX).** The library folder check uses `System.IO.Abstractions` (`IFileSystem`). Unit tests use `MockFileSystem`. A real temp dir is used only in integration tests, and only for platform cases that `MockFileSystem` cannot model, such as an unreadable folder. This sharpens 5.3 "temp dir".
- **D2 Vocabulary (Principle VIII: "A new domain term MUST be added to `CONTEXT.md` in the same PR").** The terms *Status check*, *Cheap check* and *Live check* go into `CONTEXT.md` in the delivery PR, unless they are already there. That PR edits `CONTEXT.md`; it does not rewrite it. The spec's "no CONTEXT.md expansion" line is withdrawn.
- **D3 Interface placement (Coding Conventions: "Interface placement").** `IStatusCheck` is not a port. It goes in no `Core/Ports/` file and needs no port ADR. It is defined in the same file as its primary implementation, the library folder check (Wanted 2 item 1). Do not create a standalone `IStatusCheck.cs`. The same rule applies to any recorder interface.
- **D4 Closed sets (Coding Conventions: "Enumerations"; API rule: "serialized by `Name`").** `state`, `kind` and the reason codes are Enumerations (SmartEnum or the existing equivalent), not C# `enum`s. JSON uses the names. OpenAPI must show `state` and `kind` as string enums (Q2), using the existing SmartEnum-to-OpenAPI pattern.
- **D5 Configuration (Principle VII).** Checks read typed options records only, never `IConfiguration` by magic string. A fix line may quote the key text. "Subtitle saving on" means `SubtitlesOptions.SaveEnabled`.
- **D6 Status service shape (Principle II).** The status service is host diagnostics in the same family as the health checks. It is not a domain use case, so it gets no Core command or handler and no `AddHandler`. Basis: Q3 and 5.1. `plan.md` cites this in its Principle II row.
- **D7 Secret-leak scope (bar 2).** The sentinel secret-leak test covers both `GET /api/status` and `POST /api/status/live` (with stubs). This matters because a provider error can echo a request URL that carries a key.
- **D8 Time and cancellation.** `checkedAt`, `lastResultAt` and the live timeouts use the injected `TimeProvider`. Each live timeout is a linked `CancellationTokenSource` that is disposed, and the `CancellationToken` flows end to end.

### 5.7 Plan decisions from plan-challenge adjudication (Keel, 2026-11-28)

Source: notes `findings-DEV-560-Sentry`, `findings-DEV-560-Ledger`, `findings-DEV-560-Compass`. Full ruling table: `C:\Users\lamun\AppData\Local\LamuFlix\artifacts\LamuFlix\DEV-560\plan-challenge-adjudication.md`. None of these changes ticket scope or a grill answer; Q9 and Q6 stand as ruled.
- **D4 amended (Ledger L1).** `state` and `kind` stay Enumerations (SmartEnum). Reason codes are one new SmartEnum `ProblemReason` in `src/LamuFlix.Core/Pipeline/ProblemReason.cs`, with Names `local_play_disabled`, `local_play_not_local`, `library_root_missing`. `GlobalExceptionHandler` writes `reason.Name` through the existing `WithReason(problem, string)` (Ledger L1: `GlobalExceptionHandler.cs:86-118,304-306`). ADR 0041 subtitle reasons (`SubtitleProblemReasons`) stay as they are; no new reason goes into that class. It lives in Core because Core (`FeatureDisabledException`), Infrastructure and Api all use it.
- **D9 Exception placement (Compass F1).** `LibraryRootMissingException` lives in `src/LamuFlix.Core/Pipeline/` beside `FeatureDisabledException`, so Infrastructure can throw it and Api can map it. Not an Api type.
- **D10 Folder (Ledger L4).** Checks, runner, recorder, DTOs and `StatusState` / `StatusKind` live in `src/LamuFlix.Api/Status/`. The route file is `src/LamuFlix.Api/Endpoints/StatusEndpoints.cs`. A folder inside an existing project is not a new top-level folder or layer (§2.3 item 2 does not apply). `StatusState` / `StatusKind` are DTO vocabulary, so Api.
- **D11 Cheap bound (Sentry MEDIUM-1).** Cheap checks invoke the existing `IHealthCheck` instances (Postgres, RabbitMQ, outbox relay, consumers); these are in-cluster, non-HTTP, non-metered. Each cheap check runs under a 2 s timeout (linked, disposed CTS on the injected `TimeProvider`); a timed-out cheap check reports `failing` and names the timeout. `GET /api/status` always returns 200.
- **D12 Live single-flight (Sentry HIGH-2).** At most one live run at a time. A `POST /api/status/live` that arrives while a run is in flight awaits that run and returns its result. No TTL cache. This bounds ffmpeg starts and provider calls per burst to one run. Response shape and status codes unchanged.
- **D13 Summary construction rule (Sentry MEDIUM-2).** Summary and fix text are built only from fixed copy, set/not-set flags, config key names, configured paths, mapped categories (`EnrichmentFailureCategory`), and the timeout length. Never an exception message, URL, response body or command output, except the first stdout line of `ffmpeg -version`. Test: for each live check, a stub throws an exception whose message holds a sentinel key and URL; the response must not contain it.
- **D14 Library folder write probe (Sentry HIGH-1; Q9 stands).** The write probe runs only after configured, absolute, exists-as-directory and readable all pass (early return). File name `.lamuflix-status-probe-<guid>.tmp`, deleted in `finally`. ADR 0055 records this as the single filesystem write of the cheap path; bar 3 (no outside HTTP) is unaffected. Moving it to live-only would change Q9 and is not taken.
- **D15 ffmpeg path (Sentry LOW-1).** Before launch, the live check confirms through `IFileSystem` that `Thumbnails:FfmpegPath` is an existing file; if not, `failing` with the fix key and no process start. Tree-kill is tested through the fake runner only (no ffmpeg on CI). The `SystemProcessRunner.cs` edit, if tree-kill is absent, waits on Patron (see adjudication `needs decision` 1).
- **D16 Recorder (Sentry LOW-2, Ledger L5).** The subtitle recorder is a DI singleton with no static state (Stryker), thread-safe by atomic swap of an immutable record, and timestamps from `TimeProvider`. A concurrency test covers parallel search/download observations. The endpoint hook (`recon-DEV-560` line 13) sees HTTP-initiated search and download only; ADR 0055 records that limit.
- **D17 Disclosure basis (Sentry MEDIUM-3).** The trust basis for naming configured paths, distinguishing the two LocalPlay 403 reasons, and the screenshot is the loopback-only owner app (`spec.md` out of scope: sign-in). The 409 detail holds the fix key `Library:RootPath` plus at most the configured path; never a stack trace or exception message. Before attaching the PR screenshot the owner may mask paths; values never render by design.
- **D18 Metadata last result (Ledger L2, aggregate part).** One metadata-pipeline result feeds the OMDb check and the TMDb cheap part: `lastResultAt` = latest `Movie.EnrichedAt`; failure count = movies with `LastFailureCategory` set. `off` when the key is not set; no enriched movie and no failure: configuration state with "no result recorded yet"; failures > 0: `warning`, naming the count and the most frequent category with its existing fix wording (`EnrichmentFailureCategory.cs:39-43`); otherwise `ok`. Tested against the real DB (Testcontainers). The read path is pending recon (adjudication `needs recon` 1).
- **D19 Design (Compass F2-F4).** Every row, `ok` included, always shows name, chip, summary and fix; no collapsed `ok` detail. No filter control (not in Q11 or FR-016). The wireframe shows `last result: <time>` only when `lastResultAt` is present.

#### 5.7 addendum (Keel, 2026-11-28, after recon-DEV-560 post-adjudication items 1-4 and Patron L6 ruling)

- **D18 read path (recon 1).** No existing aggregate read exists (`recon-DEV-560` item 1: `IMovieRepository.cs:9-11,35,39`; snapshot is IDs only, `FindFailedMoviesAsync` filters `Status == Failed`; snapshot + per-ID reads would be N+1). Decision: add one read-only method to the **existing** Core port `IMovieRepository`, `GetEnrichmentResultSummaryAsync(CancellationToken)`, returning a Core record `EnrichmentResultSummary(DateTimeOffset? LatestEnrichedAt, int FailedCount, EnrichmentFailureCategory? MostFrequentCategory)`, implemented as a single aggregate query in `EfMovieRepository`. This is a method on an existing port, not a new port: Principle I's port list does not change, and there is no schema change. Both files are outside the ticket list and are edited, never rewritten (5.2). Tested against the real DB with Testcontainers (empty table, enriched only, mixed failures, tie on category).
- **D4 serialization mechanism (recon 2).** The existing pattern is per-type: a converter writing `value.Name` registered in `HttpJsonConfiguration.cs:10-15` (`EnrichmentStatusJsonConverter`, `:17-43`) and a schema transformer registered in `Program.cs:63-69` (`EnrichmentStatusSchemaTransformer.cs:11-30`, shown at `openapi.json:2311-2318`). `StatusState` and `StatusKind` follow it: a Name-writing JSON converter and a string-enum schema transformer for each (or one generic pair covering both), in `src/LamuFlix.Api/Status/`, registered beside the existing ones by editing `HttpJsonConfiguration.cs` and `Program.cs`. The `EnrichmentStatus` converter and transformer are not touched. No `Ardalis.SmartEnum.SystemTextJson` (not referenced by Api; no new dependency). `ProblemReason` needs neither: it is written as a string through `WithReason`.
- **Health-check reuse (recon 3).** ArchitectureTests do not forbid Api → Infrastructure (`ArchitectureTests.cs:56-60,260-268`), but the `*HealthCheck` classes are `internal`. Decision: status checks reuse the registered health checks through the framework `HealthCheckService.CheckHealthAsync(r => r.Name == "<registration name>", ct)` for `postgres`, `rabbitmq`, `outbox-relay`, `enrichment-consumer`, `features-consumer`. No visibility change, no `InternalsVisibleTo`, no registration or tag change. Mapping: Healthy → `ok`, Degraded → `warning`, Unhealthy → `failing`, with the status check's own fixed summary and fix (D13); the health check's `Description` and `Exception` are not echoed. A consumer that is off by config has no registration and reports `off` naming the flag key (Q10). `*HealthCheck.cs` files need no edit. Principle I row wording: "reuses registered health checks through `HealthCheckService` and the Infrastructure `IProcessRunner`; no new port."
- **D15 / L6 tree-kill (recon 4; Patron, `CONCLUSIONS.md` L6).** `SystemProcessRunner` already kills the process tree on timeout/cancellation (`SystemProcessRunner.cs:135-140,229-236`). Q6 stands unsoftened; `SystemProcessRunner.cs` is reused and not edited. The T002 tree-kill STOP is replaced by a confirm-only check.
- **Open (recon 5).** Recon 3 notes the health-check classes are `internal` but does not state the visibility of `IProcessRunner` / `SystemProcessRunner`. If public: the ffmpeg check in `Api/Status/` consumes `IProcessRunner` directly, and the fix lists stand as written. If internal: changing visibility touches the Process.Start surface (§2.3 item 5) and goes to Patron before freeze.
- **Recon 5 closed.** `IProcessRunner` (`SystemProcessRunner.cs:12`) and `SystemProcessRunner` (`:21`) are both `public` (`recon-DEV-560` visibility check). The fix lists stand as written; no Patron visibility ruling needed.

#### 5.8 Plan freeze (Keel, 2026-11-28, Phase 2 step 6)

- Verified: all 17 Quill items in `plan-challenge-adjudication.md` are applied to `plan.md`, `tasks.md` (renumbered T000-T035), `contracts/status-api.md`, `data-model.md` and `DRAFTING_RECEIPT.md`. All 3 Palette items are applied to `design.md` (every row shows name, chip, summary and fix; no filter or `StatusFilter`; `last result` shown only when `lastResultAt` is present).
- Private mirrors (`plan.md`, `tasks.md`, `data-model.md`, `contracts/status-api.md`, `DRAFTING_RECEIPT.md`) are byte-identical to `specs/DEV-560/`.
- Accepted residual, no fix round: `spec.md:47` still says "Enumerations (SmartEnum or existing equivalent)" and "calls existing `IHealthCheck` instances". That wording is consistent with D4-amended (SmartEnum chosen) and with health reuse through `HealthCheckService`. Plan, tasks and data-model hold the binding detail.
- **Plan frozen for Gate 1.** Further changes need a decision recorded here first.

## 6. Notes for drafting

### 6.1 Unverified facts to confirm at planning (Quill raises `needs decision:` / Bernstein routes recon)

1. Whether ADR 0041 observed-quota or subtitle outcome data is persisted (Q4 preference).
2. Whether an existing ffmpeg launch path or process runner exists to reuse (Q6).
3. Which non-download OpenSubtitles account or info endpoint the adapter already supports (Q5). If none exists, the subtitle live part is last-result only.
4. Where `MapApiEndpoints` maps endpoints (the ticket's `Endpoints/Extensions.cs` is not found).

### 6.2 Other drafting notes

- Key-set names (DEV-548) and version (DEV-547) depend on the Phase B pickup state; see section 2.
- The home-cluster screenshot needs the owner's real settings, so it is captured at PR time and is not a CI gate.
