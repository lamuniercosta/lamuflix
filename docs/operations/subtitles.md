# Subtitles

Subtitle handling has two modes, and the default is the read-only one. Serving an existing subtitle is separate from acquiring a new one: nothing in ordinary playback or streaming ever calls a subtitle provider.

**Read-only demo (default).** `docker/api.settings.example.json` ships `Subtitles:SaveEnabled: false`, an empty `Subtitles:PreferredLanguages` array, and a placeholder-only `Subtitles:OpenSubtitles` section with an empty `ApiKey`, so the plain stack starts with acquisition disabled and unconfigured. `Subtitles:OpenSubtitles:Enabled` defaults to `true`, `Subtitles:OpenSubtitles:MinimumRequestGap` defaults to `00:00:00`, and `Subtitles:OpenSubtitles:AllowPlainHttp` defaults to `false`; none of those defaults supplies the missing credential or timing bounds. Missing or invalid acquisition settings never block startup and never block existing-track serving. The Compose library mount stays read-only (`${LIBRARY_PATH:-./docker/sample-library}:/media/library:ro`), which is exactly what the demo needs:

| Endpoint | Behavior in the demo |
|---|---|
| `GET /api/movies/{id}/subtitles` | Lists the sidecar tracks discovered for the movie. |
| `GET /api/movies/{id}/subtitles/{trackId}/content` | Serves one track converted to WebVTT. |
| `GET /api/movies/{id}/subtitles/{trackId}/timing` | Reports the measured subtitle delay for one track: `measuring`, `measured` (with `delayMs` to add to every cue), or `unclear`. The first request starts a background measurement and answers `measuring`. |
| `GET /api/subtitles/languages` | Lists the supported languages with the configured preferences first. Needs no provider key. |
| `GET /api/movies/{id}/subtitles/search` | Searches the provider for ranked candidates in one language. In the demo it answers `409` because the provider is unconfigured; a read-only library still searches. |
| `POST /api/movies/{id}/subtitles/download` | Saves one chosen candidate into the movie `Subs` folder. In the demo it answers `409` because saving is disabled and the provider is unconfigured. |
| `GET /api/movies/{id}/subtitles/sidecar` | Serves an existing exact-basename `.srt` beside the primary video as `application/x-subrip`, byte-for-byte, with `X-Content-Type-Options: nosniff` and an attachment `Content-Disposition`. This path makes no provider traffic and needs no API key. |

So a library that already has `Film.srt` next to `Film.mkv` needs no configuration at all: serving works with no acquisition settings present.

**Writable daily-driver (opt-in).** Explicit acquisition is enabled deliberately, per host, in the **Api local settings channel** (user secrets or an ignored local settings file) — never in a tracked file. Provision in this order:

1. `Subtitles:SaveEnabled` is `true`.
2. `Subtitles:PreferredLanguages` lists the language codes you accept, in priority order. Selection never leaves this list.
3. `Subtitles:ProviderOrder` lists registered provider names in the order you want them searched; omitted registered names are appended in registration order. Unknown or duplicate names log a safe warning and are ignored, first occurrence wins. Leave the key unset to use registration order.
4. The `Subtitles:OpenSubtitles` section is complete and valid: `Enabled`, `ApiKey` (secret), `BaseUrl`, `UserAgent`, `DownloadAllowedHosts`, `DownloadLinkHost`, `MaxDownloadBytes`, `RequestTimeout`, and `MinimumRequestGap` (see the ranges below).
5. The library the Api reads is writable by the Api process.

```powershell
# Api local settings channel: user secrets, never committed
dotnet user-secrets set "Subtitles:SaveEnabled" "true" --project src/LamuFlix.Api
dotnet user-secrets set "Subtitles:PreferredLanguages:0" "<primary language code>" --project src/LamuFlix.Api
dotnet user-secrets set "Subtitles:PreferredLanguages:1" "<fallback language code>" --project src/LamuFlix.Api
dotnet user-secrets set "Subtitles:ProviderOrder:0" "OpenSubtitles" --project src/LamuFlix.Api
dotnet user-secrets set "Subtitles:OpenSubtitles:Enabled" "true" --project src/LamuFlix.Api
dotnet user-secrets set "Subtitles:OpenSubtitles:ApiKey" "<your provider API key>" --project src/LamuFlix.Api
dotnet user-secrets set "Subtitles:OpenSubtitles:BaseUrl" "<provider https base URL>" --project src/LamuFlix.Api
dotnet user-secrets set "Subtitles:OpenSubtitles:UserAgent" "<your-application>/<version>" --project src/LamuFlix.Api
dotnet user-secrets set "Subtitles:OpenSubtitles:DownloadAllowedHosts:0" "<allowed download host>" --project src/LamuFlix.Api
dotnet user-secrets set "Subtitles:OpenSubtitles:DownloadLinkHost" "<bare link host from the allowlist>" --project src/LamuFlix.Api
dotnet user-secrets set "Subtitles:OpenSubtitles:MaxDownloadBytes" "<byte ceiling you accept>" --project src/LamuFlix.Api
dotnet user-secrets set "Subtitles:OpenSubtitles:RequestTimeout" "<timeout, e.g. HH:MM:SS>" --project src/LamuFlix.Api
dotnet user-secrets set "Subtitles:OpenSubtitles:MinimumRequestGap" "<gap, e.g. 00:00:00.200>" --project src/LamuFlix.Api
```

- **Valid ranges.** `Enabled` is a boolean and defaults to `true` (`false` skips that provider before I/O and reports `off`/`off`). `ApiKey` and `UserAgent` must be non-blank. `BaseUrl` must be an absolute HTTPS URL for OpenSubtitles. `DownloadAllowedHosts` must list at least one non-blank host, and `DownloadLinkHost` must be a bare host included in that list. `MaxDownloadBytes` must be greater than zero and `RequestTimeout` greater than `00:00:00`. `MinimumRequestGap` must be zero or greater; its default is `00:00:00` and no positive safety value is invented. `AllowPlainHttp` is a boolean defaulting to `false`. The credential-free plain-HTTP path requires **both** an adapter declaration that it needs no credentials and an explicit `AllowPlainHttp` opt-in; credentials or login configuration refuse plaintext. OpenSubtitles remains HTTPS-only, so leave `AllowPlainHttp` at `false` there.
- **No guessed numeric defaults.** Every acquisition bound above is yours to state; the app ships no fallback for `MaxDownloadBytes` or `RequestTimeout`, and an incomplete or invalid set keeps acquisition off with a `409` instead of failing startup.
- **Host continuity under the ValidateOnStart exception.** Acquisition settings are validated provider-locally and never abort host startup. A missing key or invalid `RequestTimeout` / `MinimumRequestGap` classifies that provider `off` with reason `provider_not_configured` and zero calls to it; an unsafe `BaseUrl` marks it `unusable` with reason `unsafe_base_url` and logs a redacted warning containing only the provider name and that code. The API, `/health/live`, and existing local-track routes keep working. Search returns `409` only when no enabled provider is usable; with a usable sibling, skipped providers appear as ordered `providers` outcomes instead. Download validates only the bound provider, after the read-only library check, and keeps the existing ProblemDetails shape without `providers`.
- **`BaseUrl` must be HTTPS** with no plaintext exception. `DownloadAllowedHosts` is an explicit allowlist: a download URL outside it, or any redirect, is refused without contacting the destination.
- **Writable library.** The daily-driver entrypoint runs the Api as a host process, so writeability is a property of `Library:RootPath` and the account running the Api — grant the Api process write permission on that folder. The daily-driver Compose file contains only Postgres and RabbitMQ and mounts no library; the read-only `:ro` bind mount belongs to the full Compose stack and is not the writable setup.
- **Secrets stay local.** Put the API key and any machine-specific path only in the Api local settings channel. Never commit credentials or absolute library paths to `docker/api.settings.example.json`, `.env.example`, or any other tracked file.
- **What a save looks like.** On success a language-tagged sidecar appears in the movie's `Subs` folder (`Film.mkv` → `Subs/Film.pt-BR.srt`, the names BS Player autodetects) and `POST /api/movies/{id}/subtitles/download` answers `201` with the created track and the provider quota. A colliding name is never overwritten.
- **The optional-provider health check** stays Healthy in both modes. It reports one ordered row per configured provider (`providerId`, `enabled`, `configured`, `lastState`, `lastReason`, `lastObservedAtUtc`) from process-local search observations; unobserved rows have no last outcome. It makes no network or quota calls, never exposes credentials or raw errors, is not part of `/health/live`, and never turns readiness Unhealthy for an off or failed provider (non-readiness checks are at most Degraded). A green health check therefore never proves the provider is reachable.
- **Automatic timing.** The timing route measures a constant offset between a subtitle file and the movie: it samples five 240-second windows (at 10, 28, 46, 64, 82 % of the duration), preferring a non-forced embedded text subtitle track and falling back to sound level when that is not clear. Movies under 30 minutes, and any measurement that fails or is not clear, answer `unclear` with `delayMs` 0 — never an error response — and the player keeps the existing manual delay. One measurement runs at a time; each movie-and-subtitle pair is measured once per file version, and results are kept as small JSON files under the stream conversion scratch directory (`<StreamConversion:ScratchDirectory>\subtitle-timing`), which startup cleanup and the scratch size limit do not delete. A newly downloaded subtitle starts its measurement automatically. Measurements are started with fully qualified paths resolved inside the authorized library root. Subtitle files are never changed. In the home cluster the folder is on its own claim, so results survive a deploy; elsewhere they last as long as the container or folder.
