# CI Runner Platform Evaluation

Options for moving LamuFlix CI off slow stock GitHub-hosted `ubuntu-latest`
runners onto Blacksmith or Depot, with zero-downtime activation and instant
rollback through repository variables.

## Measured 30-day baseline (Nov 30 – Dec 30, 2026)

| Workflow / trigger | Runs/30d | Billable min/run | Runner-hours/30d |
|---|---|---|---|
| `CI` PR runs | 204 | ~25 (5m24s wall post-PR #697) | ~85 |
| `CI` push to `main` | 108 | ~15–25 (when not reused) | ~35 |
| `Compose smoke` | 204 | ~4.3 | ~15 |
| `CodeQL` | 129 | ~7.3 | ~16 |
| `CI` nightly `schedule` + `workflow_dispatch` (Stryker) | 34 | ~2,071 min (~34.5 hr; 20/30 hit the 150m timeout) | ~1,035 |
| **Total** | | | **~1,186 runner-hours/30d** |

Total ~71,160 runner-min/30d; ~9,060 runner-min/30d excluding nightly Stryker.
The nightly Stryker workflow is the dominant compute consumer: ~1,035 of ~1,186 runner-hours.

## Pricing & hardware comparison

| Platform | Hardware / cache | Base fee | Per-minute | Free tier | Fits LamuFlix? |
|---|---|---|---|---|---|
| **GitHub-Hosted Standard** (`ubuntu-latest`) | Shared Azure vCPU, 10 GB GHA cache cap, 20-runner concurrency ceiling on Free plan | $0 | $0 on public repo; `$0.006` 2-vCPU, `$0.012` 4-vCPU, `$0.022` 8-vCPU private | Unlimited public | Yes — free, but slow |
| **Blacksmith** (used by `pingdotgg/t3code`) | Bare-metal high-clock CPU (~2× single-core & build/test throughput), colocated NVMe cache + persistent Docker layer cache | $0 | `$0.004` 2-vCPU, `$0.008` 4-vCPU, `$0.016` 8-vCPU | 3,000 min/mo | Yes — best cost/latency for general CI |
| **Depot** | Remote BuildKit + managed GHA runners (`depot-ubuntu-24.04-*`), persistent NVMe BuildKit cache (`depot/build-push-action`) | $20/mo Developer (2,000 min), $200/mo Startup (20,000 min) | `$0.006` 2-vCPU, `$0.012` 4-vCPU, `$0.024` 8-vCPU overage | None (plan) | Only if Docker-heavy multi-arch builds |
| **GitHub Larger Runners** | More vCPU, still shared Azure | $0 | `$0.012` 4-vCPU, `$0.022` 8-vCPU | None | Not recommended (pricier than Blacksmith, no faster clock) |

## Recommendation for LamuFlix

Recommended hybrid strategy:

1. Keep `CI_RUNNER_LIGHT` unset (`ubuntu-latest`, $0 public) for fast 10–45s
   steps (`tree-reuse`, `deploy-parity`, `mutation-reuse`, `build`,
   `stryker-core-gate`).
2. Install the **Blacksmith** GitHub App and set
   `CI_RUNNER_STANDARD=blacksmith-4vcpu-ubuntu-2404` and
   `CI_RUNNER_HEAVY=blacksmith-8vcpu-ubuntu-2404` for PR CI and Compose smoke.
   After the parallelization PRs, projected ~4,500–5,500 min/mo — about
   **$12–$25/mo** after the 3,000 free minutes, cutting PR wall time from
   5m24s to ~1m15s.
3. Keep `CI_RUNNER_STRYKER` unset so nightly `stryker-core` stays on free public `ubuntu-latest` (with 20 shards),
   or opt in to `CI_RUNNER_STRYKER=blacksmith-8vcpu-ubuntu-2404` only when faster release-gate turnaround is
   worth ~$120–$180/mo (at ~10k–15k 8-vCPU min/mo versus ~62k stock min/mo).
4. Consider **Depot** specifically if LamuFlix adds multi-arch
   (`linux/amd64` + `linux/arm64`) Docker builds or hits the 10 GB GitHub
   Actions cache eviction limit.

## 1-minute activation & instant rollback

Run the toggle commands below; no commit is required.

Activate Blacksmith (hybrid: paid on PR CI, free on nightly Stryker):

```bash
gh variable set CI_RUNNER_STANDARD --body "blacksmith-4vcpu-ubuntu-2404"
gh variable set CI_RUNNER_HEAVY --body "blacksmith-8vcpu-ubuntu-2404"
```

Optionally also move nightly Stryker to Blacksmith:

```bash
gh variable set CI_RUNNER_STRYKER --body "blacksmith-8vcpu-ubuntu-2404"
```

Activate Depot instead:

```bash
gh variable set CI_RUNNER_STANDARD --body "depot-ubuntu-24.04-4"
gh variable set CI_RUNNER_HEAVY --body "depot-ubuntu-24.04-8"
```

Roll back to stock `ubuntu-latest` (zero commits):

```bash
gh variable delete CI_RUNNER_STANDARD
gh variable delete CI_RUNNER_HEAVY
gh variable delete CI_RUNNER_LIGHT
gh variable delete CI_RUNNER_STRYKER
```

Leaving a variable unset falls back to `ubuntu-latest` through the
`${{ vars.CI_RUNNER_* || 'ubuntu-latest' }}` expression already applied to
`ci.yml`, `compose-smoke.yml`, and `codeql.yml`. `gitleaks.yml`,
`vocabulary.yml`, and `promote-home.yml` stay on `ubuntu-latest` because they
run ~15s and do not benefit from paid runners.
