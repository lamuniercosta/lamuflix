# Run with Docker Compose

Copy `.env.example` to `.env` and replace its placeholders with local values. `.env` supplies the non-provider Compose values: Postgres and RabbitMQ container initialization credentials, an optional host library path, and the Ollama image/model/timing settings. `docker/api.settings.json` is the one API settings channel: it carries the database and RabbitMQ credentials (which must match `.env`) and the provider keys rendered below; subtitle acquisition is a separate per-host opt-in described in [Subtitles](subtitles.md). The secret-bearing JSON file is ignored by Git and excluded from the Docker build context. Never hand-edit it: render it with `scripts/New-ComposeApiSettings.ps1`, which reads the OMDb, TMDb, SubDL and OpenSubtitles keys from a dedicated test-key env file passed as the required `-SecretSourcePath` argument (never the home deployment secret source) and preserves the other settings already in the file.

```bash
cp .env.example .env
pwsh -NoProfile -File scripts/New-ComposeApiSettings.ps1 -SecretSourcePath <test-keys-file>
docker compose up -d --build
```

Applying changes to `docker/api.settings.json` requires recreating or restarting the API because some options are read at startup.

For a secret-free developer stack backed by checked-in responses, see [Shared service fakes and operator test modes](shared-service-fakes.md).

## Provider API keys

One app-wide `ProviderKeys:KeySet` selects which set of outside-service keys the API uses: `test` (the default) or `prod`. Test keys are for dev, Compose, seat runs, and live tests; prod keys live only in the home deployment secret source. `scripts/New-ComposeApiSettings.ps1` renders the mounted Compose JSON with `KeySet: test`; `scripts/home/New-HomeCluster.ps1` publishes the home `api-settings` Secret with `KeySet: prod`. As an operator rule, keep key *values* out of Compose `.env`, API environment variables, and any second Kubernetes Secret — only the `KeySet` selector itself may be overridden per process via the `ProviderKeys__KeySet` environment variable. That rule is policy, not an enforced block: standard .NET configuration binding still binds a provider key value from an environment variable when one is set (for example `Omdb__ApiKey`), so keeping those variables unset is what holds each provider key to exactly one location per run mode.

At startup the API logs one line per outside service naming the selected key set and whether its key is present, never the value, prefix, or hash. A development run configured with the `prod` set additionally logs a warning telling the operator to switch to the test set.

| Key set | OMDb | TMDb | OpenSubtitles | SubDL |
|---|---|---|---|---|
| `test` | `Omdb:ApiKey` via `dotnet user-secrets` for `dotnet run`, or `Omdb:ApiKey` in `docker/api.settings.json` rendered by `scripts/New-ComposeApiSettings.ps1` from a test-key env file passed as `-SecretSourcePath` | `Tmdb:Enabled` and `Tmdb:ApiKey` via `dotnet user-secrets`, or rendered into `docker/api.settings.json` the same way | `Subtitles:OpenSubtitles:ApiKey` via `dotnet user-secrets`, or `Subtitles:OpenSubtitles:ApiKey` rendered into `docker/api.settings.json` from the optional `OPENSUBTITLES_API_KEY` in the test-key file | the whole `Subtitles:SubDl` section via `dotnet user-secrets` (`appsettings.json` has no SubDL defaults), or `Subtitles:SubDl:ApiKey` and `Subtitles:SubDl:Enabled` rendered into `docker/api.settings.json` from the optional `SUBDL_API_KEY` in the test-key file |
| `prod` | `Omdb:ApiKey` in `appsettings.Production.json` inside the home `api-settings` Secret, rendered by `scripts/home/New-HomeCluster.ps1` from `OMDB_API_KEY` in the operator's external `secretSourcePath` file | `Tmdb:Enabled` and `Tmdb:ApiKey` in the same Secret, rendered from the optional `TMDB_API_KEY` in that file | `Subtitles:OpenSubtitles:ApiKey` in the same Secret, rendered from `OPENSUBTITLES_API_KEY` in that file | `Subtitles:SubDl:ApiKey` and `Subtitles:SubDl:Enabled` in the same Secret, rendered from the optional `SUBDL_API_KEY` in that file; absent or blank leaves SubDL off |

Obtain the test key separately from the prod key so the two sets stay independent:

- OMDb: request each key at [omdbapi.com/apikey.aspx](https://www.omdbapi.com/apikey.aspx) — one free key per signup email, 1,000 requests per day per key; higher limits via the paid Patreon tiers.
- TMDb: register each key under Settings → API at [themoviedb.org](https://www.themoviedb.org/settings/api), keeping the test key on a separate application entry from the prod key; the free tier covers non-commercial development use.
- OpenSubtitles: request the consumer key at [opensubtitles.com](https://www.opensubtitles.com/consumers) and pair it with an account login for the higher allowance. For Compose, put `OPENSUBTITLES_API_KEY` in the test-key file passed to `scripts/New-ComposeApiSettings.ps1`, which renders it into the ignored `docker/api.settings.json`; absent or blank keeps the existing value there. The download quota is per account, not per key: 5 downloads per day with the consumer key alone, 20 per day with a free account login, more with uploads or a VIP/pro package ([source](https://opensubtitles.tawk.help/article/about-the-api)). A second free account is not a sanctioned way to scale past the quota — buy VIP/pro when the home deployment needs more.
- SubDL: get the key from your account on [subdl.com](https://subdl.com). The other `Subtitles:SubDl` settings are listed in the README under SubDL subtitle acquisition.

Both Compose and home-generated settings default to `Tmdb:Enabled: true`. With TMDb enabled and an empty `Tmdb:ApiKey`, the app sends no TMDb request, but an OMDb miss becomes a retryable "provider unavailable" failure instead of a plain not-found. To use OMDb-only `NotFound` behavior, opt out with `Tmdb:Enabled: false` in the mounted settings JSON. Never echo or commit a key value. Each new subtitle provider ticket adds its own row to the table above, its own startup log line, and its own acquisition entry here.

Open http://localhost:3000. Compose always serves the committed `docker/sample-library` placeholders, read-only, and has no setting that points it at another folder: the real library is reachable only through the home cluster. For a test that needs real films with TMDb/OMDb pages and downloadable subtitles, build the disposable test library with `scripts/Get-TestLibrary.ps1` (manifest in `docker/test-library/`, media kept outside git) and mount it with an extra `-f` override file that replaces the `/media/library` volume and sets `Subtitles__SaveEnabled` and `Subtitles__PreferredLanguages__0`, because the base mount is read-only. Imports take the movie folder name relative to the library root (for example `2 Days in New York[2012]`), and full paths still work.

The header's `Bulk import` action lists every folder under the root that is not yet imported, plus a loose video file sitting directly in the root, and imports the selection or all of it in one pass; already-imported folders are skipped, so repeating the pass is safe. It is backed by `GET /api/movies/import/candidates` (`newFolders`) and `POST /api/movies/import/library` (`folders`, `retryFailed`), which returns `imported`, `skipped`, `retried` counts and per-folder `failures` with a closed reason code (`folder-not-found`, `no-video`, `invalid-folder`, `import-failed`) — one folder never aborts the rest. `retryFailed` also requeues movies stranded in Failed enrichment. `POST /api/movies/import` remains the single-folder call.

Compose pins `Library__RootPath` to `/media/library` for the `api` and `api-fakes` services, so a stale `Library:RootPath` in `docker/api.settings.json` cannot break startup. Add the old mount to `Library:LegacyRootPaths` when an existing catalog was seeded from a different location. On an existing catalog, stop the API before upgrading and read [Operating a library-relative upgrade](library-relative-upgrade.md) first.

## TMDb collection membership

TMDb supplements an OMDb hit with keywords, full cast, and collection membership, so the library's Collection filter needs a TMDb API key. Compose defaults to `Tmdb:Enabled: true` and reads the key from the ignored `docker/api.settings.json`, mounted read-only at `/app/appsettings.Production.json`; that file is rendered from a dedicated test-key env file by `scripts/New-ComposeApiSettings.ps1`:

```json
"Tmdb": {
  "Enabled": true,
  "ApiKey": ""
}
```

Provision the key through a dedicated test-key env file (never the home deployment secret source) and re-render the ignored settings file (never the tracked example): put `TMDB_API_KEY` in the test-key file and run `pwsh -NoProfile -File scripts/New-ComposeApiSettings.ps1 -SecretSourcePath <test-keys-file>`. A missing or blank `TMDB_API_KEY` renders an explicit empty `Tmdb:ApiKey`, matching the home setup. Without a key, either supply one or set `Enabled` to `false` in the rendered file to opt out; do not echo secret values in logs or commands. Recreate the API (`docker compose up -d`) after rendering so the new values take effect. Keep the effective enablement and key stable through the rollout and verify enrichment after it completes.

**Cutover for an existing Compose stack.** Re-render the mounted JSON from the dedicated test-key file with the effective TMDb enablement and key (or the intended opt-out) *before* recreating the API. Verify enrichment, then remove the obsolete `TMDB_ENABLED` / `TMDB_API_KEY` lines from the ignored local `.env`. Retain the prior `.env` inputs until verification succeeds so they remain available for rollback; never copy their values into Git. Fresh setups need no `.env` TMDb lines. Outside Compose, `appsettings.json` keeps `Tmdb:Enabled: false`, so a plain `dotnet run` only calls TMDb after you opt in through the user-secrets channel above.

