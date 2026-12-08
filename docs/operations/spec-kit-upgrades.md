# Spec Kit upgrades

The repository carries a local branch naming extension in `.specify/scripts/powershell/common.ps1`: `Test-FeatureBranch` accepts the LamuFlix `feature/DEV-<n>` and `bug/DEV-<n>` conventions, with an optional slug. The regression cases live in `.specify/scripts/powershell/Test-ArtifactStorage.ps1`.

Spec Kit upgrades may replace `common.ps1`. Review that file after each upgrade and preserve the branch naming extension; run `pwsh -NoProfile -File .specify/scripts/powershell/Test-ArtifactStorage.ps1` to verify it.
