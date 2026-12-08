# DEV-559 PR evidence — Phase 4 (T007 / T008)

Source: tasks.md Phase 4, US1/US6 currency pass and on-the-day command verification.
Worktree: `[historical-development-root]/LamuFlix.worktrees/feature-DEV-559-readme-overhaul-and-update`
Branch: `feature/DEV-559-readme-overhaul-and-update`; start HEAD `5cbb5bbf` (before this phase's commit).
On-the-day date: 2026-12-01 (local). Facts about pickup/scope came from `recon-DEV-559`; every currency fact below was re-checked against files at this HEAD.

## T007 — currency corrections (diff against 5cbb5bbf)

| File | Corrected fact | Authority at HEAD |
|---|---|---|
| `README.md` | Opening sentence now says "OMDb and TMDb" instead of OMDb only. | FR-007 / Wanted 3; TMDb is a live provider (`docker/api.settings.example.json` `Tmdb.Enabled: true`; both C4 diagrams list TMDb). |
| `docs/operations/docker-compose.md` | `.env` description now includes the Ollama image/model/timing settings, not just credentials and library path. | `.env.example` lines 7–14 define `OLLAMA_IMAGE`, `OLLAMA_EMBEDDING_MODEL`, `OLLAMA_READY_TIMEOUT_SECONDS`, `OLLAMA_PULL_TIMEOUT_SECONDS`, `OLLAMA_POLL_INTERVAL_SECONDS`. |
| `docs/operations/docker-compose.md` | `docker/api.settings.json` no longer claims "all three provider keys": the Compose renderer writes OMDb and TMDb; the OpenSubtitles key stays blank there, with a link to the Subtitles opt-in. | `scripts/New-ComposeApiSettings.ps1` reads `OMDB_API_KEY` and `TMDB_API_KEY` only; `docker/api.settings.example.json` ships an empty `Subtitles:OpenSubtitles:ApiKey`. |
| `docs/operations/windows-daily-driver.md` | Pinned .NET SDK changed `10.0.401` → `10.0.403`. | `global.json` pins `10.0.403` with `rollForward: latestPatch`. |
| `docs/operations/local-dotnet-tools.md` | Tool pins changed to `jetbrains.resharper.globaltools 2026.3.0.1`, `dotnet-stryker 5.2.0`, `dotnet-ef 10.0.15`. | `.config/dotnet-tools.json`; confirmed with `dotnet tool list --local` (see version probes). |
| `docs/operations/home-deployment.md` | Default ops folder is the sibling `<main-checkout-folder>-home` (`LamuFlix-home` for the main checkout), not `lamuflix-home`. | `scripts/home/_home-common.ps1` `Get-HomeConfigPathDefault` derives `<main worktree folder>-home`. |
| `docs/operations/home-deployment.md` | Legacy Secret cleanup command uses namespace `lamuflix-home`, not `lamuflix`. | `deploy/k8s/base/namespace.yaml` and `scripts/home/New-HomeCluster.ps1` (`$AppNamespace = 'lamuflix-home'`). |

Other checked items needed no edit: Compose service names and port `3000`, Ollama services/volume and pin `0.40.13` (`docker-compose.yml`, `.env.example`, `OllamaFixture.cs`), observability ports `18888`/`18889`/`4317`/`4318` (`docker-compose.observability.yml`, `docker/api.settings.example.json`), daily-driver project name/volumes/ports and `rabbitmq:4-alpine`, fake service names and `18443` endpoint, settings keys `ProviderKeys:KeySet`, `Tmdb:Enabled`, `Database:ApplyMigrationsOnStartup`, `Library:RootPath`, `Subtitles:*`, and the migration path `src/LamuFlix.Infrastructure/Persistence/Migrations` (folder exists; design-time factory present). Architecture docs touched in T005/T006 carry no commands or settings keys.

## T008 — command table

Q6 categories not run: home-cluster/GitOps apply; Windows installs/services; library-relative upgrades against a real library; secrets; LocalPlay execution. A command shown in a doc but not run is kept verbatim in the doc; only its execution is marked not run.

| File | Command | Ran? | Result / reason |
|---|---|---|---|
| `README.md`, `docs/operations/docker-compose.md` | `cp .env.example .env` | Not run | Q6 secrets: local Compose credentials/settings missing from this worktree; would create a secret-bearing local channel. |
| `README.md`, `docs/operations/docker-compose.md` | `pwsh -NoProfile -File scripts/New-ComposeApiSettings.ps1 -SecretSourcePath <test-keys-file>` | Not run | Q6 secrets: no test-key file; script requires real provider keys. |
| `README.md`, `docs/operations/docker-compose.md` | `docker compose up -d --build` (live stack) | Not run | Q6 secrets: depends on the un-rendered `.env` / `docker/api.settings.json`. Equivalent secret-free fakes stack ran (below). |
| `docs/operations/docker-compose.md` | `docker compose up -d` (after re-render) | Not run | Q6 secrets; same reason as live stack. |
| `docs/operations/shared-service-fakes.md` | `docker compose --profile fakes up -d --build api-fakes web-fakes` (fake placeholder credentials supplied in process env; local ephemeral TLS cert with `service-fakes` SAN) | Ran | Exit 0. Containers: `service-fakes`, `api-fakes`, `web-fakes`, plus `postgres`, `rabbitmq` all healthy. |
| `docs/operations/shared-service-fakes.md` | `docker compose --profile fakes ps` | Ran | Exit 0; five services listed healthy. |
| `docs/operations/shared-service-fakes.md` | `docker compose logs service-fakes` | Ran | `{"event":"fakes-preflight","status":"ok","settings":"/e2e/appsettings.fakes.json"}`. |
| `docs/operations/shared-service-fakes.md` | `curl http://localhost:3000/` (from "Open http://localhost:3000") | Ran | HTTP 200. |
| `docs/operations/shared-service-fakes.md`, `docs/operations/ollama-embeddings.md` | `docker compose --profile fakes down`, `docker compose down -v`, `docker compose -f docker-compose.daily-driver.yml down -v` | Ran (no `-v` only) | `docker compose --profile fakes down` exit 0. **`-v` flag not run in any command**; the two documented `-v` commands remain in the docs. No volumes removed. |
| `docs/operations/shared-service-fakes.md` | `dotnet run --project src/LamuFlix.AppHost` (AppHost fake mode) | Not run | Needs host process, local TLS/library paths and port 5173; Compose fake mode supplied the readiness proof instead. |
| `docs/operations/shared-service-fakes.md` | `dotnet test tests/LamuFlix.IntegrationTests/... --filter "Category=Live"` | Not run | Q6 secrets: requires `LAMUFLIX_TEST_*_API_KEY` process-env keys. |
| `docs/operations/shared-service-fakes.md` | `gitleaks` rules over `tests/fakes/` | Not run | Doc step for staging a new fixture; no fixture was recorded in this phase. |
| `docs/operations/ollama-embeddings.md` | `docker compose ps ollama ollama-model-init`, `docker compose logs ollama-model-init`, `docker compose exec ollama ollama list`, `docker compose up -d ollama ollama-model-init`, `docker compose up ollama-model-init --force-recreate`, `docker compose down -v` | Not run | Q6 Windows installs/services: live Ollama container + first-run model download is a service install; only the secret-free fake-Ollama stack was started. `-v` variant explicitly not run. |
| `docs/operations/ollama-embeddings.md` | `dotnet test tests/LamuFlix.IntegrationTests/... --filter "Category=OllamaIntegration"` | Not run | Q6 Windows installs/services + model download; opt-in real-model proof, excluded from ordinary runs. |
| `docs/operations/ollama-embeddings.md` | `dotnet test tests/LamuFlix.UnitTests/... --settings $env:TEMP/hang-local.runsettings` | Not run | Local override of the wired 10-minute hang guard; not needed for on-the-day verification. |
| `docs/operations/subtitles.md` | `dotnet user-secrets set "Subtitles:*" ... --project src/LamuFlix.Api` | Not run | Q6 secrets; writable subtitle acquisition is a per-host opt-in. |
| `docs/operations/windows-daily-driver.md` | `npm install` in `web/` | Ran as `npm ci --no-audit --no-fund` | Exit 0 (321 packages); lockfile untouched. |
| `docs/operations/windows-daily-driver.md` | `$env:POSTGRES_USER = ...` / `dotnet user-secrets set ...` | Not run | Q6 secrets + Windows installs/services: local credentials and user-secrets store. |
| `docs/operations/windows-daily-driver.md` | `docker compose -f docker-compose.daily-driver.yml up -d`, `ps`, `stop`, `down`, `down -v`, `config`, `Get-NetTCPConnection ...`, `dotnet run --project src/LamuFlix.Api`, `cd web; npm run dev`, `Invoke-RestMethod http://localhost:5000/health/ready`, `ollama pull/show/list` | Not run | Q6 Windows installs/services + durable local catalog (would claim ports 5432/5672/5000/5173 and create project volumes). `-v` variant explicitly not run. |
| `docs/operations/home-deployment.md` | `pwsh -NoProfile -File scripts/home/New-HomeCluster.ps1 [-WhatIf]`, `Get-HomeStatus.ps1`, `Restore-HomeCatalog.ps1`, `Remove-HomeCluster.ps1`, `kubectl kustomize ...`, `kubectl -n lamuflix-home delete secret tmdb-credentials` | Not run | Q6 home-cluster/GitOps apply: would touch the kind cluster, Argo CD and operator secret sources. |
| `docs/operations/library-relative-upgrade.md` | `dotnet ef migrations add ... --output-dir <ABSOLUTE TEMP DIRECTORY>`, `dotnet ef migrations has-pending-model-changes`, `dotnet ef migrations remove` | Not run | Q6 library-relative upgrades against a real library: would mutate migration artifacts/catalog state. |
| `docs/operations/observability.md` | `docker compose -f docker-compose.observability.yml up -d` | Not run | Host port `18888` is already held by the unrelated `lamuflix-home-control-plane` dashboard; starting a second owner would disrupt another stack. |
| `docs/operations/observability.md` | Dashboard UI `http://127.0.0.1:18888/` and `/health` | Ran | `/` → 302 (redirect to dashboard UI), `/health` → 200 (existing dashboard served by the kind node). |
| `docs/operations/observability.md` | OTLP gRPC `localhost:4317`, OTLP HTTP `localhost:4318` | Probed | Both TCP ports not listening on this host (`curl` 000 / connection refused); no local dashboard compose instance was started (see above). |
| `docs/operations/local-dotnet-tools.md` | `dotnet tool restore` | Ran (by InspectCode gate) | Exit 0 implied by gate exit 0. |
| `docs/operations/local-dotnet-tools.md` | `dotnet tool list --local` | Ran | exit 0; versions match the corrected table. |
| `docs/operations/verification.md` | `dotnet build LamuFlix.sln` | Ran | exit 0; 0 errors, 1 pre-existing ASPIRE010 warning. |
| `docs/operations/verification.md` | `dotnet test` (`--blame-hang --blame-hang-timeout 10m`) | Ran, incomplete | Shell cap 15m hit while `LamuFlix.IntegrationTests` was still running. Completed before the cap: Evaluation 262 passed; ArchitectureTests 16 passed; UnitTests 4695 passed / 1 skipped; Evaluation.IntegrationTests 69 passed. No hang artifact, no leftover testhost or Testcontainers container; no `-v` teardown. Not claimed green in full. |
| `docs/operations/verification.md` | `dotnet test tests/LamuFlix.UnitTests/... --filter "FullyQualifiedName~SubtitleSetupDocumentationTests\|FullyQualifiedName~ProviderKeyDocumentationTests" --blame-hang --blame-hang-timeout 10m` | Ran | exit 0; 7 passed / 0 failed / 0 skipped. |
| `docs/operations/verification.md` | `./scripts/run-roslyn-analyzers.ps1 -Files <both changed .cs>` | Ran | exit 0; "checking 2 file(s)", no CA/IDE warnings. |
| `docs/operations/verification.md` | `./scripts/run-cyclomatic-complexity.ps1 -Files <both changed .cs>` | Ran | exit 0; "checking 2 file(s)", harness default threshold 15, no methods exceed it. |
| `docs/operations/verification.md` | `./scripts/run-jetbrains-inspectcode.ps1 -Files <both changed .cs>` | Ran | exit 0; "analyzing 2 file(s)", no WARNING+ issues. |
| `docs/operations/verification.md` | `./scripts/run-property-tests.ps1` | Ran | exit 0; 163 tests across 5 projects (160 in the matched unit-test run). |
| `docs/operations/verification.md` | `./scripts/run-vulnerable-packages.ps1` | Ran | exit 0; "PASS: no vulnerable packages". |
| `docs/operations/verification.md` | `dotnet format --verify-no-changes` | Ran | exit 0. |
| `docs/operations/verification.md` | `npm run lint`, `npm run check:vocabulary`, `npx tsc --noEmit`, `npm test`, `npm run build` (in `web/`) | Ran | All exit 0 (vitest 63.21 s; build warns only about chunk size). |

### Version probes (read-only)

- `dotnet --version` → `10.0.404` (global.json pins `10.0.403`, `rollForward: latestPatch`; doc states the pin, not the installed patch).
- `node --version` → `v24.19.0`; `npm --version` → `9.6.7` (matches `>=24 <25` engine).
- `pwsh` `7.6.10`; `git` `2.45.1.windows.1`.
- Docker `29.9.3`; Docker Compose `v5.7.1`.
- Local tools: `jetbrains.resharper.globaltools 2026.3.0.1`, `dotnet-stryker 5.2.0`, `dotnet-ef 10.0.15`.

### Mutation

`SKIPPED (scope-empty)` — reason: no production C# under `src/` changed. Never N/A, never PASS.

## Volumes left after teardown without `-v`

- `docker volume ls` after `docker compose --profile fakes down` returned only `lamuflix_ollama-models`, a pre-existing volume owned by the long-running main-checkout `lamuflix` stack; it was neither created nor touched by this verification.
- The temporary fakes stack created no named volumes (`docker-compose.yml` declares `ollama-models`, but its Ollama services were not started). No volumes were pruned or deleted.
- An interrupted `node web/e2e/run.mjs --help` (the script has no help mode) briefly started project `lamuflix-e2e-1342d10d`; its five containers were removed with `docker rm -f` (no `-v`, volumes retained), and no volumes for that project exist. No e2e `-v` teardown ran.

## Phase 5 (T009 / T010) — README top and provider credits

On-the-day date: 2026-12-01 (local). Terms pages were fetched read-only over HTTPS on that date; no app, secret, or media-library action was taken.

| Provider | URL checked on 2026-12-01 | HTTP | Verbatim credit wording recorded |
|---|---|---|---|
| OMDb | [Terms of Use](https://www.omdbapi.com/legal.htm) (page states "This Agreement was last updated on: March 12, 2015.") and [OMDb API site footer](https://www.omdbapi.com/) | 200 for both | The Terms of Use prescribes no credit line; §4.2.1 requires retention of "all trademark, copyright and other proprietary notices". The site footer supplies the credit wording quoted in README: "All content licensed under CC BY-NC 4.0." and "This site is not endorsed by or affiliated with IMDb.com." |
| TMDb | [API terms of use](https://www.themoviedb.org/documentation/api/terms-of-use), redirected to <https://www.themoviedb.org/api-terms-of-use?language=en-US> | 200 | §3 Attribution: "This [website, program, service, application, product] uses TMDB and the TMDB APIs but is not endorsed, certified, or otherwise approved by TMDB." |

README Data sources quotes those lines verbatim. The quick start keeps the three-command order from brief Q7 (`git clone`, `cd`, `docker compose up -d --build`) with no tag checkout; the up command is copied from `docs/operations/docker-compose.md`, whose live-stack run is marked not run under Q6 secrets in the T008 table.

Logo decision: no official logo was added. OMDb requires notice retention, and TMDb §3 requires the logo to identify use "in Your Application" — neither terms page requires a logo in documentation, so the Q5 documentation-logo condition is not met.

In-app attribution: TMDb §3 also requires the quoted notice "prominently in or on Your Application". The application already renders the notice in `web/src/features/for-you/OutsideLibrarySection.tsx` (with a link to the API terms). Whether that placement satisfies "prominently" for all TMDb-derived content is a Patron→Rigger follow-up question; this docs-only ticket makes no app change and stops for that Patron ruling under T010. No app change was needed for OMDb: its terms prescribe no in-app credit wording.

## Phase 5 (T011 / T012) — stand-in screenshot and tracked PRODUCT.md

On-the-day date: 2026-12-02 (local). Facts about the approach came from `recon-DEV-559` and `specs/DEV-559/CONCLUSIONS.md` Q3/Q8; the run facts below were observed in the Build worktree.

### T011 — isolated stand-in library screenshot

- Stand-in root: the ignored `web/e2e/.runtime/library` inside the worktree, bind-mounted read-only at `/media/library`. The running worktree stack's `LIBRARY_PATH` (`E:/Filmes`, a real-media library) was **not** used. The isolated Compose project `lamuflix-dev559-shot2` used generated disposable credentials, loopback-only stub providers and `Features.LocalPlay=false`; the existing e2e runtime files and `web/e2e/compose.e2e.yml` were reused. No seeding script was added to the repository.
- Seeding was done through the existing import API, `POST /api/movies/import`, for 31 placeholder titles from the committed e2e fixtures (two sample-folder titles, three DEV-575 fixture titles and 26 `For You Catalog` titles). All 31 became visible and `Enriched`; 31/31 `/api/movies/{id}` `path` values were relative paths under the stand-in root (no drive letters or absolute real-library paths). The captured page was also visually checked: no real paths appear in the grid.
- `docs/images/library.png` was replaced in place with a 1440 x 1400 PNG, 335,731 bytes (328 KiB, under 1 MB), captured headless at `http://localhost:3001/` after the grid was fully enriched and input focus was cleared. The `[assumed]` caption is already present at `README.md:9`: "Library view with the synthetic stand-in library (placeholder movies, not real data)."
- Teardown: `docker compose ... down --remove-orphans` (no `-v`) exit 0. `docker volume ls` afterwards showed only the pre-existing `lamuflix_ollama-models` volume, owned by the long-running main-checkout stack. The main stack at `http://localhost:3000/` stayed up and returned HTTP 200 after teardown.

| Command | Ran? | Result / reason |
|---|---|---|
| `docker compose ... up -d --wait postgres rabbitmq api web omdb-stub` (isolated project, stand-in root, port 3001) | Ran | Exit 0; all five services healthy. |
| `POST /api/movies/import` for 31 placeholder folders | Ran | 31 import requests accepted (HTTP 202/409 treated as imported); 31/31 enriched. |
| `GET /api/movies/{id}` for 31 visible movies | Ran | 31/31 paths relative to the stand-in root; no real paths visible. |
| Headless Chromium capture of the library grid | Ran | `docs/images/library.png`, PNG 1440 x 1400, 335,731 bytes. |
| `docker compose ... down --remove-orphans` (no `-v`) | Ran | Exit 0; no volumes removed; only pre-existing `lamuflix_ollama-models` remains. |
| Import or playback against the real-media library, LocalPlay, real provider keys | Not run | Q6: real-library, LocalPlay and secrets are excluded; the isolated stand-in and loopback stubs supplied the proof. |

### T012 — root PRODUCT.md

- `[historical-development-root]/LamuFlix/PRODUCT.md` was copied verbatim to the worktree root `PRODUCT.md` (`cmp` exit 0; 3,379 bytes in both files). The main checkout was not edited; its `PRODUCT.md` is still untracked there and the copy is a separate worktree file. It was not merged with `specs/PRODUCT.md`.
- The whole file was read (58 lines). Scrub scan found no email addresses, URLs, absolute drive paths, or key/password/secret/token strings; no private data was found, so the owner's wording was left unchanged. The file is staged for tracking (`git add PRODUCT.md`).

## Carry-forward for T014 / PR body

- Command table: copy the two tables above; keep the full `dotnet test` caveat ("incomplete at 15m; IntegrationTests not finished") and the `-v` not-run flags.
- Terms table: copy the Phase 5 table above, including URLs, the 2026-12-01 check date and the verbatim wording.
- Mutation row: `SKIPPED (scope-empty)` with the exact reason above.
- Leftover volumes: none from the verification stack; pre-existing `lamuflix_ollama-models` untouched.

## Phase 6 (T013 / T014) — closing evidence

On-the-day date: 2026-12-02 (local). Worktree `[historical-development-root]/LamuFlix.worktrees/feature-DEV-559-readme-overhaul-and-update`, branch `feature/DEV-559-readme-overhaul-and-update`, HEAD `2c9c07c6`. The before inventory and before link/image counts are from `recon-DEV-559` at pickup HEAD `aa3bb4e7`; every after fact below was checked at `2c9c07c6`. No new tooling was added: counts, link checks and prose sweeps used read-only inline scans; the .NET gates used the repository scripts.

### T013 — after heading inventory

Before (pickup `aa3bb4e7`, `recon-DEV-559:36–78`):

```text
# LamuFlix
## Features
## Modernization (2018 → 2026)
## Architecture
## Run with Docker Compose
  ### Provider API keys
  ### TMDb collection membership
## Windows daily-driver setup
  ### Prerequisites
  ### Configure
  ### Start
  ### Verify
  ### Stop
  ### Troubleshoot
  ### Host Ollama on Windows
  ### Local playback example (optional)
## Home deployment (Kubernetes and GitOps)
  ### Home provider settings and cutover
## Subtitles
## Ollama embedding model
  ### Opt-in real-model test
  ### Hung-test guard
## Shared service fakes and operator test modes
  ### Record and scrub a response
  ### Fake mode with Compose
  ### Fake mode with AppHost
  ### Shared infrastructure, state and destinations
  ### Opt-in Live and Ollama runs
  ### Operator walkthrough (SC-007)
## Operating a library-relative upgrade
  ### Shared library configuration
  ### Before you upgrade
  ### Startup behaviour
  ### Reading preflight failures
  ### Existing backstops (no new interlock)
  ### Alias retirement
  ### Downgrade
  ### EF migration composition recovery
## Verification & Building
## Observability
## Architecture decisions
## Local .NET tools
```

After, `README.md` at `2c9c07c6`:

```text
# LamuFlix
## Quick start
## What it does today
## What it does not do
## Operations
## Data sources
## Architecture
## Features
```

After, destination headings (H1/H2; shell-comment lines inside fenced code blocks are not headings):

| File | Headings |
|---|---|
| `docs/operations/docker-compose.md` | `# Run with Docker Compose`; `## Provider API keys`; `## TMDb collection membership` |
| `docs/operations/windows-daily-driver.md` | `# Windows daily-driver setup`; `## Prerequisites`; `## Configure`; `## Start`; `## Verify`; `## Stop`; `## Troubleshoot`; `## Host Ollama on Windows`; `## Local playback example (optional)` |
| `docs/operations/home-deployment.md` | `# Home deployment (Kubernetes and GitOps)`; `## Home provider settings and cutover` |
| `docs/operations/subtitles.md` | `# Subtitles` |
| `docs/operations/ollama-embeddings.md` | `# Ollama embedding model`; `## Opt-in real-model test`; `## Hung-test guard` |
| `docs/operations/shared-service-fakes.md` | `# Shared service fakes and operator test modes`; `## Record and scrub a response`; `## Fake mode with Compose`; `## Fake mode with AppHost`; `## Shared infrastructure, state and destinations`; `## Opt-in Live and Ollama runs`; `## Operator walkthrough (SC-007)` |
| `docs/operations/library-relative-upgrade.md` | `# Operating a library-relative upgrade`; `## Shared library configuration`; `## Before you upgrade`; `## Startup behaviour`; `## Reading preflight failures`; `## Existing backstops (no new interlock)`; `## Alias retirement`; `## Downgrade`; `## EF migration composition recovery` |
| `docs/operations/verification.md` | `# Verification & Building` |
| `docs/operations/observability.md` | `# Observability` |
| `docs/operations/local-dotnet-tools.md` | `# Local .NET tools` |
| `docs/architecture/modernization.md` | `# Modernization (2018 → 2026)`; `## Architecture` (story and inline C4) |
| `docs/architecture/c4-container.md` | `# C4 Container diagram` |
| `docs/architecture/README.md` | `# LamuFlix C4 architecture` |

All before H2/H3 operation headings appear as the corresponding H1/H2 in their destination file. The former README `## Architecture` story and inline C4 are in `modernization.md`; README keeps a short `## Architecture` link section. The former `## Architecture decisions` section was replaced by the one-line `docs/adr/` link carrying the exact `constitution.md:650` phrase (P2). Review note for T015: the old ADR index sentence and link list were removed from README but were not reproduced in `docs/architecture/README.md` (that file is unchanged from `1b65320a`); T013 records this fact and makes no implementation change.

### T013 — relative link and image counts

The recon convention is recorded explicitly so the before/after numbers compare like with like: markdown link/image destinations that do not start with `http://`, `https://`, `#` or `mailto:`; image-target links are included in the link total, and the image-only total counts all `![...]` images (the CI badge is the third image before the move).

| Snapshot | Relative link targets (image targets included) | Markdown images | Strict link targets / strict relative images |
|---|---:|---:|---:|
| Before `aa3bb4e7` (`recon-DEV-559:79`) | 41 | 3 | 39 / 2 |
| After `2c9c07c6` | 19 | 2 | 18 / 1 |

The strict figures use the same scan but exclude image syntax from the link count and exclude external images from the image count; the recon-reported 41/3 equals strict 39 links + 2 relative images / 3 total images, and the after figures are 18 + 1 / 2 on the same basis.

### T013 — relative link and image resolution

Checked files: `README.md`, all ten `docs/operations/*.md`, `docs/architecture/modernization.md`, `docs/architecture/c4-container.md`, `docs/architecture/README.md`, `src/LamuFlix.AppHost/README.md`. Relative targets were resolved against each source file's directory (files, directories and image files all accepted); in-file and cross-file `#anchors` were checked against destination heading slugs; external `http(s)` and `mailto` targets were excluded.

| File | Checked targets |
|---|---:|
| `README.md` | 19 |
| `docs/operations/docker-compose.md` | 3 |
| `docs/operations/home-deployment.md` | 2 |
| `docs/operations/library-relative-upgrade.md` | 1 |
| `docs/operations/local-dotnet-tools.md` | 0 |
| `docs/operations/observability.md` | 2 |
| `docs/operations/ollama-embeddings.md` | 1 |
| `docs/operations/shared-service-fakes.md` | 7 |
| `docs/operations/subtitles.md` | 0 |
| `docs/operations/verification.md` | 1 |
| `docs/operations/windows-daily-driver.md` | 7 |
| `docs/architecture/modernization.md` | 12 |
| `docs/architecture/c4-container.md` | 0 |
| `docs/architecture/README.md` | 2 |
| `src/LamuFlix.AppHost/README.md` | 2 |
| **Total** | **59** |

Result: **59 checked, 0 unresolved**. This includes the re-pointed AppHost README sentence (`../../docs/operations/library-relative-upgrade.md`), the `observability.md` image `../observability/aspire-dashboard-traces.jpg`, and all links in `c4-container.md` and `modernization.md`.

### T013 — prose sweep for README section-name references

Scope: 153 files under `docs/` (excluding `docs/adr/` history), `src/**/README.md`, `docker/` and `scripts/`. `rg -n -i README` outside ADR history returned only `scripts/load/README.md:32` and `:104`, both self-references to that runbook; no stale reference to a removed README section was found. Old section names that still appear are intentional: promoted H1/H2 headings in destination docs, in-document links (for example `windows-daily-driver.md:12,103`, `shared-service-fakes.md:77`, `docker-compose.md:13`), and the `README.md:13` link labelled `Run with Docker Compose`, which now points at `docs/operations/docker-compose.md`. ADR history is exempt and was not edited.

### T013 — ApiKey negative receipt

`rg -n "ApiKey" README.md` → exit 1, no output. No `ApiKey` literal remains in the post-move README; configuration-key strings remain only in moved docs/tests.

### T013 — gates and closing checks at `2c9c07c6`

| Gate / command | Result | Evidence |
|---|---|---|
| `dotnet test tests/LamuFlix.UnitTests/LamuFlix.UnitTests.csproj --filter "FullyQualifiedName~SubtitleSetupDocumentationTests\|FullyQualifiedName~ProviderKeyDocumentationTests" --blame-hang --blame-hang-timeout 10m` | PASS, exit 0 | 7 passed / 0 failed / 0 skipped; no hang artifact |
| `pwsh -NoProfile -Command "& ./scripts/run-roslyn-analyzers.ps1 -Files ..."` with both changed `.cs` files | PASS, exit 0 | "checking 2 file(s)"; no CA/IDE warnings on target files |
| `pwsh -NoProfile -Command "& ./scripts/run-cyclomatic-complexity.ps1 -Files ..."` with both changed `.cs` files | PASS, exit 0 | "checking 2 file(s)"; harness default threshold (reported as > 15); no methods exceed it |
| `pwsh -NoProfile -Command "& ./scripts/run-jetbrains-inspectcode.ps1 -Files ..."` with both changed `.cs` files | PASS, exit 0 | "analyzing 2 file(s)"; no WARNING+ issues; the pre-existing ASPIRE010 MSBuild warning is unrelated to the target files |
| `dotnet format --verify-no-changes` | PASS, exit 0 | workspace-load warning only |
| `npm run check:vocabulary` in `web/` | PASS, exit 0 | CI `vocabulary.yml` equivalent; no vocabulary findings |
| Web gates other than `check:vocabulary` (`lint`, `tsc`, `npm test`, `build`) | SCOPE-EMPTY | `web/src` unchanged by this ticket; not claimed PASS or N/A (P4) |
| Mutation | **SKIPPED (scope-empty)** | Reason: "no production C# under src/ changed" (P4) |
| `git log --grep=DEV-558 --oneline -- README.md` | 0 commits | DEV-558 **verified-vacuous** per Q4 / `CONCLUSIONS.md`; no implementation task |

Both changed C# files are `tests/LamuFlix.UnitTests/ProviderKeyDocumentationTests.cs` and `tests/LamuFlix.UnitTests/SubtitleSetupDocumentationTests.cs`. The three static gates were re-run with both files in one `-Files` argument after an initial invocation was observed to bind only the first file; the table above records the corrected two-file runs.

### T013 — DEV-572 pre-PR re-check

`git merge-base --is-ancestor bb417981 HEAD` → exit 0; the DEV-572 merge commit is in the delivery branch (and in `origin/main`). The Q7 wording is present at `README.md:36`: "No video transcoding." At this T013 check the branch was 10 commits ahead / 13 behind `origin/main` (tip `b32831af`); Rigger's final pre-PR rebase must repeat the ancestry/wording check if that rebase changes docs.

### T013 — screenshot and PRODUCT.md re-confirmation

`docs/images/library.png` is a 1440 x 1400 PNG, 335,731 bytes (under 1 MB), matching the T011 capture record. `PRODUCT.md` is tracked (`git ls-files --error-unmatch PRODUCT.md` exit 0) and was added in `2c9c07c6 DEV-559 - Seed stand-in screenshot and track scrubbed PRODUCT.md`.

## T014 — nine Done-when evidence lines for the PR body

| # | Done-when evidence | Location in this file / in the diff |
|---|---|---|
| 1 | Heading inventory, before and after | "T013 — after heading inventory" above; before from `recon-DEV-559:36–78` |
| 2 | Before/after relative link-and-image counts | "T013 — relative link and image counts" above (41/3 → 19/2, recon convention; strict 39/2 → 18/1) |
| 3 | Command table (file, command, ran or not run, result or reason) | Phase 4 "T008 — command table" above; Phase 5 command tables; new T013 gate table above (no `-v` teardown, no secrets, no LocalPlay) |
| 4 | Terms URLs, dates checked, verbatim credit wording | Phase 5 "T010 — provider credits" table above (both checked 2026-12-01) |
| 5 | Screenshot size under 1 MB | Phase 5 T011 section above and T013 re-confirmation (335,731 bytes, PNG 1440 x 1400) |
| 6 | Corrected lines: README :5, README migration claim, `c4-container.md:15` | Phase 4 "T007 — currency corrections" above; current `README.md:5` says "OMDb and TMDb"; `docs/architecture/modernization.md:8` and `docs/architecture/c4-container.md:15` use the EF migrations path with no stale count; both C4 diagrams credit TMDb and fold the worker into the API |
| 7 | `PRODUCT.md` tracked commit | Phase 5 T012 section above; `git ls-files` exit 0; commit `2c9c07c6` |
| 8 | DEV-558 recorded verified-vacuous | "T013 — gates and closing checks" above (0 README commits; `CONCLUSIONS.md` Q4) |
| 9 | README `ApiKey` negative receipt | "T013 — ApiKey negative receipt" above (exit 1, no output) |

Carry-forward: copy the T013 tables above into the PR body together with the Phase 4 and Phase 5 tables already in this file. T015 (Size M Risk / Standards / Spec review) remains in scope and is not claimed here.
