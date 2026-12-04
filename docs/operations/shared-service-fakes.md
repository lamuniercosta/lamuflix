# Shared service fakes and operator test modes

DEV-549 keeps one scrubbed WireMock JSON response set per outside service under `tests/fakes/`. Both the WireMock integration-test host and `web/e2e/stub.mjs` load the same checked-in files; web unit tests keep their MSW handlers, and production Compose / home Kubernetes keep their live configuration.

| Folder | Covers | Credential-only query exclusion |
|---|---|---|
| `tests/fakes/omdb/` | Full OMDb search/title response set | `apikey` |
| `tests/fakes/tmdb/` | Canonical TMDb movie-search success | `api_key` |
| `tests/fakes/opensubtitles/` | Canonical subtitle search and one download | none (the key travels in the `Api-Key` header) |
| `tests/fakes/ollama/` | Canned `/api/embed` response for fake/e2e only | none |

Mappings use only `method`, `path` or `urlPath`, functional query parameters, `status`, `headers`, and `jsonBody` or `bodyFileName` (a body file in the same service folder). Both readers ignore only the credential-only parameter listed above, so an alternate synthetic credential still matches; an unsupported matcher or field fails with the mapping named instead of being skipped. Faults, malformed bodies and stub control routes stay in their existing host. The canned Ollama body never replaces the real [opt-in real-model test](ollama-embeddings.md#opt-in-real-model-test).

## Record and scrub a response

1. Hold any test key in your ignored test-key file or process environment: `OMDB_API_KEY`, `TMDB_API_KEY`, `OPENSUBTITLES_API_KEY`, or `SUBDL_API_KEY` for Compose settings rendering; `LAMUFLIX_TEST_OMDB_API_KEY`, `LAMUFLIX_TEST_TMDB_API_KEY`, or `LAMUFLIX_TEST_OPENSUBTITLES_API_KEY` for Live smokes below. Never write a value into a tracked file.
2. Capture one response, then save only the mapping and optional detached body under `tests/fakes/<service>/mappings/` and `tests/fakes/<service>/bodies/`. Replace credential values with the non-secret `fake-key` placeholder and strip account names, download links and tokens. Credential-only query values are excluded from matching, not copied into fixtures.
3. Before staging, run the repository's existing gitleaks rules over `tests/fakes/` and do a manual review for account data; record only redacted outcomes. The delivery head must also carry the hosted gitleaks result from `.github/workflows/gitleaks.yml`.

## Fake mode with Compose

The fixture host is a fakes-only `service-fakes` Node container; `api-fakes` depends on its readiness. It runs the same preflight that the fake API settings use and exposes readiness only after every configured provider endpoint and nonempty mapping set is valid. Missing fixture bind, empty required mappings, or an invalid/missing provider endpoint stops the launch and names the provider or host; there is no live fallback.

`docker/api.settings.fakes.json` is checked in, secret-free, and mounted read-only at `/app/appsettings.Production.json` only for the `api-fakes` service. The git-ignored live `docker/api.settings.json` is not used. Set the Compose operator channel (`POSTGRES_USER`, `POSTGRES_PASSWORD`, `RABBITMQ_USER`, `RABBITMQ_PASSWORD`) to the fake values in that JSON so the shared Postgres and RabbitMQ containers initialize consistently. Provide a local TLS certificate/key pair for `service-fakes` (with `service-fakes` in its SAN) through `LAMUFLIX_FAKE_TLS_CERT_FILE` and `LAMUFLIX_FAKE_TLS_KEY_FILE`; when unset, Compose falls back to `web/e2e/.runtime/tls/cert.pem` and `key.pem`, so regenerate that ignored pair with the fake host in its SAN before relying on the default. Keep the pair out of Git.

```bash
docker compose --profile fakes up -d --build api-fakes web-fakes
docker compose --profile fakes ps
docker compose logs service-fakes          # look for fakes-preflight status ok
docker compose --profile fakes down
```

The documented target names only the fake app, the web app and their dependencies; omitting the profile keeps the normal live-configured stack. Subtitle search and download need a writable library mount, so `api-fakes` mounts `${LIBRARY_PATH:-./docker/sample-library}` read-write while the normal `api` service keeps its read-only mount.

## Fake mode with AppHost

The Development-default `UseServiceFakes` switch starts the same `stub.mjs` / `tests/fakes` fixture container through core `AddContainer` and injects only fake URLs and `fake-key` placeholders. When the variable is unset, the switch is on in Development and off elsewhere; set it explicitly to choose the mode. Certificate, key and library path come from the local environment, not from a tracked file.

```powershell
$env:UseServiceFakes = 'true'
$env:LAMUFLIX_FAKE_TLS_CERT_FILE = '<ignored local cert with a localhost SAN>'
$env:LAMUFLIX_FAKE_TLS_KEY_FILE = '<ignored local key>'
# Optional: $env:LAMUFLIX_FAKE_LIBRARY_PATH = '<absolute library path>'
dotnet run --project src/LamuFlix.AppHost
# Set UseServiceFakes='false' for the normal AppHost wiring.
```

The SPA is at `http://localhost:5173`. AppHost resolves its own local endpoints on `service-fakes`; missing fixture files, certificate, key, or endpoint wiring fail startup naming `service-fakes`, independently of the Compose readiness proof.

## Shared infrastructure, state and destinations

- Compose fake and live app services use the same `postgres` and `rabbitmq` containers and their named volumes. They are different views of one catalog and broker state, not separate stacks.
- `web-fakes` publishes host port `3000`, the same port as the normal `web` service; AppHost fake and normal runs both use `5173`. Live and fake variants cannot hold those ports at the same time — stop one before starting the other.
- Outbound provider destinations under Compose fake mode are named by `docker/api.settings.fakes.json`: `https://service-fakes:18443/` for OMDb, TMDb, OpenSubtitles and Ollama. AppHost instead injects the local endpoints of the `service-fakes` resource. API logs for a fake run should name only that fixture endpoint, with zero outside provider hosts; the stub logs the preflight outcome and unexpected provider requests.
- No provider URLs or keys are passed through Compose environment variables, and no git-ignored live settings are rendered or mounted in fake mode.

## Opt-in Live and Ollama runs

Live search smokes are search-only and independent. Each uses a fresh guarded client with one immutable provider-host allowance, reads its key from process environment, and skips with the variable name when that key is absent; an absent key is a skip, never a pass. No login, download or quota-spending call is made, and CI receives no keys.

```powershell
$env:LAMUFLIX_TEST_OMDB_API_KEY = '<local test key>'
$env:LAMUFLIX_TEST_TMDB_API_KEY = '<local test key>'
$env:LAMUFLIX_TEST_OPENSUBTITLES_API_KEY = '<local test key>'
try {
    dotnet test tests/LamuFlix.IntegrationTests/LamuFlix.IntegrationTests.csproj --filter "Category=Live" --blame-hang --blame-hang-timeout 10m
} finally {
    Remove-Item Env:LAMUFLIX_TEST_OMDB_API_KEY, Env:LAMUFLIX_TEST_TMDB_API_KEY, Env:LAMUFLIX_TEST_OPENSUBTITLES_API_KEY -ErrorAction SilentlyContinue
}
```

The real-model Ollama opt-in stays separate from Live and uses the pinned image in the [Ollama settings table](ollama-embeddings.md#ollama-embedding-model); see [Opt-in real-model test](ollama-embeddings.md#opt-in-real-model-test) for its command.

## Operator walkthrough (SC-007)

1. Stop any live Compose stack, AppHost or daily-driver process holding `3000` or `5173`. Keep keys in your ignored channels only.
2. Find the response you need in `tests/fakes/<service>/`; to add or refresh one, follow [Record and scrub a response](#record-and-scrub-a-response) before staging anything.
3. Launch the fake stack with the [Compose command](#fake-mode-with-compose) or the [AppHost switch](#fake-mode-with-apphost). Check `fakes-preflight status ok` before using the app.
4. Browse the library, search subtitles and download one subtitle. Confirm API destinations stay on the named fixture endpoint with zero outside hosts, then stop the stack (`docker compose --profile fakes down` or the AppHost process).
5. If you need a real provider or embedding check, run [Live and Ollama opt-ins](#opt-in-live-and-ollama-runs) with process-env keys, then remove those variables from the shell.

