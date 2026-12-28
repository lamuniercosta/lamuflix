# Home deployment (Kubernetes and GitOps)

The home instance runs on a single-node [kind](https://kind.sigs.k8s.io/) cluster named `lamuflix-home`. Argo CD (v3.6.1, pinned) reconciles `manifests/` from the `env/home` branch. Images are the digests published from `main` by CI ([ADR 0039](../adr/0039-publish-images-from-main.md)). The layout, the trade-offs and the rejected options are in [ADR 0040](../adr/0040-home-deployment-on-kind-with-argo-cd.md).

| Part | Where |
|---|---|
| Base manifests | `deploy/k8s/base` |
| Home overlay (image digests, namespace) | `deploy/k8s/overlays/home` |
| kind cluster template | `deploy/kind/cluster.template.yaml` |
| Argo CD bootstrap and Application | `deploy/argocd` |
| Home config and secret names (examples, no values) | `deploy/home` |
| Operator scripts and their `Test-*` companions | `scripts/home` |
| Compose and manifest parity check (runs in CI) | `scripts/Test-DeployParity.ps1` |
| Promotion (manual or on a `v*` tag) | `.github/workflows/promote-home.yml` |

Ports on the host: the app at `http://127.0.0.1:3100`, Argo CD at `http://127.0.0.1:3180`, the Kubernetes API on `127.0.0.1:3080`. Nothing listens on a LAN address.

Secrets never enter Git. The operator keeps the config and secret values in a folder outside the repository: a sibling `<main-checkout-folder>-home` folder beside the checkout by default (`LamuFlix-home` for the main checkout), holding `home.config.json`; set `-ConfigPath` or `$env:LAMUFLIX_HOME_CONFIG` to override. The shape is in `deploy/home/home.config.example.json`, and `deploy/home/secrets.example.json` lists the secret names only.

## Home provider settings and cutover

`New-HomeCluster.ps1` reads `OMDB_API_KEY`, optional `TMDB_API_KEY`, `OPENSUBTITLES_API_KEY`, and optional `SUBDL_API_KEY` from the operator's external `secretSourcePath` (a provisioning input, not a pod environment source), renders them into API settings from `docker/api.settings.example.json`, and publishes only the `api-settings` Secret mounted at `/app/appsettings.Production.json`. The generated settings inherit `Tmdb:Enabled: true` and pin `Tmdb:ApiKey` to an explicit empty string when the TMDb input is absent, empty, or whitespace-only. Missing TMDb input does not block provisioning. A non-blank `SUBDL_API_KEY` renders `Subtitles:SubDl:Enabled: true` with that key; an absent, empty, or whitespace-only value renders `Subtitles:SubDl:Enabled: false` with an explicit empty key, so SubDL stays off and makes no calls. To turn SubDL off later, remove the key from `secretSourcePath` and run the script again.

Publish the updated `api-settings` **before** applying the new API deployment. Keep the keys stable through the rollout and verify the rollout and OMDb + TMDb enrichment of a known title after it completes. Retain the external provisioning inputs until verification succeeds so they remain available for rollback; never echo their values. Operators who opt out must re-apply `Tmdb:Enabled: false` in the published `api-settings` JSON after **each** publication and verify the setting without printing credentials before rolling or restarting the API. The same applies to any effective TMDb override you need to preserve on regeneration.

**One-time legacy Secret migration.** An existing `tmdb-credentials` Secret is deliberately retained for rollback: provisioning never deletes it, and the API no longer references it. Only after the new rollout and enrichment are verified, remove it manually in the `lamuflix-home` namespace:

```bash
kubectl -n lamuflix-home delete secret tmdb-credentials
```

Run this cleanup by hand, not as part of provisioning, and only when rollback is no longer needed.

Operator commands (PowerShell 7):

```powershell
pwsh -NoProfile -File scripts/home/New-HomeCluster.ps1 -WhatIf
pwsh -NoProfile -File scripts/home/New-HomeCluster.ps1
pwsh -NoProfile -File scripts/home/Get-HomeStatus.ps1
pwsh -NoProfile -File scripts/home/Restore-HomeCatalog.ps1 -DumpPath <path-to-dump> -WhatIf
pwsh -NoProfile -File scripts/home/Remove-HomeCluster.ps1 -ClusterName lamuflix-home -Confirm -WhatIf
```

Read the `-WhatIf` output before dropping it. `Remove-HomeCluster.ps1` requires `-Confirm` and an explicit `-ClusterName`. Before deletion it takes a fresh catalog dump, verifies it with `pg_restore -l`, and refuses removal if backup or verification fails. It prints the dump path for `Restore-HomeCatalog.ps1`. Existing dumps and the library folder are not deleted. Agent sessions are blocked from running the removal without `-WhatIf`; run a real removal in your own terminal. `Restore-HomeCatalog.ps1` never overwrites or deletes a dump, and it refuses a non-empty catalog unless `-Force` is given.

Promotion: run `promote-home.yml` from the Actions tab with a `main` commit sha. CI publishes images only for the tip of each push and skips docs-only pushes, so the run promotes the newest commit at or before that sha whose api and web images are both published, and says which one it chose in the job summary. `dry_run` defaults to true and only shows the rendered diff. Argo CD syncs the cluster once a run with `dry_run` off pushes `env/home`.

Releases: tag a `main` commit `vX.Y.Z` to deploy it. The tag run promotes the newest commit at or before the tag whose images are published, but only if the `stryker-core-gate` job passed in the newest eligible nightly (`schedule`) or manual (`workflow_dispatch`) `ci.yml` run judging that commit — the promoted sha itself or a later docs-only `main` commit — per `scripts/Resolve-ReleaseGate.ps1`; otherwise it fails before touching `env/home`. If no run qualifies yet, wait for the nightly run or dispatch `ci.yml` when the commit to release is at the tip of `main`. A passing run records the tag in `RELEASE.json` and creates a GitHub Release with generated notes. A tag run has no dry run, so the gate is the safety. To roll back, re-run the promote-home run of an earlier tag. For a hotfix that cannot wait for the gate, use `workflow_dispatch` with a sha (ADR 0044).

Each stateful service keeps its data in a PersistentVolumeClaim, and those claims are never pruned. The API has one small claim for the measured subtitle delays; losing it only means measuring again. There are no automated dumps. If the catalog is lost, it is rebuilt by reimporting the movies. `Restore-HomeCatalog.ps1` can still load a dump made by hand.

To render the manifests locally:

```powershell
kubectl kustomize --load-restrictor LoadRestrictionsNone deploy/k8s/overlays/home
```

