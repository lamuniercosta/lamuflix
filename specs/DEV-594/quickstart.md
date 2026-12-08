# Quickstart: SubDL language filtering (DEV-594)

**Date**: 2026-12-08 | **Branch**: `feature/594-spec` | **Worktree**: the `feature/594-spec` worktree containing `specs/DEV-594/`

Backend-only feature (`ui:none`). No new dependency, no contract change, no schema change (FR-020).

## Prerequisites

- The .NET 10 SDK and the repository's local tools (`dotnet tool restore`).
- Subtitle acquisition configured for the running app: a usable SubDL key under `Subtitles:SubDl` for SubDL rows; OpenSubtitles unchanged. Effectively-disabled or invalid SubDL makes zero outbound calls and is not an error (constitution Principle VII).
- At least one library movie, for the smoke scenarios.
- For the live receipt: a home-cluster library movie for which SubDL has Brazilian Portuguese results, with credentials scrubbed.
- **Evidence**: the live SubDL v2 probe is received and recorded in `spec.md` (the five verified codes, case-insensitive request codes, the uppercase `subtitles[].language` response field with display-only `lang`, confirmed `BR_PT` availability, and the three staged sanitized bodies under `specs/DEV-594/fixtures/subdl/`, with the About Time and Parasite captures kept separate). No inferred mapping is built. Gate 1 stays pending Keel's independent reread of the repaired head and the owner merge of the specs-only PR.

## Run the app

1. Start the stack the usual way and open a movie in the browser player.
2. Open the CC panel and press **Find more subtitles**, then read a language group.
3. Compare a `Portuguese (BR)` search before and after the fix.

## .NET checks (from the repository root)

1. Full test suite: `dotnet test`.
2. Targeted handler tests: `dotnet test --filter "FullyQualifiedName~SearchSubtitlesQueryHandlerTests"`.
3. Targeted SubDL adapter tests: `dotnet test --filter "FullyQualifiedName~SubDlSubtitleProviderTests"`.
4. Property tests: `./scripts/run-property-tests.ps1` (the exact-language invariant lives here).
5. Static gates on the changed scope:
   - `./scripts/run-roslyn-analyzers.ps1`
   - `./scripts/run-cyclomatic-complexity.ps1` (then `-Threshold 6` for the refactor gate)
   - `./scripts/run-jetbrains-inspectcode.ps1`
6. Vulnerable packages: `./scripts/run-vulnerable-packages.ps1`.
7. Format verification: `dotnet format --verify-no-changes`.
8. Mutation (pre-PR, minutes-expensive): `pwsh -NoProfile -File ./scripts/run-mutation.ps1`.

Gate result semantics are the standing ones: exit 0 passes; exit 1 fails; exit 2 is `SKIPPED (scope-empty)`, `NOT APPLICABLE` (mutation-only) or an opt-out and is non-blocking only where the gate truly has no applicable diff; `Could not run` blocks. A scope-empty result is never reported as a pass. The ticket's size-S gates line is a floor subsumed by the governing size-M suite (Q4).

## Smoke scenarios (user terms)

- **SMOKE-001**: movie with SubDL and OpenSubtitles results → search `Portuguese (BR)` → the `pt-BR` group shows only Brazilian Portuguese rows, and the other groups still show their own rows.
- **SMOKE-002**: search a language with no verified SubDL mapping — `de` (German), which has no verified mapping and sits out under the Patron Q2 disposition → SubDL makes zero outbound HTTP calls of any kind, including the prerequisite movie lookup, and the provider line shows SubDL settled as not offered (state `ok`, reason `language_not_offered`, no candidates, quota `Unknown`) with no SubDL rows, while a working sibling provider's rows for that language are listed and no later SubDL attempt is made even when the search carried several identifiers. The same shape appears for a mapped language whose first SubDL response holds no row in that language: SubDL's terminal result shows on the provider line, no SubDL row appears, the sibling provider's matching row is listed, and SubDL is not asked again for another identifier.
- **SMOKE-003**: select a `Portuguese (BR)` row and download it → the new track appears as a `Portuguese (BR)` track, the download record names it, and the sidecar written is `-pt-BR.srt` holding that row's bytes.

## Live before/after receipt (separate from the automated tests)

On the home cluster, for one qualifying library movie, with credentials scrubbed:

1. Before the fix is deployed, on current main, run the `pt-BR` search, record the group's counts by real language, and capture the scrubbed upstream SubDL response paired with that actual before-fix route run. Preserve this baseline pair.
2. On the fixed delivery build, run the same search for the same movie, record the group's counts by real language, and capture the scrubbed upstream SubDL response paired with that actual after-fix route run.
3. Correlate each route run against its own paired upstream response through the stable provider identifier or another verified one-to-one link, and count both runs by `subtitles[].language` through the same canonical decoder.
4. Confirm every SubDL row in the `pt-BR` group after the fix is Brazilian Portuguese.
5. Report unresolved raw codes and uncorrelated rows explicitly, so that they cannot count as proven Brazilian Portuguese.
6. Cite the SubDL codes and response field values recorded in `spec.md`.

## Downstream checkpoints (not part of this draft)

Gate-only verification, review, rebase and rebased-head gates are sequenced by the Conductor on the owning seats. This draft claims no gate result and no merge readiness. Gate 1 stays closed until Keel's independent reread of the repaired head and the owner merge of the specs-only PR complete. The scrubbed live before/after delivery receipt remains owed and is not claimed by this draft.
