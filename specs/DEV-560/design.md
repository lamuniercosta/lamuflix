# DEV-560 — Status page design

Authority: `brief.md` Q1–Q12, `spec.md` FR-003/FR-016/FR-017, `contracts/status-api.md`, Patron rulings in `CONCLUSIONS.md`, taste and copy in `ASSUMPTIONS.md`, recon facts in `recon-DEV-560`. No decisions beyond these. Mode: Operate — scanability and restraint over expression. This surface reuses the existing app chrome and component patterns; it introduces no new palette, library, or route family.

Design tokens: inherit. This page adds no global tokens. State colour follows the existing app severity treatment (failing, warning, off, ok as already used for health/problem states elsewhere); type, spacing, and radius stay on the incumbent app values. If `specs/DESIGN.md` later sets globals, this page follows it.

## 1. Route map

| Route | Entry | Source |
|---|---|---|
| `/status` | New Status page, read-only diagnostics | brief Q11, spec FR-016 |
| Existing movie-details route | Play button → `movieDetailsLaunch` reason mapping, no new route | spec FR-014 |
| Existing bulk-import dialog route | Dialog stays in place, shows missing-root copy, no new route | spec FR-015 |

Nav: primary nav gains one item labelled `Status` (verbatim, `ASSUMPTIONS.md` Q11) pointing at `/status`. Position: after the library/browse entries, before any settings or help entries. No settings editing entry is added; the page is read-only by scope.

## 2. Layout wireframe

Status page, single column, narrow content width matching the app's existing detail pages. Left-aligned content; no hero, no marketing chrome.

```text
+--------------------------------------------------+
| App header + primary nav (... Status ...)        |
+--------------------------------------------------+
| Status                              [Run live    |
| Twelve dependency checks. Read-only. Checks run  |
|  cheap on load; live only on demand.             |
|--------------------------------------------------|
| updated <time>                                    |
|--------------------------------------------------|
| (X) failing group                                |
|  [state chip] name                               |
|  summary line                                    |
|  fix: fix line                                   |
|  last result: <time>                             |
|--------------------------------------------------|
| (!) warning group (same row pattern)             |
| (o) off group (same row pattern)                 |
| (.) ok group (same row pattern)                  |
+--------------------------------------------------+
| Live checks run only when pressed. No OMDb title |
| lookup or subtitle download is spent.            |
+--------------------------------------------------+
```

Button `Run live checks` (verbatim) sits in the page header, right-aligned on wide viewports and full-width below the subtitle on narrow viewports. One primary action per page; nothing else triggers network writes.

Every row, ok included, always shows name, chip, summary, and fix; no row collapses detail. The `last result: <time>` line shows only when `lastResultAt` is present. Within each state group, rows follow Wanted-2 order: library folder, Postgres, RabbitMQ, outbox relay, enrichment consumer, features consumer, OMDb, TMDb, Ollama, subtitles, ffmpeg, LocalPlay.

Responsive: single column at all widths; state chip stays on the first line with the name; summary and fix wrap below. No table layout, so no horizontal scroll.

Motion: none on load beyond the app default. Button shows a pending spinner while `POST /api/status/live` is in flight and disables repeat presses. Live rows update in place when the response lands.

## 3. Component tree

```text
StatusPage
  StatusHeader (title, subtitle, LiveButton, updated time)
  StatusGroup[state] (failing, warning, off, ok)
    StatusRow
      StateChip (ok | warning | failing | off)
      CheckName
      CheckSummary
      CheckFix (fix line with setting key as code span)
      CheckLastResult (lastResultAt only; no line when absent)
  StatusNotice (quota footnote + error/empty slots)
```

All new components live under the Status page folder; nav change only in `web/src/App.tsx`. No shared component is rewritten. No new dependency or state library; local fetch state only.

## 4. Component states

Page-level:

- Loading (initial `GET /api/status`): skeleton rows with the same row shape, header and button visible but button disabled until first load resolves.
- Loaded: groups as above. `checkedAt` renders as the `updated <time>` line.
- Load error (network or non-200, contract says 200 for any check states so this means transport failure): inline error block with retry that re-issues `GET /api/status`. Check rows from a previous successful load stay visible under the error when present.
- Live pending (after pressing the button): button spinner + disabled, rows keep old values, status region announces `Running live checks` via aria-live.
- Live error: same retry pattern against `POST /api/status/live`; cheap rows are untouched.
- Empty: not reachable with twelve fixed checks; if `checks` arrives empty, show `No checks reported.` rather than a blank page.
- Partial data: per-check exception is already normalised server-side to `failing` with the timeout or error in `summary`; the page renders it like any failing row. No client-side synthesis of states.

Row-level: every row always shows name, chip, summary, and fix. `lastResultAt` shows a relative or absolute time when present. Subtitle rows with nothing recorded show summary `no result recorded yet` and state from configuration (`ok` when configured, `off` when not), per Q4. Ffmpeg `off` when `Thumbnails:Enabled` is false shows the configured-path summary with no process affordance.

Group order and within-group Wanted-2 order are stable across live refresh and re-render.

## 5. Data needs (endpoint + fields)

Contract chain: C# DTO → `web/src/api/openapi.json` → generated `web/src/api/types.ts`. Web consumes generated types only. `state` and `kind` are string enums.

On load:

- `GET /api/status` → `StatusResponse { checks: StatusCheck[], checkedAt }`.
- Per `StatusCheck { name, kind, state, summary, fix, lastResultAt? }`: `kind` is `cheap` on this call; `state` is one of `ok | warning | failing | off`; `summary` and `fix` render verbatim; `lastResultAt` renders when present.

On demand:

- `POST /api/status/live` (button only) → same `StatusResponse` shape; rows whose `kind` is `live` refresh. Both endpoints return 200 for any combination of check states.

Keys appear as set or not set only; secret values never render. Sentinel secret-leak coverage applies to both calls.

Reason paths (not status routes, same ProblemDetails `reason` extension per ADR 0041):

- Play refusal: `POST /movies/{id}/play` 403 with `reason: local_play_disabled` or `reason: local_play_not_local` (recon: route mapped in `PlaybackEndpoints.cs:20`, boundary check at `:54`). `movieDetailsLaunch` maps each reason to its copy; reasonless 403 falls back to the disabled copy.
- Bulk import: `POST /movies/import/library` 409 with `reason: library_root_missing` (recon: endpoint in `BulkImportEndpoints.cs:22-27`). Dialog detail may name the configured path and must name fix key `Library:RootPath`.

## 6. Reason-specific UX

LocalPlay (movie-details Play path):

- `local_play_disabled`: `Local playback is disabled on this server.` (existing copy, kept).
- `local_play_not_local`: `Local playback is only available from this computer.` ([assumed], `ASSUMPTIONS.md`).
- Reasonless 403: disabled copy. No third variant, no settings link, no retry that would relaunch. The Status LocalPlay row is config-only text and never offers a launch button.

Bulk import missing root:

- Dialog body: `The library folder is missing. Set Library:RootPath to a folder that exists.` ([assumed], `ASSUMPTIONS.md`; key rendered as a code span). The dialog keeps its existing dismiss action; the fix is done outside the app (configuration), not from the dialog, since settings editing is out of scope.

Fix lines across Status rows follow the same voice: name the setting key, command, or README section (for example `Set Library:RootPath to a folder that exists`, `Run ollama pull <model>`), consistent with existing health-check wording.

## 7. Accessibility

- Landmarks: one `h1` (`Status`); nav item is a real link; the live button is a real `button`, disabled while pending.
- Keyboard: full task completion keyboard-only — reach nav `Status`, tab to `Run live checks`, dismiss dialogs. Visible focus on every control using the app focus treatment. No keyboard traps.
- Screen reader: state chips expose text, not colour alone (`Failing`, `Warning`, `Off`, `Ok`); group headings name the state and count; the `updated <time>` line and the live pending/completion announcements use a polite live region; the quota footnote is static text associated with the button by description.
- Reduced motion: spinner and row updates honour `prefers-reduced-motion`; updates apply without animation when reduced motion is requested.
- Colour and contrast: state is never colour-only; every state has a distinct label and icon shape. Contrast follows the app text treatment; fix keys render as code spans without dropping contrast.
- Forms and errors: no inputs on this page. Transport errors name what failed and the retry action in plain verbs; empty and partial states give direction, not apology.
- Touch and viewport: tap targets meet the app minimum; layout holds at 360 px without horizontal scroll; button reaches full width on narrow screens.
