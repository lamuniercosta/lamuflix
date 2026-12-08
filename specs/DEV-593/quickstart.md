# Quickstart: Subtitle side panel and Find subtitles popup (DEV-593)

**Date**: 2026-12-08 | **Branch**: `feature/593-spec` | **Worktree**: `F:/Dev/LamuFlix.worktrees/feature-593-spec`

Verification runs from the web app. There is no C# feature scope, no new dependency and no contract change (`brief.md` File envelope; FR-031).

## Prerequisites

- Node 24 (`web/package.json` engines: `>=24 <25`).
- The default Compose stack with the browser player and subtitle acquisition available.
- A real library movie with at least two enabled subtitle providers, for the Chromium receipts (`brief.md` Chromium receipts and gates).
- The connected **Test URLs** portal for the Chromium receipts.

## Run the app

1. Start the stack the usual way and open the browser player for the chosen movie.
2. Press **CC** — the side panel opens docked on the right of the player.
3. Press **Find more subtitles** — the popup opens over the still-playing video and starts the search.

## Web checks (from `web/`)

The commands below are the ones the intake baseline already used (`DEV-593` note line 19) plus the scripts in `web/package.json`.

1. Targeted unit tests: `npx vitest run src/features/playback/subtitlesTab.test.tsx src/features/playback/BrowserPlayer.test.tsx`.
2. Full unit suite: `npm run test`.
3. Typecheck: `npx tsc --noEmit`.
4. Lint and vocabulary: `npm run lint` (includes `check:vocabulary`, `check:api`, eslint with `--max-warnings 0`, and `prettier --check`).
5. Vocabulary alone: `npm run check:vocabulary`.
6. E2E: `npm run e2e`.
7. Diff-scoped web gates from the repository root: `pwsh -NoProfile -File ./scripts/run-web-gates.ps1`.

Gate result semantics are the standing ones: exit 0 passes; exit 1 fails; exit 2 is `SKIPPED (scope-empty)` or an opt-out and is non-blocking only where the gate truly has no applicable diff; `Could not run` blocks. A scope-empty result does not prove the web changes were checked (`brief.md` Chromium receipts and gates).

## Smoke scenarios (user terms)

- **SMOKE-001**: movie with two installed tracks in one language → press CC → right-docked panel with Off, the grouped tracks with wrapping `release name · provider` labels, **Find more subtitles** below the list, no acquisition controls, and no search started.
- **SMOKE-002**: two enabled providers → press **Find more subtitles** → modal titled `Find subtitles · <title> (<year>)` over the playing video, grouped results with tick / Release / Match / Downloads / Provider, and Escape closes it with focus back on **Find more subtitles**.
- **SMOKE-003**: results from two providers → tick two rows, press **Download 2** → popup closes, two new tracks in the side panel, first downloaded row in display order active with captions on screen.
- **SMOKE-004**: a row whose provider, release name and language match an installed track → it stays visible as "On this movie", cannot be ticked, and no quota or provider text appears above the first result group.

## Chromium receipts (separate from the automated e2e)

Through the connected Test URLs portal, on a real library movie with at least two enabled providers, take three screenshots at each of 1920×1080, 1366×768, 1024×768, 480×800 and 1920×1080 fullscreen — fifteen in total:

1. Side panel with this movie's tracks and **Find more subtitles**.
2. Popup with at least two languages and two providers, two ticked rows and visible quota spend.
3. Side panel after the download showing the new active track and on-screen captions.

Additional checks:

- At 1366×768 the panel first screen shows Off and the first track without scrolling, and the popup first screen shows at least six result rows.
- For every popup Release cell, `scrollWidth <= clientWidth` and no ellipsis.
- No acquisition provider or quota summary in the side panel or above the first result group.
- The ticket's keyboard-only flow, plus dialog, checkbox and count announcements.
- **Native fullscreen interaction receipt**: put the player in native Chromium fullscreen, open the popup, then press the **real Escape key** while the dialog is open. A fullscreen-control click or a synthetic keydown does not exercise the finding. Record the browser leaving fullscreen, the popup dismissed, the CC panel retained, focus on **Find more subtitles**, and playback uninterrupted.

## Downstream checkpoints (not part of this draft)

Gate-only verification, review, rebase and rebased-head gates are sequenced by the Conductor on the owning seats. This draft claims no gate result and no merge readiness.
