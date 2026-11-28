# DEV-560 grill questions (Keel, cap 12)

Each answer: ruling + cited basis (ticket line, PRODUCT.md, constitution, ADR, or practice).
Charter §2.3 items (Q1, Q2, Q5, Q6, Q7, Q8) need an explicit cited ruling recorded in specs/DEV-560/CONCLUSIONS.md.
Taste items (Q11, Q12) also go into specs/DEV-560/ASSUMPTIONS.md tagged [assumed].
Keel recommendation follows each question.

Q1 (§2.3 public API) Route and live-check trigger. Ticket open point default `GET /api/status`. How are live checks invoked: `GET /api/status?live=true`, or a separate `POST /api/status/live`?
  Rec: `GET /api/status` (cheap) and `POST /api/status/live` (live; POST because it calls outside services and is not cacheable). Both 200 on success, whatever check states are.

Q2 (§2.3 DTO) Response field set. Ticket Wanted 1: name, state (ok|warning|failing|off), summary, fix. Is the envelope `{ checks: StatusCheck[], checkedAt }` plus `kind` (cheap|live) per check, and `lastResultAt` (nullable) for last-known results? Version/commit (DEV-547) and key-set name (DEV-548): include only if merged at Phase B pickup, else out of scope here (ticket says "once ... has merged").
  Rec: yes as written; state as a string enum in OpenAPI; DEV-547/548 fields deferred unless merged at pickup (Phase B drift check decides).

Q3 Check source. Ticket open point default: a separate status check list calling existing IHealthCheck instances where one fits; `/health/ready` registrations and tags untouched.
  Rec: adopt the default; one `IStatusCheck` interface in Api (or Infrastructure) with one implementation per ticket check; a test pins `/health/ready` check names (Done-when 7).

Q4 "Last lookup result" for OMDb/TMDb/subtitles. Enrichment runs in the Worker, the status endpoint in the Api. Source of last-result without a schema change?
  Rec: read existing persisted enrichment/subtitle outcome data if it exists; otherwise per-process in-memory recorder in the Api only, and the check reports "no result recorded yet" as `warning`-free `ok/off` summary. No new table (care item 3). If Patron cannot rule without the fact, answer `needs recon` and Keel forwards it.

Q5 (§2.3 quota/outside calls) Live check per provider without metered quota.
  Rec: OMDb: no live call, last result + time (ticket default). TMDb: live call to a non-title config endpoint with short timeout. OpenSubtitles: no download; live call only to a non-quota endpoint, else last result only. Ollama: reachability + one embed call on the configured model. RabbitMQ/Postgres: reuse existing health checks. Timeout per live check 5 s, run in parallel.

Q6 (§2.3 Process.Start) ffmpeg "whether the binary starts". Is starting `{Thumbnails:FfmpegPath} -version` allowed, and in which kind?
  Rec: live check only (never on page load); fixed argument `-version`, no shell, path from options only, 5 s timeout, kill on timeout; reuse the existing ffmpeg process runner if one exists. Cheap check reports on/off and configured path only. When `Thumbnails:Enabled` is false: state `off`, no process started.

Q7 (§2.3 Features:LocalPlay + API) LocalPlay 403 reasons. Ticket Wanted 6: reason codes `local_play_disabled` / `local_play_not_local` "in the same way subtitle problems carry reasons (ADR 0041)".
  Rec: keep 403 and the gate itself unchanged; carry the reason on `FeatureDisabledException` (reason enum/property) set by `DisabledMediaPlayerLauncher` and `PlayRequestBoundary`; `GlobalExceptionHandler` emits the ADR 0041 problem `reason` extension. Status LocalPlay check: on/off from config only; never calls launch.

Q8 (§2.3 API status code) Missing library root problem. Ticket: reason `library_root_missing`, not 500. Status code?
  Rec: typed `LibraryRootMissingException` from `FileSystemLibraryFolderDiscovery`; mapped to 409 Conflict with ADR 0041 reason shape (server state, not client input). Detail must not echo the absolute path? Rec: path may be shown (loopback-only owner app) — Patron rule.

Q9 Library folder checks. Ticket: configured, exists, readable, writable when subtitle saving is on. Writable probe method?
  Rec: cheap check; readable = enumerate one entry; writable = create and delete a uniquely named temp file in the root, only when subtitle saving is on.

Q10 Consumers/outbox when switched off. Ticket: state `off`.
  Rec: consumer disabled by config -> `off` with fix naming the flag key; enabled -> reuse its health check result as cheap check (it reads in-process state, no outside call). Confirm these are cheap, not live.

Q11 (taste) Page route, nav label, sort. Rec: route `/status`, nav label "Status", sort failing, warning, off, ok, then ticket order within a state; "Run live checks" button label verbatim from ticket.

Q12 (scope/size) ADR and test placement. Rec: one ADR (status checks + reason codes on LocalPlay/library root, extending ADR 0041); Status-page e2e in existing Playwright suite; home-cluster screenshot is a PR-time owner/Conductor step, not a task gate.
