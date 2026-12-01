# DEV-559 assumptions

Taste rulings Patron accepted as Keel's recommendation. Each can be changed at Gate 1 without reopening the grill.

- [assumed] (Q3) Screenshot caption under the image: "Library view with the synthetic stand-in library (placeholder movies, not real data)."
- [assumed] (Q5) The credits section is headed "Data sources". It sits after the operations links at the end of the README top block.
- [assumed] (Q7) "What it does today" wording comes from the CHANGELOG `v0.1.0` entry: library browse, details and watchlist; OMDb and TMDb enrichment; recommendations; in-browser playback with subtitles; local playback (gated by `Features:LocalPlay`); home deployment.
- [assumed] (Q7) "What it does not do" wording: no sign-in or second user; no requesting or downloading new movies; no transcoding (or "no video transcoding" under the Q7 DEV-572 rule); movies only; loopback only.
- [assumed] (Q1) Operations file names: `docker-compose.md`, `windows-daily-driver.md`, `home-deployment.md`, `subtitles.md`, `ollama-embeddings.md`, `library-relative-upgrade.md`, `verification.md`, `observability.md`, `local-dotnet-tools.md`.
- [assumed] (Phase B drift) Tenth operations file name for README H2 'Shared service fakes and operator test modes': `shared-service-fakes.md`.
