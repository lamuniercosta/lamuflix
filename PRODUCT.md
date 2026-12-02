# Product

<!-- impeccable:product-schema 1 -->

## Platform

web

## Users

The owner of a local movie collection, browsing at a desk on a desktop monitor with mouse and keyboard, choosing what to watch and keeping the library in order. A TV screen is a possible later target, not a current one. Secondary audience: recruiters and engineers who see the app in screenshots or a short demo as a portfolio piece.

## Product Purpose

LamuFlix scans a local movie library on disk, enriches each title with metadata (OMDb, TMDb), and serves browsing, watchlist and playback through a React single-page app backed by a .NET API. Success for the owner: finding a movie to watch quickly and trusting what the library says about each file. Success for the portfolio: the app reads as a finished product, not a demo.

## Positioning

It is the owner's own files, not a catalogue: every title is a folder on disk with a known path and format, enriched in the background, and playable locally. Recommendations come from the owner's own likes, dislikes and watchlist.

## Operating Context

- Library view: poster grid or list, search, genre shortcuts, a filter panel (genre, cast, director, runtime, year, rating, enrichment status, sort), pagination, URL-synced filters.
- Watchlist view, For You rail, import of a folder, movie details (metadata, ratings, cast, plot, trailer, related movies, file path, manual IMDb match, remove from library).
- Per-movie flags: in watchlist, watched, liked, not interested.
- Enrichment runs in the background; a movie can be Pending, Enriched, NotFound or Failed.

## Capabilities and Constraints

- React 19, TypeScript, Vite, Tailwind 4 with hand-written CSS classes; no component library.
- Poster art comes from the metadata provider and can be missing; there is no backdrop or still imagery guaranteed per movie.
- Playback is LocalPlay on the host; it is refused when the API is reached through the Compose web container.
- Vocabulary is fixed in `CONTEXT.md` (Movie, Library, Import, Enrichment, Enrichment Status).
- Features and URLs stay as they are in a redesign; look and page layout may change.

## Brand Commitments

- Name: LamuFlix.
- The interface stays dark (confirmed 2026-11-10).
- Not binding: the current logo files, the amber accent, the glass panel, the blurred poster backdrop.
- The owner wants a bold, modern look in line with current media products and explicitly not a generic AI-generated look.

## Evidence on Hand

- Real poster art and metadata for the owner's library; a 17-movie stand-in library for local runs.
- `docs/images/library.png` shows the previous look with synthetic data.
- No testimonials, usage numbers or marketing claims exist; none may be invented.

## Product Principles

1. Filtering is the main feature (owner, 2026-11-10): search and filters are the central element of the library layout, not a featured movie. Every fact enrichment provides (genre, cast, director, year, runtime, rating, status) must be usable as a filter.
2. The posters are the content; the interface serves them.
3. The library tells the truth about each file: status, format and path are never hidden behind decoration.
4. It must hold up as a screenshot and as a daily tool.

## Accessibility & Inclusion

Keyboard operation, visible focus, reduced-motion and reduced-transparency support already exist and must be kept.
