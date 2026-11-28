# Research: DEV-560 Status page

**Date**: 2026-11-28  
**Sources**: `brief.md` §6.1; Maestri note `recon-DEV-560`; ticket DEV-560. Quill records facts; invents no rulings.

## R1 — Persisted subtitle quota / outcome data (brief §6.1 item 1)

- **Decision**: Use a per-process in-memory last-result recorder in Api for the subtitles status check.
- **Rationale**: `recon-DEV-560` — persisted subtitle quota/outcome data was not found in the acquisition path. `SubtitleCandidateBinder` keeps bindings in a process-local `Dictionary`; quota is `LastKnownQuota` on that binding; provider search returns unknown quota and downloads return observed quota with the response; outcome telemetry is in-process metrics, not shown as persisted. Brief Q4 already prefers persisted ADR 0041 data **if** present; otherwise the in-memory recorder is allowed.
- **Alternatives considered**: Persist a new table/column — rejected by Q4 (no schema change) and unnecessary given recon.

## R2 — Existing ffmpeg / process runner (brief §6.1 item 2)

- **Decision**: Reuse `IProcessRunner` / `SystemProcessRunner` for the ffmpeg live check under Q6 constraints.
- **Rationale**: `recon-DEV-560` — `FfmpegThumbnailGenerator` already depends on `IProcessRunner` for ffprobe/ffmpeg; `SystemProcessRunner` redirects output with `UseShellExecute=false`. Brief Q6 requires reuse when a path exists; no new dependency.
- **Alternatives considered**: Direct `Process.Start` in the status check — rejected by Q6 reuse rule and charter Process.Start confinement.

## R3 — OpenSubtitles account / info endpoint (brief §6.1 item 3)

- **Decision**: Subtitle **live** part is last-result only (no live OpenSubtitles HTTP call for status).
- **Rationale**: `recon-DEV-560` — adapter declares only search and download paths; no non-download account/info endpoint exists to reuse. Brief Q5: live call only to an account/info endpoint the adapter already supports; **otherwise last result only**. Never download.
- **Alternatives considered**: Adding a new OpenSubtitles `/info` or `/me` client call — out of scope (would expand adapter surface beyond brief); inventing a live probe that hits search — risks quota/behaviour outside the ruling.

## R4 — `MapApiEndpoints` wiring location (brief §6.1 item 4)

- **Decision**: Add the status endpoint mapping inside the existing `MapApiEndpoints` chain in `src/LamuFlix.Api/Endpoints/ApiEndpoints.cs` (invoked from `Program.cs`).
- **Rationale**: `recon-DEV-560` — ticket's `Endpoints/Extensions.cs` is not found; `ApiEndpoints.cs:6-26` is the map site; `Program.cs:105-106` invokes it. Brief §5.1: wire where the other API endpoints are mapped.
- **Alternatives considered**: New top-level extension file outside `MapApiEndpoints` — would fight the existing composition without a Patron ruling.

## R5 — ADR number

- **Decision**: Keel drafts ADR **0055** in the Spec Kit PR (brief Q12 / §5.5.6; note `DEV-560` claims 0055). Quill does not write ADRs.
- **Rationale**: Bernstein/Conductor claimed number **0055**. Earlier recon ceiling `0052` was factual only.
- **Alternatives considered**: Quill inventing a number — forbidden; deferring ADR to delivery PR — contradicts brief §5.5.6.

## R6 — DEV-547 / DEV-548 fields on Status DTO

- **Decision**: Omit version/commit and key-set name fields unless Phase B pickup finds them merged; no placeholder fields if out (`brief.md` §2 / Q2).
- **Rationale**: Grill ruling; Phase B drift check decides.
- **Alternatives considered**: Shipping empty optional fields as placeholders — explicitly rejected by brief Frozen scope.

## R7 — Subtitle recorder hook file (analyze fix round 1 item 6)

- **Decision**: Hook the Api in-memory last-result recorder from `src/LamuFlix.Api/Endpoints/SubtitleEndpoints.cs` (search `GET /movies/{id}/subtitles/search`; download `POST /movies/{id}/subtitles/download`).
- **Rationale**: `recon-DEV-560` Quill fix-round endpoint recon — both routes live in that Api file; the recorder lives in Api, so the hook cannot sit in Core (`DownloadSubtitleCommandHandler`).
- **Alternatives considered**: Hooking Core handlers — rejected (Core must not reference Api).

## R8 — Bulk-import OpenAPI metadata file (analyze fix round 1 item 8)

- **Decision**: Name `src/LamuFlix.Api/Endpoints/BulkImportEndpoints.cs` (`POST /movies/import/library`, already `ProducesProblem(400)` / `ProducesProblem(422)`) for any required `.ProducesProblem(409)` / outside-ticket metadata edit.
- **Rationale**: `recon-DEV-560` Quill fix-round endpoint recon.
- **Alternatives considered**: Leaving the path unnamed until implement time — rejected by analyze item 8.
