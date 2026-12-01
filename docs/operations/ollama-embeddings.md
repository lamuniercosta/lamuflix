# Ollama embedding model

Compose provisions Ollama with the embedding model the API needs for semantic search. `docker compose up` starts two Ollama services ([ADR-0025](../adr/ADR-0025-isolated-ollama-test.md)):

- `ollama` - the server, pinned by digest in `OLLAMA_IMAGE`, serving on the Compose network only. No host port is published.
- `ollama-model-init` - a one-shot initializer that pulls `OLLAMA_EMBEDDING_MODEL` (default `all-minilm`, which produces 384-dimensional vectors) and exits `0` only when the model is available.

Both share the named volume `ollama-models`, so a downloaded model survives `docker compose down` and restarts without re-downloading. Only a first run (or a removed volume) downloads the model; expect that first pull to take longer than a normal start.

**Health and readiness.** The `ollama` health check is model-aware: it reports healthy only when the server answers *and* the selected model is present (`ollama show "$OLLAMA_EMBEDDING_MODEL"`). The initializer starts as soon as the container is started (`service_started`), never waits for model-aware health before pulling, and enforces finite budgets while it does its own readiness wait and pull.

**Ollama does block Api boot.** The Api runs a real embedding startup validation before it binds its HTTP listener: it requests one finite 384-dimension embedding and, when the probe fails, logs the failure and exits instead of serving. On the first run, or after the `ollama-models` volume is removed, a slow model download therefore keeps the Api from starting until the model is available — start the initializer first (`docker compose up -d ollama ollama-model-init`) and wait for it to exit `0`. `/health/ready` covers readiness-tagged checks such as the database and broker; it is not the Ollama probe, so a green `/health/ready` never proves embeddings work.

**Settings.** All Ollama settings are non-secret and live in `.env` (see `.env.example`):

| Variable | Default | Meaning |
|---|---|---|
| `OLLAMA_IMAGE` | pinned `ollama/ollama:0.40.13@sha256:b2f0122c476bc9fe7ce679d8bb4bd555351e25e2554eefb156f61cb0a89cf429` | Image digest shared by both services and the opt-in test |
| `OLLAMA_EMBEDDING_MODEL` | `all-minilm` | Model pulled by the initializer; must produce 384 dimensions |
| `OLLAMA_READY_TIMEOUT_SECONDS` | `120` | Initializer budget for server readiness |
| `OLLAMA_PULL_TIMEOUT_SECONDS` | `900` | Initializer budget for the model pull |
| `OLLAMA_POLL_INTERVAL_SECONDS` | `2` | Initializer readiness poll interval |

Keep `OLLAMA_IMAGE` in sync between `docker-compose.yml`, `.env.example`, `tests/LamuFlix.IntegrationTests/OllamaFixture.cs`, and this table when upgrading. The home overlay supplies the same digest to the unpinned base image in `deploy/k8s/base`; those pin definitions are not changed here.

**Failure diagnosis.** A failed or interrupted initialization never reports model-ready health:

```bash
docker compose ps ollama ollama-model-init          # init should exit 0; ollama healthy
docker compose logs ollama-model-init               # explicit wait/pull failure reason
docker compose exec ollama ollama list              # confirm the model is present
```

The initializer exits non-zero with an actionable message when the model variable is empty, the server is not ready within `OLLAMA_READY_TIMEOUT_SECONDS`, or the pull exceeds `OLLAMA_PULL_TIMEOUT_SECONDS`. Re-run it with `docker compose up ollama-model-init --force-recreate`; to start from empty storage, remove the volume with `docker compose down -v`.

## Opt-in real-model test

The real-model proof runs through the DEV-412 embedding adapter against an isolated Testcontainers Ollama instance with fresh storage. It is tagged `Category=OllamaIntegration` and is skipped unless `LAMUFLIX_RUN_OLLAMA_TESTS=1` is set *before* any container is created, so plain `dotnet test` and default CI never start Ollama or download a model. With the opt-in set, Docker or model failures fail the test instead of skipping it:

```powershell
$env:LAMUFLIX_RUN_OLLAMA_TESTS = '1'
try {
    dotnet test tests/LamuFlix.IntegrationTests/LamuFlix.IntegrationTests.csproj --filter "Category=OllamaIntegration" --blame-hang --blame-hang-timeout 10m
} finally {
    Remove-Item Env:LAMUFLIX_RUN_OLLAMA_TESTS -ErrorAction SilentlyContinue
}
```

`OllamaFixture` pulls the same `0.40.13` pin listed in the settings table, so the opt-in proof also detects pin drift. CI excludes the category with `--filter "Category!=OllamaIntegration"` and sets no opt-in variable.

## Hung-test guard

Every test project picks up `tests/LamuFlix.runsettings` via `RunSettingsFilePath` in `Directory.Build.props`, so plain `dotnet test` runs with the blame hang collector: a test that makes no progress for 10 minutes aborts the run, names the hung test, and leaves a mini dump plus `Sequence.xml` under `TestResults`. The slowest integration test stays well under the timeout, and `--filter "Category!=OllamaIntegration"` keeps working alongside the settings file. CI uploads `**/TestResults/**/*` as the `hang-dumps` artifact when the test step fails.

To override the timeout locally, copy the file, change `TestTimeout`, and pass it explicitly (explicit `--settings` wins over the wired default):

```powershell
Copy-Item tests/LamuFlix.runsettings $env:TEMP/hang-local.runsettings
dotnet test tests/LamuFlix.UnitTests/LamuFlix.UnitTests.csproj --settings $env:TEMP/hang-local.runsettings
```

