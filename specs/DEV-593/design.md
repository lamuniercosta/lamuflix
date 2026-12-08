# DEV-593 design: subtitle side panel + Find subtitles popup

**Status**: Phase 2 step 4 · **Ticket**: DEV-593 (size L, `ui:`) · **Sources**: `brief.md` (Q1–Q6, frozen scope),
`CONCLUSIONS.md` (6 Patron rulings, zero open decisions), `spec.md` (FR-001–FR-033, SC-001–SC-010),
`plan.md`, `data-model.md`, Maestri notes `DEV-593` / `recon-DEV-593`. No new decision is taken here;
every section below restates the closed grill. Visual direction follows `frontend-design` (Operate-mode
refinement: preserve the incumbent player identity and ticket-pinned copy; spend the change budget on
dialog readability) with `web-design-guidelines` as the a11y checklist.

## 1. Route map and URL structure

No new route. Both surfaces are in-player UI states on the existing browser-player route (unchanged):

- Existing player route (unchanged) → `BrowserPlayer` → CC button toggles `SubtitlePanel`
  (`tab: 'subtitles' | 'options'`).
- Same player state + `FindSubtitlesDialog` open (modal state owned by the player, scoped to
  the movie and that dialog opening; closed by close button / Escape / backdrop).

Deep-linking, history entries, and query params are out of scope: the dialog is transient per
`brief.md` Q4.

**Search and batch lifetime (brief Q4; plan Approach Q4 lifecycle).** Opening the popup starts
one search session scoped to the movie and that dialog opening, fanning out by preferred
language across all enabled providers (added languages and per-language Retry are explicit
actions that extend it). Explicit dismiss always closes the popup and restores focus; dialog-only
search work detaches or is cancelled on dismiss. A submitted batch is movie-scoped and owned
outside the dialog lifetime by the existing player / acquisition-hook boundary (`BrowserPlayer`
with `useSubtitleAcquisition` / `subtitleAcquisition`; targeted hook/helper edits allowed under
the Q3 envelope where ticket behaviour requires them). `FindSubtitlesDialog` renders that
batch state and owns none of it. The batch runs to completion for the same movie across
dismissal under the existing movie-scoped single-flight claim; reopening during the same
batch shows its progress with submit disabled and no duplicate submission; a batch from a
previous movie cannot update the newly shown movie. Each dialog opening carries a unique
search generation that guards provider result/error/settle writes and is invalidated on
dismissal or navigation, so late results populate neither a reopened dialog for the same
movie nor a newly shown movie.

## 2. Layout wireframes

### 2a. CC side panel (player width ≥ ~36rem)

```text
+----------------------------------------------------------+
| player video area                        | PANEL (~22rem) |
|                                          | [Subtitles|Opt] |
|                                          |               [x]|
|                                          | Off  ( )        |
|                                          | English         |
|                                          |  ( ) Movie.Grou |
|                                          |      p.2020.BluR |
|                                          |      ay · BSPlay |
|                                          |      er          |
|                                          | German          |
|                                          |  (•) Film.Gruppe |
|                                          |      .2020.WEB · |
|                                          |      OpenSubtitl |
|                                          |      es          |
|                                          | [Find more      |
|                                          |  subtitles]     |
|------------------------------------------|                 |
| control bar (play, seek, volume, CC, FS) |                 |
+----------------------------------------------------------+
```

Panel docks right, from player top to just above the control bar; stays inside the player at
every size and in fullscreen (FR-001–FR-003). No search controls, provider summaries, or quota
lines anywhere in the panel (FR-007). No-tracks state: the list area reads “the movie has no
subtitles yet” with the same **Find more subtitles** button below it (FR-006).

### 2b. Find subtitles dialog (player width ≥ ~36rem)

Desktop table keeps five separate cells per row: tick, Release, Match, Downloads, Provider.

```text
+----------------------------------------------------------+
| player (video keeps playing, dimmed backdrop)            |
|  +----------------------------------------------------+  |
|  | Find subtitles · Dune (2021)                  [x]  |  |
|  | [+ Add language]                                     |  |
|  | English (12 · 3 of 4 providers answered)             |  |
|  | tick | Release                 | Match   | Dls  | Prov |  |
|  | [x]  | Dune.2021.1080p.BluRay  | 98%     | 1.2k | BSPl |  |
|  |      | .x264                   | + Exact |      | ayer |  |
|  |      |                         |  file   |      |      |  |
|  | [ ]  | Dune.2021.WEB.H264      | 87%     | 340  | OS.. |  |
|  | German (4)                                           |  |
|  | …                                                    |  |
|  | 4 providers answered · BSPlayer not answering        |  |
|  | · Details        | 2 selected · uses 1 of 17 left [Download 2] |
|  +----------------------------------------------------+  |
+----------------------------------------------------------+
```

Dialog is ~90% of player width up to ~64rem and up to ~85% of player height, rendered inside
the player boundary so it shows in fullscreen (FR-009). Footer: provider line left, download
bar right (visible only with ≥ 1 ticked row). Quota and provider summaries live only in the
footer provider line, Details, and the spend line. Row-level ineligibility reasons (the
"On this movie" / out-of-quota reset-where-known text on the row) and the single read-only
reason line above the table are required row/reason content, not quota or provider summaries,
and stay visually separate from the footer placement. No quota or provider summary text appears
in the side panel or above the first result group (FR-021, SC-004); the read-only reason line
and in-row reasons are the only ticket-required exceptions to that placement rule.

### 2c. Narrow player (< ~36rem) and fullscreen

- Narrow: panel takes the full player width; dialog fills the player. Result rows stack
  below ~36rem but keep their table/header associations and accessible checkbox names:
  Release keeps its full wrapping value on line 1; Match, Downloads, and Provider stay
  separately legible as labelled meta items on line 2 (no per-row Get button is added,
  per FR-018). Stacked rows keep every tick a labelled checkbox with its accessible
  name intact (FR-030).
- Fullscreen (1920×1080 receipt): identical to 2a/2b inside the fullscreen player box; dialog
  and panel never escape the player boundary (SC-005).

## 3. Component tree

All production paths under `web/src/features/playback/` (`brief.md` Q3 envelope):

```text
BrowserPlayer.tsx            (player integration, focus return target, hotkey arbitration)
├── SubtitlePanel.tsx        (region, tabs, close; unchanged chrome, taller panel)
│   ├── SubtitlesTab.tsx     (installed tracks only: Off, DEV-553 groups, Find more button)
│   └── SubtitleOptions.tsx  (delay + caption style; unchanged apart from panel height)
└── FindSubtitlesDialog.tsx  (NEW; dialog sections below are internal to this file;
                               styled by the existing SubtitlesTab.css + theme tokens)
    ├── DialogHeader         (internal; title, + Add language, close button)
    ├── SearchGroup[language] (internal; heading + count + answering progress / Retry; rows table)
    │   └── ResultRow        (internal; row-click label > checkbox; Release / Match / Downloads / Provider)
    ├── ProviderLine + Details (internal; per-provider name, state, failure reason, quota + reset)
    └── DownloadBar          (internal; count, metered spend, Download and play / Download n; progress)
```

State and behavior reuse the existing acquisition seam (`useSubtitleAcquisition` +
`subtitleAcquisition`) with targeted hook/helper edits only where ticket behaviour requires
them (Q3 envelope). The dialog renders search/batch state owned by the player / hook
boundary and owns none of it: dialog-only search detaches on dismiss, while a submitted
movie-scoped batch outlives dismissal under the synchronous single-flight claim and is
reused on reopen with duplicate submission prevented and tracks refreshed once at terminal
settlement, activating the first successful row of the display-order snapshot. Styling uses
the existing `SubtitlesTab.css` and theme tokens (no new tokens); Release cells wrap and
never truncate (SC-003 / FR-005 / FR-017).

## 4. Component states

| Surface | Loading (searching) | Empty | Error | Partial data |
|---|---|---|---|---|
| Subtitles tab | N/A (no search on open, FR-008) | “the movie has no subtitles yet” + Find more (FR-006, same copy as §2a) | Track-list fetch failure keeps panel open with existing error copy | N/A |
| Dialog groups | Heading shows “n of m providers answered”, rows stream in (FR-014, FR-020) | “No results” line in that language group (FR-020) | Group heading offers Retry; named provider in footer line + Details; video keeps playing (FR-020, FR-028) | Answered groups render while others still stream; `searchCompleted` settles the rest |
| Result rows | `waiting` during batch | N/A | `failed` + reason / `expired` on the row; batch continues (FR-023) | Unticked rows stay interactive; successes flip to “On this movie” on partial failure (FR-025) |
| Download bar | Progress (“2 of 3 done…”); reopen during batch shows progress, submit disabled so no duplicate submission (FR-023, FR-026) | Hidden with 0 ticked (FR-022) | Batch failure keeps dialog open on failed/expired rows (FR-025) | N/A |
| Read-only library | N/A | N/A | One reason line above the table, all ticks disabled, results still shown (FR-019) | N/A |
| Quota exhausted | N/A | N/A | Rows untickable with reset time where known; message never stops video (FR-019, FR-028) | Metered spend line only when the selection spends metered quota (FR-022) |

Batch close rule: all-success → dialog closes, panel shows new tracks with the first
display-order success active; any failure/expiry → dialog stays open (FR-024–FR-026).
Dismiss during a submitted batch does not cancel it; reopen shows its progress.

## 5. Data needs (endpoint + fields, generated types only)

Web consumes the existing subtitle routes through the existing generated TypeScript
contracts (pickup-HEAD check per `plan.md` Phase B; the restored recon carries no route or
generated-shape inventory, so no literal route, DTO, or field set is pinned here). Compass
contract check binds to these endpoint + field needs; Cog regenerates nothing new (FR-031).

- **Subtitle languages**: preferred-language order and **+ Add language** options (existing
  generated language contracts supply the names/codes).
- **Installed tracks for the movie**: installed-only tab content and the “On this movie”
  match test (provider + release name + language equality against the DEV-553 record).
- **Search stream for the movie**: one dialog-scoped session fanning out by language;
  per-provider settled outcomes (provider identity, state, reason, quota) with candidate
  rows (candidate identity, language, release name, match percent incl. hash-match
  evidence, download count, provider identity), download availability, and a terminal
  settled-provider count; groups render incrementally (FR-014, FR-016–FR-017).
- **Download batch for the movie**: serial viewer-initiated submission of the
  display-order snapshot through the existing download route, with per-row waiting/done/
  failure/expiry, batch progress, a single track-list refresh, and first-success
  activation; quota left/reset feeds the “resets at …” row/footer copy and the metered
  spend line (FR-023–FR-024).
- **Dialog title** (`Find subtitles · <title> (<year>)`): title + year from the existing
  player movie context — no new fetch, no new field.

Reuse seam at pickup: the existing acquisition hook/helpers (`useSubtitleAcquisition` /
`subtitleAcquisition`) plus the generated contracts above; targeted hook/helper edits only
where ticket behaviour requires them (Q3 envelope).

## 6. Keyboard navigation and accessibility (a11y)

- **Dialog semantics**: `role="dialog"`, accessible name = dialog title; announced on open
  (FR-030). Group headings, Retry buttons, and Details are natively labelled; every tick is a
  labelled checkbox (`subtitleSelectCandidateLabel`), the download button announces the count
  (`subtitleSelectedCountCopy`). Provider/release strings, row reasons, and reset text render
  as literal text (markup-shaped content never enters the HTML tree; proven by a
  markup-shaped witness). Row body, native checkbox, checkbox label, and Space each produce
  exactly one native toggle per action (FR-018, FR-030).
- **Focus**: trapped inside the dialog while open; close (button / page Escape / backdrop)
  always dismisses through the one common dismiss path, retains the CC panel, and returns
  focus to **Find more subtitles** exactly once (FR-011, FR-013). Panel tabs keep the
  existing arrow/Home/End roving pattern (`SubtitlePanel.tsx`).
- **Hotkeys**: player hotkeys suppressed while open — Space toggles the focused checkbox
  instead of pausing, arrows never seek (FR-013). A page-delivered Escape dismisses only
  the open dialog (modal precedence); the application never initiates a fullscreen exit
  from the modal Escape handler. Native Chromium fullscreen may exit without a reliable
  page keydown, so a `fullscreenchange` exit with the dialog open re-enters the same
  common dismiss path: dialog dismissed once, CC panel retained, **Find more subtitles**
  refocused once, dialog-only search detached/cancelled once, playback state and position
  unchanged. The two event paths are coordinated so dismissal, search detachment, and
  focus return each happen once.
- **Backdrop**: the backdrop consumes its dismissing pointer interaction so the
  pause/seek handlers underneath cannot receive it (FR-011/FR-012); playback state and
  position are unchanged by all three dismissal controls.
- **Keyboard-only flow**: open CC → choose track → open dialog → tick rows → download →
  Escape, end to end without a pointer (SC-006; ticket “Must keep working”).
- **Visible focus**: `:focus-visible` outlines on tabs, close, Add language, checkboxes, rows,
  Retry, Details, and download bar, following the existing player focus style (no new token).
- **Motion**: video never pauses; no auto-animation added; `prefers-reduced-motion` disables
  transitions.
- **Readability**: Release always wraps, never truncates — no ellipsis in any Release cell
  (`scrollWidth <= clientWidth`, SC-003), including a long unbroken Release token in the
  existing per-cell browser proof; the shrinkable Release cell uses `overflow-wrap: anywhere`
  with `min-width: 0` on the relevant item (FR-017, SC-003). Tabular numerals for
  Match/Downloads; captions stay visible when controls auto-hide (FR-029).
- **Responsive / touch**: full-width panel and filling dialog below ~36rem; row tap targets
  ≥ 44px; stacked row layout keeps Match/Downloads/Provider legible at 480×800 with
  table/header associations and accessible checkbox names intact; the 480×800 receipt keeps
  the narrow screen-reader witnesses for row labels and selected-count announcements (T011).

## 7. Evidence binding (for verification seats)

- SC-001: panel first screen at 1366×768 shows Off + first track (no scroll) — §2a ordering.
- SC-002: dialog first screen at 1366×768 shows ≥ 6 result rows — compact group headings,
  wrapped (not truncated) rows.
- SC-003: per-cell `scrollWidth <= clientWidth`, no ellipsis — §3 wrap rule.
- SC-004: no quota/provider summary text in panel or above first group — §2a/§2b placement.
- SMOKE-001–004 map to §4 rows top to bottom; the keyboard-only flow maps to §6.
- Dismissal: T007/T008 prove modal precedence, focus return, and backdrop pointer isolation
  (backdrop consumes the dismissing click; pause/seek never fire); the windowed T018
  partial-failure Escape proof is kept.
- Video keeps playing behind the dialog in every receipt; fullscreen receipts prove the
  in-player boundary at 1920×1080 (five layouts total: 1920×1080, 1366×768, 1024×768,
  480×800, plus 1920×1080 fullscreen — the existing 15 layout screenshots stay intact).
  A separate real Chromium interaction receipt covers native fullscreen exit with the popup
  open: popup dismissed via the common path, CC panel retained, **Find more subtitles**
  focused, playback uninterrupted.
