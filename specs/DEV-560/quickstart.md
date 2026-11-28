# Quickstart / verification: DEV-560 Status page

**Date**: 2026-11-28  
**Purpose**: Operator and implementer path to prove Done when. Not a new runtime dependency.

## Prerequisites

- Worktree Build branch after Gate 1 merge of Spec Kit artifacts.
- Compose or home stack with API + web.
- No requirement for ffmpeg on the CI agent (use fake process runner / missing path / `Enabled=false` in tests).

## Local verification sequence

1. **Reason codes**  
   - Integration: LocalPlay off → 403 `local_play_disabled`; refused origin → 403 `local_play_not_local`.  
   - Integration: missing `Library:RootPath` → bulk import 409 `library_root_missing`.  
   - Web: two LocalPlay texts + reasonless fallback; bulk-import missing-root copy.

2. **Cheap status**  
   - `GET /api/status` → 200, twelve checks, secret-free.  
   - Fail-closed outbound HTTP → still 200, zero outside calls.  
   - `/health/ready` pin test green; `/health/live` unchanged.

3. **Live status**  
   - `POST /api/status/live` → 200; WireMock shows no OMDb title and no OpenSubtitles download.  
   - Timeout stub → that check `failing` with timeout named; others still return.  
   - ffmpeg: Enabled=false → `off`, zero process starts.

4. **Web + e2e**  
   - Open `/status` via nav "Status"; checks listed; sort order; "Run live checks" calls POST.  
   - Playwright: open `/status`, assert checks listed (`SMOKE-001` / bar 8).

5. **Gates**  
   - Roslyn, complexity ≤15 then refactor 6, InspectCode, `dotnet format --verify-no-changes`, `dotnet test`.  
   - OpenAPI→TS drift; vocabulary; web lint/typecheck/test.  
   - Mutation ≥ 80% on changed backend.

6. **Spec Kit PR / PR-time**  
   - ADR **0055** present in the Spec Kit PR (Keel; `brief.md` §5.5.6).  
   - Home-cluster screenshot of Status with real settings (delivery PR-time).

## Smoke (Compose)

See `spec.md` SMOKE-001–SMOKE-004.
