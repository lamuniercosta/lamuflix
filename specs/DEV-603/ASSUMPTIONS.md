# DEV-603 assumed taste decisions

Every entry is a taste ruling Patron made under `specs/PRODUCT.md` §4, logged `[assumed]`. Ticket-fixed values (8/6 reveal, 600 px margin, 2.25rem row gap, `--library-grid-min` 10.5rem/9rem, title mappings, `See all {count} →`, `Rewatch` pill, `✓` glyph position, `Watched` label, end-marker sentence, DEV-538 copy) are **not** assumptions and must not be tagged as such.

| # | `[assumed]` ruling | Basis |
|---|---|---|
| A1 | `SCROLL_THROTTLE_MS = 200` for the throttled scroll fallback in `web/src/features/for-you/forYouReveal.ts`. The 8 / 6 / 600 values are ticket-fixed, not assumptions. | Patron Q5 |
| A2 | Concrete `GENRE_PLURALS` entries (e.g. `Comedy → Comedies`, `Romance → Romances`), with `{name}s` used only as the fallback for a genre the map does not carry. | Patron Q7 |
| A3 | A long `subject.name` is not truncated; the row `h2` wraps. | Patron Q7 |
| A4 | Card evidence renders as one clamped line under the title, with a `title` attribute carrying the full text. | Patron Q8 |
| A5 | The end-marker link's visible label reads `Explore`. The sentence `You've reached the end of your rows.` is ticket-fixed. | Patron Q10 |
