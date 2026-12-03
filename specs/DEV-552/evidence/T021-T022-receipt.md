# DEV-552 Phase 8 browser/screenshot receipts

## T022 screenshot

- Captured by `web/e2e/dev552-subtitle-batch.e2e.ts` test `T022 screenshot shows the home library with two providers configured` from the e2e Compose stack at `http://localhost:3000`.
- File: `specs/DEV-552/evidence/T022-home-library-two-providers.png`
- SHA-256: `cb83a7e4089c4712501572872b1d670ee0ccb3873c2a622d3b2070e2990d5602`
- Stack provider checks recorded by the same test: `omdb:failing`, `tmdb:failing`, `subtitles:ok` (all three configured; `off` is absent). `omdb`/`tmdb` are `failing`, not `off`, because that e2e seed intentionally contains failed enrichment rows; the check configuration is enabled.
- The T022 test passed in the full `scripts/run-e2e-smoke.ps1` run described below.

## T021 browser e2e

- New test: `web/e2e/dev552-subtitle-batch.e2e.ts`, title `SMOKE-001 searches, checks two rows, downloads once and shows two new tracks`.
- Fixture extension: `web/e2e/fixtures.mjs` adds a second movie-type subtitle candidate for the same seeded movie/language; `web/e2e/stub.mjs` serves it on search and accepts its download token; `web/e2e/run.mjs` passes it through the e2e context. No production C# or npm dependency changed.
- The two focused attempts via `E2E_SPEC_FILTER=dev552 npm run e2e` showed: two candidates in one group, both selections, exactly one `Download selected (2)` press, two 201 download responses with distinct track IDs, two `Done` rows, and two new player tracks in the accessibility tree. The first attempt used an unavailable native-checkbox visibility check; the second reached the final track-label assertion with labels that this branch does not compose from provider release names.
- An earlier full `pwsh -NoProfile -File scripts/run-e2e-smoke.ps1` exit code was **1** (41 passed, 3 failed). T021 failed on a pre-search baseline track-count assertion because the CC panel had not been opened yet; that ordering was corrected (open the panel and start playback before counting baseline tracks, assert against server-issued track labels). A later full run reached 43 passed / 1 failed: T021's absolute count assumed a fixed library, but a preceding e2e test leaves a downloaded subtitle in the shared library, so the new check asserts that both track IDs issued by this batch appear in the player list and were absent from the baseline.
- Two other pre-existing browser tests failed in that same full run and were given targeted fixes after the run:
  - `dev525-subtitle-search.e2e.ts` called `response.json()` on the DEV-552 opt-in SSE search response; it now asserts the `text/event-stream` content type and verifies the candidate through the rendered picker row. Its focused rerun (`E2E_SPEC_FILTER=dev525`) passed, 1/1.
  - `dev567-api-failure-toast.e2e.ts` used an unscoped `getByRole('status')` that now also matches the DEV-552 selection-count announcement; it now filters to the inline failure text. Its focused rerun (`E2E_SPEC_FILTER=dev567`) passed, 1/1.
- Final full `pwsh -NoProfile -File scripts/run-e2e-smoke.ps1` exit code: **0**, **44 passed / 0 failed** (T021 and T022 both pass). T021 evidence records two 201 downloads with distinct track IDs and labels `English (2)` / `English (3)` present in the player track list.
- **Verification disposition**: T021, T022 and T023 are checked in `specs/DEV-552/tasks.md`; T024 remains open for Phase 9. The non-e2e `lamuflix` web container was paused only while the e2e stack needed port 3000 and restarted immediately after each run.
