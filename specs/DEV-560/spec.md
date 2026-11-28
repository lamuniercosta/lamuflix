# Feature Specification: Status page — every dependency with its cause and its fix

**Feature Branch**: `feature/560-spec`

**Created**: 2026-11-28

**Status**: gate1: provisional

**Input**: Ticket DEV-560 (size L); grill-closed `brief.md` (Q1–Q12); `CONCLUSIONS.md`; `ASSUMPTIONS.md`; Maestri notes `DEV-560`, `recon-DEV-560`; `specs/PRODUCT.md`. Quill invents no decisions beyond the brief. Planning recon facts from `recon-DEV-560` close brief §6.1 items 1–4.

## Owner question — Gate 1

None from ticket contradiction or constitution departure (`brief.md` Frozen scope; `CONCLUSIONS.md` Q1–Q12; `PRODUCT.md` §5). Ordinary owner Gate 1 remains pending until the user merges the Spec Kit PR.

## Clarifications

### Session 2026-11-28

- Q: Interactive `/speckit-clarify` after grill closure — any remaining critical ambiguity for drafting? → A: Routes, DTO, check source, last-result sources, live-check quota rules, ffmpeg Process.Start constraints, LocalPlay reason codes, library-root 409, library-folder cheap checks, consumer/outbox cheap checks, UI taste (route/nav/sort/button), ADR/e2e/screenshot artifacts, closing bar, frozen scope, and round caps are settled in `brief.md` Q1–Q12 and `CONCLUSIONS.md`. Taste items tagged `[assumed]` in `ASSUMPTIONS.md` are Patron-ratified. Brief §6.1 planning facts are answered in `recon-DEV-560` (no persisted subtitle quota → in-memory recorder; existing `IProcessRunner` reuse; no OpenSubtitles account/info endpoint → subtitle live = last-result only; `MapApiEndpoints` in `ApiEndpoints.cs`). No `[NEEDS CLARIFICATION]` markers. Any gap Quill cannot close from brief/CONCLUSIONS/recon goes to `DRAFTING_RECEIPT.md` as `needs decision:` or `needs recon:`.

## What the User Will See *(mandatory)*

- **Where**: Primary nav — new "Status" tab; page at `/status`.
- **What the user sees or does**: A read-only Status page lists every dependency check with state (`ok`, `warning`, `failing`, `off`), a one-line summary, and a fix line. Failing checks sort first, then warning, off, ok; within a state, Wanted-2 order. A "Run live checks" button refreshes live checks without spending OMDb title quota or OpenSubtitles download quota. Secrets never appear; keys show only set or not set.
- **What it needs to show up**: Default Compose (or home) stack with API + web; configuration for the dependencies under test (library root, Postgres, RabbitMQ, consumers, providers, ffmpeg, LocalPlay) as already used on that stack.

- **Where**: Movie details Play / local-launch path (`movieDetailsLaunch`).
- **What the user sees or does**: A 403 with reason `local_play_disabled` keeps today's disabled copy. A 403 with reason `local_play_not_local` shows the distinct not-local copy. A 403 without a reason falls back to the disabled copy.
- **What it needs to show up**: LocalPlay feature flag and origin boundary as already configured; no new settings page.

- **Where**: Bulk import dialog.
- **What the user sees or does**: When the library root is missing, the dialog shows a problem that names reason `library_root_missing` and the fix key `Library:RootPath`, not a generic 500.
- **What it needs to show up**: Bulk import UI; a configured `Library:RootPath` that does not exist (test fixture / intentional misconfig).

### Smoke Test *(mandatory when something is visible)*

- **SMOKE-001**: **Given** the Compose (or home) stack is up, **When** the owner opens `/status` from the nav "Status" link, **Then** the page lists the dependency checks with state, summary, and fix.
- **SMOKE-002**: **Given** the Status page is open, **When** the owner presses "Run live checks", **Then** live-check rows update without implying an OMDb title lookup or OpenSubtitles download was spent for the check.
- **SMOKE-003**: **Given** LocalPlay is off (or origin is refused), **When** the owner attempts local Play, **Then** the UI shows the matching reason-specific text (`local_play_disabled` or `local_play_not_local`), not a silent generic failure.
- **SMOKE-004**: **Given** `Library:RootPath` points at a missing folder, **When** the owner runs bulk import, **Then** the dialog shows the missing-root problem naming `Library:RootPath`, not an unexplained server error.

## Scope

**In scope** (`brief.md` Frozen scope / §4–§5; ticket Wanted 1–7 and Done when):

1. **Status API** (Wanted 1–4, Q1–Q2): `GET /api/status` (cheap only) and `POST /api/status/live` (live checks). Both return **200** regardless of check states. Envelope `StatusResponse { checks: StatusCheck[], checkedAt }`; `StatusCheck { name, kind (cheap|live), state (ok|warning|failing|off), summary, fix, lastResultAt? }`; `state` and `kind` are string enums in OpenAPI. Keys expose set/not set only, never values. DEV-547 version/commit and DEV-548 key-set name fields are out of scope unless merged at Phase B pickup (then Phase B drift check decides); otherwise the DTO has **no** placeholder fields for them.
2. **Check list** (Wanted 2, §5.1, brief D3–D4): twelve checks in Wanted-2 order — library folder; Postgres; RabbitMQ; outbox relay; enrichment consumer; features consumer; OMDb; TMDb; Ollama; subtitles; ffmpeg; LocalPlay. Separate `IStatusCheck` list that calls existing `IHealthCheck` instances where one fits. `IStatusCheck` is a non-port interface defined in the same file as the library folder check (no standalone `IStatusCheck.cs`, no `Core/Ports`). `state`, `kind`, and LocalPlay/library-root reason codes are Enumerations (SmartEnum or existing equivalent), serialized by `Name`; OpenAPI shows `state` and `kind` as string enums. `/health/live` and `/health/ready` (registrations and tags) untouched; a pin test covers both consumer configurations (on: 5 names; off: 3 names); `/health/live` keeps `Predicate = _ => false`.
3. **Cheap vs live** (Wanted 3, Q5–Q6, Q9–Q10, brief D1/D5): Cheap checks run on every Status load (settings, files, last known results). Live checks run only on "Run live checks", each with a **5 s** timeout, in parallel; timeout → `failing` with timeout named in the summary. Live rules: OMDb — no live call, last result + time; TMDb — one non-title configuration call; OpenSubtitles — never download; **no** existing account/info endpoint in the adapter (`recon-DEV-560`) → subtitle live is last-result only; Ollama — reachability + one embed on the configured model; Postgres/RabbitMQ — reuse existing health checks; ffmpeg — live only, `Thumbnails:FfmpegPath` + fixed `-version`, `UseShellExecute=false`, redirected output (first line at most), kill process tree on timeout, reuse existing `IProcessRunner` (`recon-DEV-560`); `Thumbnails:Enabled=false` → `off` and no process; cheap ffmpeg reports on/off and configured path only. Consumer off by config → `off` with fix naming the flag key; on → reuse in-process health check. Library folder via `IFileSystem`: configured absolute path; exists; readable (enumerate one entry); writable only when `SubtitlesOptions.SaveEnabled` is true (create/delete unique temp file, cleanup in `finally`). Checks read typed options only (no `IConfiguration` magic strings).
4. **Last results** (Q4): No schema change. OMDb/TMDb from persisted `Movie.EnrichedAt` / `Movie.LastFailureCategory` as the metadata pipeline result (not split per provider unless existing data distinguishes). Subtitles: no persisted ADR 0041 quota/outcome (`recon-DEV-560`) → per-process in-memory last-result recorder in Api, hooked from `SubtitleEndpoints.cs` search/download routes; with nothing recorded, summary "no result recorded yet" and state follows configuration (`ok` if configured, `off` if not).
5. **No secrets** (Wanted 4; brief D7): No check reads or emits a secret value. Sentinel secret-leak coverage applies to both `GET /api/status` and `POST /api/status/live` (with stubs).
6. **LocalPlay reasons** (Wanted 6, Q7): 403 and gate unchanged. `FeatureDisabledException` carries reason `local_play_disabled` (DisabledMediaPlayerLauncher) or `local_play_not_local` (PlayRequestBoundary). `GlobalExceptionHandler` emits ADR 0041 ProblemDetails `reason` extension. Status LocalPlay check reads config only and never launches.
7. **Missing library root** (Wanted 6, Q8): `LibraryRootMissingException` from `FileSystemLibraryFolderDiscovery.RequireRootDirectory` → **409 Conflict**, `reason: library_root_missing`; detail may name configured path and must name fix key `Library:RootPath`.
8. **Web** (Wanted 5, Q11 [assumed]): `/status` route; nav "Status"; sort failing → warning → off → ok then Wanted-2 within state; button "Run live checks". Contract chain: C# DTO → `openapi.json` → generated `types.ts`; web uses generated types only. `movieDetailsLaunch` maps the two reasons; keep current disabled text for `local_play_disabled`; not-local and missing-root texts as [assumed] in `ASSUMPTIONS.md`; reasonless 403 → disabled text. `BulkImportDialog` shows the missing-root copy naming `Library:RootPath`.
9. **Artifacts** (Q12 [assumed]): One ADR (**0055**; Keel drafts) covering status checks plus LocalPlay/library-root reason codes, extending ADR 0041 — must be in the Spec Kit PR. Status e2e in existing Playwright suite. Home-cluster screenshot is a PR-time step, still required in the PR.

**Out of scope**:

- Changing settings from the page (read-only).
- Alerts or notifications.
- Prometheus or OpenTelemetry changes.
- Sign-in for the page (loopback-only home cluster).
- DEV-547 version/commit and DEV-548 key-set name unless merged at Phase B pickup (no placeholder DTO fields if out).
- New NuGet/npm dependency; new project, top-level folder, or architectural layer; schema/migration; changes to `/health/live` or `/health/ready`.
- Anything else is a follow-up issue, not a finding in this round (`brief.md` Frozen scope / Round cap).

**Precedence**: Ticket Wanted / Done when / Where it lands are approved authority (`PRODUCT.md` §3). Brief Q1–Q12 and `CONCLUSIONS.md` govern plan boundaries. Quill invents no decisions.

**Dependencies**: Phase B pickup drift check for DEV-547/DEV-548 merge state. Existing health checks, `IProcessRunner`, OpenSubtitles adapter surface, and Playwright suite as mapped by recon.

## Domain vocabulary *(mandatory — spec-local clarification of existing ticket/brief meanings; terms also added to `CONTEXT.md` in the delivery PR per brief D2 / Principle VIII)*

**Status check**
One named dependency entry returned by the status API with `kind`, `state`, owner-facing `summary`, `fix`, and optional `lastResultAt`.
_Avoid_: treating probe-only `/health/*` responses as the owner Status page; inventing states outside `ok|warning|failing|off`

**Cheap check**
A status check that uses settings, local files, in-process health results, or already-known last results — never an outside metered call on Status page load.
_Avoid_: OMDb title lookup or OpenSubtitles download on `GET /api/status`

**Live check**
An owner-triggered check (`POST /api/status/live`) that may call outside services under the Q5/Q6 no-metered-quota and Process.Start rules, each with a 5 s timeout.
_Avoid_: spending OMDb daily title quota or OpenSubtitles download quota for status

**LocalPlay reason code**
ADR 0041-style ProblemDetails `reason` on 403: `local_play_disabled` or `local_play_not_local`.
_Avoid_: bare 403 without reason; mapping every 403 to "disabled" when the reason is not-local

**Library root missing**
Typed missing-root failure mapped to 409 with `reason: library_root_missing` and fix key `Library:RootPath`.
_Avoid_: unhandled `DirectoryNotFoundException` surfacing as 500

Consumed vocabulary (already in use; not redefined): `Features:LocalPlay`, ADR 0041 ProblemDetails `reason`, contract chain (C# DTO → OpenAPI → generated types), `/health/live`, `/health/ready`, `IHealthCheck`, `IProcessRunner`, `Library:RootPath`, `Thumbnails:FfmpegPath`, `Thumbnails:Enabled`.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - LocalPlay and library-root reason codes reach the owner (Priority: P1) 🎯 MVP

When LocalPlay refuses or the library root is missing, the API carries a clear reason and the web shows the matching text instead of a bare Forbidden or a 500.

**Why this priority**: Ticket Wanted 6 / Done-when bars 5–6; independent of the Status page and unblocks correct operator messaging today.

**Independent Test**: Integration tests prove play 403 `local_play_disabled` / `local_play_not_local` and bulk import 409 `library_root_missing`; Vitest/RTL prove the two LocalPlay texts, reasonless fallback, and missing-root dialog text.

**Acceptance Scenarios**:

1. **Given** LocalPlay is off, **When** play is requested, **Then** the response is 403 with `reason: local_play_disabled` and the web shows the existing disabled copy.
2. **Given** LocalPlay is on but the origin is refused, **When** play is requested, **Then** the response is 403 with `reason: local_play_not_local` and the web shows the not-local copy.
3. **Given** a 403 without a reason, **When** the web maps the launch outcome, **Then** it falls back to the disabled copy.
4. **Given** `Library:RootPath` is missing on disk, **When** bulk import runs, **Then** the API returns 409 with `reason: library_root_missing` (detail may name the path; must name `Library:RootPath`) and the dialog shows that text — not a 500.

---

### User Story 2 - Cheap Status page load shows every dependency (Priority: P1)

The owner opens Status and immediately sees every check's state, summary, and fix from cheap sources, with failing first, and without outside HTTP.

**Why this priority**: Ticket Goal / Wanted 1–5 and Done-when bars 1–3 and 8; primary deliverable.

**Independent Test**: Unit tests per check for each reachable state with summary and fix; runner exception→`failing`; LocalPlay zero-launch; WebApplicationFactory secret-leak (GET + POST live) and cheap no-outbound; Status page sort/render tests; e2e opens `/status` and sees checks listed; `/health/ready` pin green on arrival for both consumer configurations.

**Acceptance Scenarios**:

1. **Given** the stack is running, **When** the owner opens `/status`, **Then** all twelve checks appear with name, state, summary, and fix, sorted failing → warning → off → ok then Wanted-2 within a state.
2. **Given** every API key is set to a sentinel value, **When** `GET /api/status` and `POST /api/status/live` (with stubs) run, **Then** no sentinel appears in either response (brief D7).
3. **Given** outside HTTP is forbidden (failing handler / WireMock with zero expected requests), **When** `GET /api/status` runs, **Then** it still returns 200 with checks and makes no outside HTTP call.
4. **Given** a consumer is off by config, **When** cheap status runs, **Then** that check is `off` and the fix names the flag key.
5. **Given** `/health/ready` is called, **When** the pin test runs, **Then** consumers on → 5 names (`postgres`, `rabbitmq`, `outbox-relay`, `enrichment-consumer`, `features-consumer`) and consumers off → 3 names (`postgres`, `rabbitmq`, `outbox-relay`).
6. **Given** one status check throws, **When** status runs, **Then** the response is still 200, that check is `failing`, and the others return.

---

### User Story 3 - Live checks on demand without metered quota (Priority: P1)

The owner presses "Run live checks" and sees live results under the Q5/Q6 rules, with timeouts failing cleanly and no OMDb title or OpenSubtitles download spend.

**Why this priority**: Wanted 3 and Done-when bar 4; completes the Status page's diagnostic value.

**Independent Test**: Live quota WireMock test (no OMDb title, no OpenSubtitles download; TMDb/Ollama stubs as needed); timeout test; ffmpeg fake runner / missing path / `Enabled=false` zero starts; WebApplicationFactory proves both endpoints return 200 for mixed states; button calls POST.

**Acceptance Scenarios**:

1. **Given** the Status page is open, **When** the owner presses "Run live checks", **Then** the client calls `POST /api/status/live` and updates live rows; response is 200 regardless of states.
2. **Given** live checks run, **When** stubs observe traffic, **Then** there is no OMDb title lookup and no OpenSubtitles download; subtitle live uses last-result only (no account/info endpoint exists).
3. **Given** a live dependency hangs beyond 5 s, **When** that check times out, **Then** its state is `failing` with timeout named in the summary and other checks still return.
4. **Given** `Thumbnails:Enabled` is false, **When** live status runs, **Then** ffmpeg is `off` and no process is started; when enabled, the check uses the configured path and fixed `-version` via the existing process runner.
5. **Given** mixed check states, **When** `GET /api/status` and `POST /api/status/live` are called, **Then** both return HTTP 200.

---

### User Story 4 - PR evidence and ADR (Priority: P2)

Delivery carries the ADR in the Spec Kit PR and the home-cluster screenshot required by Done when.

**Why this priority**: Required for merge evidence; ADR does not block implementing US1–US3 after Gate 1, but must be in the Spec Kit PR.

**Independent Test**: ADR **0055** present in the Spec Kit PR; screenshot attached at PR time with real home settings.

**Acceptance Scenarios**:

1. **Given** the Spec Kit PR, **When** Keel drafts ADR **0055**, **Then** it covers status checks and the LocalPlay / library-root reason codes, extending ADR 0041, and is included in that Spec Kit PR (`brief.md` §5.5.6).
2. **Given** the delivery PR on the home cluster, **When** the PR-time step runs, **Then** a screenshot of Status with real settings is attached.

### Edge Cases

- A status check that throws: caught per check; reports `failing`; does not fail the whole response (still 200).
- Subtitle last result never recorded: summary "no result recorded yet"; state follows configuration.
- Metadata last result: reported as pipeline result from Movie enrichment fields, not inventing a per-provider split without data.
- ffmpeg live timeout: kill process tree; report failing with timeout in summary.
- Library writable check only when `SubtitlesOptions.SaveEnabled` is true; always clean up the temp file in `finally`.
- Unreadable library root: report failing/warning per check rules with a fix that names `Library:RootPath` (real temp dir in an integration test only; unit tests use `MockFileSystem` — brief D1).
- DEV-547/548 not merged at pickup: no version/commit or key-set fields on the DTO.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: System MUST expose `GET /api/status` returning cheap checks only and HTTP 200 for any combination of check states (Q1).
- **FR-002**: System MUST expose `POST /api/status/live` returning live checks and HTTP 200 for any combination of check states (Q1).
- **FR-003**: Each status entry MUST include `name`, `kind` (`cheap`|`live`), `state` (`ok`|`warning`|`failing`|`off`), `summary`, `fix`, and optional `lastResultAt`; envelope MUST include `checks` and `checkedAt`; `kind` and `state` MUST be Enumerations serialized by `Name` and appear as OpenAPI string enums (Q2; brief D4).
- **FR-004**: Status responses MUST NEVER include secret values; key presence is set/not set only; sentinel coverage MUST include both cheap and live status responses (Wanted 4; bar 2; brief D7).
- **FR-005**: Cheap status MUST make no outside HTTP call (bar 3).
- **FR-006**: Live status MUST NOT perform an OMDb title lookup or an OpenSubtitles download (bar 4); subtitle live is last-result only because the adapter has no account/info endpoint (`recon-DEV-560`).
- **FR-007**: Live checks MUST run in parallel with a 5 s timeout each; timeout → `failing` with timeout named in the summary (Q5).
- **FR-008**: The twelve Wanted-2 checks MUST be implemented via a separate non-port `IStatusCheck` list (same file as the library folder check; no `Core/Ports`) that reuses existing `IHealthCheck` instances where they fit (Q3; §5.1; brief D3).
- **FR-009**: `/health/ready` and `/health/live` behaviour and tags MUST remain unchanged; a pin test MUST cover both consumer configurations (Wanted 7; bar 7).
- **FR-010**: Library folder cheap check MUST verify configured absolute path, existence, readability (one enumeration), and writability (temp create/delete) only when `SubtitlesOptions.SaveEnabled` is true (Q9; brief D5); implemented via `IFileSystem` (brief D1); checks read typed options only (no `IConfiguration` magic strings).
- **FR-011**: Consumer/outbox cheap checks MUST report `off` with the flag key when off by config, otherwise reuse the in-process health result (Q10).
- **FR-012**: Metadata last results MUST come from existing Movie enrichment fields without a schema change; subtitle last results MUST use an Api in-memory recorder hooked from `SubtitleEndpoints.cs` when nothing persisted exists (Q4; `recon-DEV-560`).
- **FR-013**: ffmpeg live check MUST use only `Thumbnails:FfmpegPath`, argument `-version`, `UseShellExecute=false`, redirected output (≤ first line), 5 s timeout with process-tree kill, and the existing `IProcessRunner`; `Enabled=false` → `off` and no process (Q6; `recon-DEV-560`).
- **FR-014**: Play 403 MUST carry `local_play_disabled` or `local_play_not_local` via the ADR 0041 `reason` extension; Status LocalPlay check MUST NOT call launch (Q7; bar 5) — unit test asserts zero launch.
- **FR-015**: Missing library root MUST map to 409 with `reason: library_root_missing` and fix key `Library:RootPath` (Q8; bar 6).
- **FR-016**: Web MUST provide `/status`, nav label "Status", failing-first sort (then warning, off, ok, Wanted-2 within state), and button "Run live checks" (Q11).
- **FR-017**: Web MUST map LocalPlay reasons to distinct texts (keep disabled copy; [assumed] not-local copy; reasonless → disabled) and show the [assumed] missing-root copy naming `Library:RootPath` (brief §5.1; `ASSUMPTIONS.md`).
- **FR-018**: Contract chain MUST be C# DTO → regenerated OpenAPI → generated TypeScript types; web consumes generated types only; `state` and `kind` MUST appear as OpenAPI string enums from Enumerations serialized by `Name` (brief D4).
- **FR-019**: An e2e test MUST open `/status` and see the checks listed (bar 8); home-cluster screenshot is a PR-time required artifact (bar 9; Q12).
- **FR-020**: ADR **0055** (Keel drafts) MUST document status checks and the LocalPlay / library-root reason codes, extending ADR 0041, and MUST be in the Spec Kit PR (Q12; `brief.md` §5.5.6).

### Key Entities *(include if feature involves data)*

- **StatusResponse**: Envelope of checks plus `checkedAt`.
- **StatusCheck**: Named check result with kind, state, summary, fix, optional `lastResultAt`.
- **Subtitle last-result record** (process-local): Last search/download outcome known to the Api process for the subtitles status check.
- **LibraryRootMissingException**: Typed missing-root failure for 409 mapping.
- **FeatureDisabledException reason**: Carrier for `local_play_disabled` / `local_play_not_local` (no schema/migration).

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Every status check has automated coverage for each state it can return, including matching summary and fix lines (bar 1).
- **SC-002**: With every key set to a sentinel, neither `GET /api/status` nor `POST /api/status/live` (with stubs) contains any of those sentinels (bar 2; brief D7).
- **SC-003**: A cheap status call completes with zero outside HTTP requests under a failing outbound handler or zero-expectation WireMock (bar 3) — proven by WebApplicationFactory integration test.
- **SC-004**: A live status call completes with zero OMDb title lookups and zero OpenSubtitles downloads (bar 4).
- **SC-005**: Play refusals expose the two reason codes to integration tests and the two distinct UI texts (plus reasonless fallback) to web tests (bar 5).
- **SC-006**: Bulk import against a missing root returns 409 `library_root_missing` and the dialog shows the named fix key — never a 500 (bar 6).
- **SC-007**: `/health/ready` check-name pin test still matches the pre-change ready set for both consumer configurations (bar 7).
- **SC-008**: An e2e visit to `/status` shows the checks listed (bar 8).
- **SC-009**: The delivery PR includes a home-cluster Status screenshot with real settings (bar 9).
- **SC-010**: All gates in `brief.md` §5.4 / §6 pass (bar 10), including mutation ≥ 80% on changed backend code and no secret leakage.

## Assumptions

- [assumed] Q11 UI: route `/status`; nav "Status"; sort failing, warning, off, ok, then Wanted-2 within a state; button "Run live checks" (`ASSUMPTIONS.md`).
- [assumed] Q12 artifacts: ADR **0055** extending ADR 0041 (in the Spec Kit PR); Playwright e2e in the existing suite; home-cluster screenshot is PR-time (`ASSUMPTIONS.md`).
- [assumed] LocalPlay `local_play_not_local` UI copy: **Local playback is only available from this computer.** Keep existing `Local playback is disabled on this server.` for `local_play_disabled` and for reasonless 403 (`ASSUMPTIONS.md`).
- [assumed] Bulk-import missing-root UI copy: **The library folder is missing. Set `Library:RootPath` to a folder that exists.** (`ASSUMPTIONS.md`; Patron-logged).
- Planning facts from `recon-DEV-560` (not assumptions): no persisted subtitle quota/outcome; `IProcessRunner` / `SystemProcessRunner` exists (`UseShellExecute=false`, redirected output; timeout/tree-kill capability confirmed at Phase B pickup); OpenSubtitles adapter has no account/info endpoint; `MapApiEndpoints` lives in `ApiEndpoints.cs`; subtitle search/download observed in `SubtitleEndpoints.cs`; bulk import endpoint in `BulkImportEndpoints.cs`.
- Phase B pickup decides whether DEV-547/DEV-548 fields join the DTO; until then they are out of scope with no placeholders (`brief.md` §2).
