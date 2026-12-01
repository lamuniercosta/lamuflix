# DEV-560 — Patron conclusions (grill with Keel, 2026-11-28)

## Q1 — Routes (§2.3 public API)
Ruling: `GET /api/status` runs cheap checks only; `POST /api/status/live` runs live checks. Both return 200 whatever the check states are.
- Ticket *Open points*: default path `GET /api/status`; Wanted 3: live checks run only on owner action ("Run live checks").
- POST because it calls outside services, is owner-triggered and must not be cached or prefetched (sound HTTP practice).
- PRODUCT.md:50 (API shape) — recorded here as the deciding ruling.

## Q2 — Response DTO (§2.3 DTO field set)
Ruling: envelope `{ checks: StatusCheck[], checkedAt }`; `StatusCheck = { name, kind (cheap|live), state (ok|warning|failing|off), summary, fix, lastResultAt? }`; `state` and `kind` are string enums in OpenAPI. DEV-547 version/commit and DEV-548 key-set name are added only if merged at Phase B pickup (Phase B drift check decides); otherwise out of scope.
- Ticket Wanted 1 (name, state, summary, fix) and Wanted 4 / Open points ("once DEV-547/DEV-548 has ...").
- Contract chain: C# DTO -> openapi.json -> generated types.ts; web uses generated types only.
- Key fields expose set / not set only, never values (Wanted 4).

## Q4 — Last lookup result source (schema care item 3)
Ruling: no schema change. Metadata (OMDb/TMDb): derive from persisted `Movie.EnrichedAt` / `Movie.LastFailureCategory` (`src/LamuFlix.Core/Domain/Movie.cs:49,53`), reported as the metadata pipeline result, not split per provider unless existing data distinguishes it. Subtitles: search/download run in the Api (ADR 0041), so a per-process in-memory last-result recorder in the Api is allowed; with nothing recorded the summary says "no result recorded yet" and state follows configuration (`ok` if configured, `off` if not).
- PRODUCT.md §2.3 item 3 (schema); Movie fields already persisted.
- Unverified: whether ADR 0041 observed-quota data is persisted; if it is, prefer it over the in-memory recorder.

## Q5 — Live checks without metered quota (§2.3 outside calls / Done-when quota test)
Ruling: adopt Keel's rec. OMDb: no live call, last result + time. TMDb: one non-title configuration call. OpenSubtitles: never download; live call only to a non-download account/info endpoint the adapter already supports, else last result only. Ollama: reachability + one embed call on the configured model. Postgres/RabbitMQ: reuse existing health checks. 5 s timeout per live check, run in parallel; a timeout reports `failing` with the timeout in the summary.
- Ticket Wanted 3 ("never spend metered quota: the OMDb daily quota, or the OpenSubtitles download quota") and Open points (OMDb default).
- Ticket Wanted 2 (Ollama "configured model answers").

## Q6 — ffmpeg start (§2.3 Process.Start)
Ruling: allowed, live check only. Executable = `Thumbnails:FfmpegPath` from options only; single fixed argument `-version`; `UseShellExecute=false`, no shell, no request input; output redirected, first line at most used in the summary; 5 s timeout, kill process tree on timeout. Reuse the existing ffmpeg launch path if one exists; no new dependency. When `Thumbnails:Enabled` is false: state `off`, no process started. Cheap check reports on/off and configured path only.
- Ticket Wanted 2 ("whether the binary starts") and Wanted 3 (live checks on owner action).
- Charter §2.3 item 5: process launch confined to a fixed, config-sourced command line.

## Q7 — LocalPlay reasons (§2.3 Features:LocalPlay + API)
Ruling: adopt Keel's rec. 403 and the gate stay unchanged; `FeatureDisabledException` carries a reason (`local_play_disabled` from `DisabledMediaPlayerLauncher`, `local_play_not_local` from `PlayRequestBoundary`); `GlobalExceptionHandler` emits the ADR 0041 ProblemDetails `reason` extension. Status LocalPlay check reads config only and never calls launch.
- Ticket Wanted 6 (reason codes verbatim, "same way ... ADR 0041") and Done-when integration test.
- Charter: LocalPlay execution stays behind `Features:LocalPlay`; nothing here widens it.

## Q8 — Missing library root status code (§2.3 status code)
Ruling: typed `LibraryRootMissingException` thrown by `FileSystemLibraryFolderDiscovery`; mapped to **409 Conflict**, ProblemDetails with `reason: library_root_missing`. The detail may name the configured path and must name the fix key `Library:RootPath`.
- Ticket Wanted 6 / Done-when ("returns library_root_missing, not a 500"); status code not in ticket, so ruled here.
- 409 = server state, not client input; matches ADR 0041 precedent (`provider_not_configured` -> 409).
- Path is not a secret; app is loopback-only (`README.md:254`, ticket Out of scope).

## Q3, Q9, Q10 — non-care rulings
- Q3: adopt default — separate `IStatusCheck` list that calls existing `IHealthCheck` instances where one fits; `/health/ready` registrations and tags untouched; a test pins the `/health/ready` names (ticket Open points, Wanted 7, Done-when 7). Interface in Api unless an Infrastructure implementation needs it lower; no new project or layer.
- Q9: adopt rec — readable = enumerate one entry; writable = create and delete a uniquely named temp file in the root, only when subtitle saving is on (ticket Wanted 2). Cleanup in `finally`.
- Q10: adopt rec — consumer off by config -> `off`, fix names the flag key; on -> reuse its in-process health check result as a cheap check (ticket Wanted 2/3).

## L6 / needs decision 1 — SystemProcessRunner tree-kill (§2.3 items 5, 6)
Ruling: moot, no edit. Tree-kill already exists, so Q6 stands unsoftened and `src/LamuFlix.Infrastructure/Thumbnails/SystemProcessRunner.cs` is not edited by DEV-560 (reuse only).
- recon-DEV-560 item 4: timeout/cancellation calls `KillTree(process)` (`SystemProcessRunner.cs:135-140`), which runs `process.Kill(entireProcessTree: true)` (`:229-236`).
- Q6 says reuse the existing launch path; §2.3 item 6 needs no ruling for a file that is not touched. If implementation finds it has to edit that file, that comes back to Patron.

## Gate 1 — gate1: provisional (Phase 2 step 7)
Ruling: gate1: provisional; no structural owner checkbox on the spec PR (only the ordinary owner merge).
- `/speckit-analyze` clean (note DEV-560, analyze round-3 verification: 20/20 FRs, critical 0); plan challenge adjudicated and frozen (`brief.md` 5.7, 5.8); `checklists/requirements.md` User-Visible Outcome items ticked.
- Open recon 5 closed: `IProcessRunner` and `SystemProcessRunner` are public (recon-DEV-560 items 4-5), so no visibility change to the Process.Start surface (§2.3 item 5); D18 adds one read method to the existing `IMovieRepository` port and D4 edits `HttpJsonConfiguration.cs`/`Program.cs` in place: edits, not rewrites, no new layer, dependency or schema (§2.3 items 1-3, 6).
- No ticket contradiction or constitution departure (`spec.md` Owner question: None; `brief.md` §2 Frozen scope), so neither §2.3 escalation applies.

## Gate 1 merge receipt (Phase B pickup)

- The DEV-560 task note records Spec Kit PR #527 merged at `82a96cd5`. The frozen plan's Verification Approach item 8 records ADR 0055 in that PR. This clears the ordinary owner Gate 1 recorded above.
