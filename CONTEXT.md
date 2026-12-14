# Project vocabulary

The canonical terms for this codebase. Use these words in code, specs, commits,
and conversation; when a term here and the code disagree, one of them is wrong.

`/grill-with-docs` populates this during the alignment stage - it is the output
of settling what things are called, not a form to fill in up front. Add a term
when a discussion reveals two names for one concept, or one name for two.

Format: the term, what it means here, and the names it displaces. The
`_Avoid_:` line matters most - it is what stops the old name creeping back.

---

**Movie**
_Avoid_: Filme, Film

**Library**
A set of movies on disk under LibraryOptions.RootPath.

**Candidate Movie Folder**
A directory at or below the Library root, including the root itself, containing at least one supported video file directly in it. It is imported exactly once as one Movie, and traversal continues into its subdirectories. A directory with no supported video file directly in it is only traversed, never imported. Directories reached through a link below the root are never candidates.
_Avoid_: scan folder, movie directory, container folder (for a candidate)

**Import**
_Avoid_: Criar, Create, Scan (for single folder case)

**Primary video**
The one eligible file selected from a movie folder by the shared selection rule: files directly in the folder with a supported extension, excluding files whose name carries a sample, trailer, featurette, or extras token, choosing the largest and then the ordinal-lowest full filename. Choosing it is a selection outcome, not a scan.
_Avoid_: main file, biggest file, scanned file (when meaning the selection outcome)

**Rescan**
Re-probe an existing movie folder and update only the stored Format of that existing Movie through a Movie domain method, preserving identity, folder path, title, year, metadata, enrichment state, and user flags. Distinct from Import: Rescan updates Format on an existing Movie; Import creates a Movie.
_Avoid_: re-import, refresh metadata, upsert import

**Enrichment**
_Avoid_: job, task, processing

**Enrichment Status**
Pending, Enriched, NotFound, or Failed on the Movie aggregate. `MarkEnriched`, `MarkNotFound`, and `MarkFailed` are legal only from Pending. `RequestEnrichment` is legal only from Enriched, NotFound, or Failed.
_Avoid_: state, job status

**Duplicate IMDb id**
An IMDb id held by one Movie row at a time: the unique index `IX_movies_imdb_id` admits a single holder. When enrichment resolves a movie to an id another row already holds, the movie ends as Failed with the non-retryable `duplicate_imdb_id` category. A manual match to a held id is rejected with 409 Conflict and enqueues nothing.
_Avoid_: duplicate movie, collision, conflict (unqualified)

**Failure Category**
A caller-safe taxonomy.
_Avoid_: error type, raw exception

**QuotaExhausted**
QuotaExhausted is an enrichment failure caused by denial of admission under the local OMDb daily request quota; it is distinct from provider HTTP 429 and does not itself imply deferral.
_Avoid_: RateLimited (for local quota admission denial), next-day deferral (as implied by this category alone)

**QuotaDeferred**
The settlement outcome for a movie whose metadata lookup stopped on provider quota exhaustion: it stays Pending, keeps its attempt, and is re-dispatched at `EnrichmentDeferredUntil`. It is not a failure and never enters retry.
_Avoid_: quota failure, quota retry, paused import

**EnrichmentDeferredUntil**
The persisted next-UTC-midnight instant (from the injected TimeProvider) before which a QuotaDeferred movie must not be claimed, swept, or dispatched.
_Avoid_: retry-after, next retry time, pause timestamp

**quota-deferred** (routing)
The routing action and durable queue (`enrichment.quota-deferred`) carrying the same-attempt `EnrichmentRequested` until `EnrichmentDeferredUntil`, when it dead-letters into requested.
_Avoid_: retry queue, delayed retry

**Metadata Provider**
_Avoid_: hardcoding OMDb in Core names

**Movie Aggregate**
The in-memory domain root for one library movie and its enrichment workflow. Created only through `Movie.Create`. It is not the EF Movie entity.
_Avoid_: Data.Models.Movie, EF entity

**Enrichment Attempt**
`EnrichmentAttempts` / `enrichment_attempts`: the monotonic cumulative count of successful atomic claims (processing attempts started) on a Movie aggregate. It starts at 0 and adds exactly one per successful claim; refused claims, `MarkEnriched`, `MarkNotFound`, `MarkFailed`, and `RequestEnrichment` add zero. It is preserved across manual retries and never reset. Values stored before DEV-390 can overcount historical attempts and cannot be retroactively corrected.
_Avoid_: a completed-outcome count, a retry counter that resets

**Transport Retry Attempt**
`EnrichmentRequested.Attempt`: the message sequence ordinal carried on the wire. Manual retry and stranded requeue restart it at 1; the retry policy advances it by one per retry decision. It is never copied into or used to reset the persisted counter.
_Avoid_: the persisted counter, enrichment attempts

**Stranded Movie**
A Pending movie whose enrichment claim lease has aged out, or a Pending movie left without a queued `EnrichmentRequested` message. The sweeper re-enqueues `EnrichmentRequested` without claiming.
_Avoid_: stuck job, abandoned claim

**Worker**
The `EnrichmentConsumer` hosted inside `LamuFlix.Api`. The standalone Worker project is retired.
_Avoid_: a separate host, resurrecting LamuFlix.Worker

**Sweeper**
The `StrandedMovieSweeper` hosted service. It re-enqueues stranded movies and never claims.
_Avoid_: claiming stranded movies, a second consumer

**Feature generation**
Deriving a movie plot embedding for that movie.
_Avoid_: treating plot embedding as metadata enrichment

**Feature transport attempt**
One delivery attempt in a feature-generation retry chain, restarted at 1 by recovery.
_Avoid_: EnrichmentAttempts, EnrichmentRequested.Attempt

**Feature recovery**
Identifying movies with a nonblank plot and no stored features and requesting feature generation without claiming metadata enrichment.
_Avoid_: claiming feature work, enrichment stranded reclaim for features

**Retry Queue**
`enrichment.retry`. Holds a republished attempt until `RabbitMqOptions.RetryDelay` has passed, then dead-letters it back to `enrichment.requested`. Both `Retry` and `RetryDelayed` go through it.
_Avoid_: a fixed-delay exchange, backoff queue

**Dead-Letter Queue**
`enrichment.dead-letter`. Holds work that cannot be retried: a terminal failure, an unreadable body, a failed or uncertain republish, or broker delivery-limit exhaustion. It rejects publishes when full.
_Avoid_: error queue, DLQ without the name

**Publisher Confirm**
The broker's acknowledgement that a message was stored. A confirm does not prove routing; a mandatory publish that cannot be routed fails instead. `EnqueueAsync` returns only after both settle.
_Avoid_: an ack, a broker receipt

**traceparent**
The W3C trace-context header carried in message headers, with `tracestate` when one exists. The consumer starts a span parented to it.
_Avoid_: correlation id, trace header

**Watchlist**
Membership of a Movie aggregate, independent of enrichment status. `AddToWatchlist` throws when the movie is already in the watchlist. `RemoveFromWatchlist` throws when it is absent.
_Avoid_: MinhaLista, My List

**Thumbnail**
A JPEG frame extracted at ten percent of a movie duration into the thumbnail cache by the thumbnail generator.
_Avoid_: poster, cover, preview image

**Playback**
_Avoid_: Assistir, Watch

**Playback Event**
A record of a play launch.
_Avoid_: watch log, history entry

**Recommendation**
A suggested library movie from the details page, the For You rows feed, or Related. The separate read-only **Not in your library yet** section is discovery, not a library recommendation.

**Outside-library recommendation**
A movie outside the library surfaced in the dedicated Not in your library yet For You row from TMDb recommendations contributed by eligible library seeds and by eligible marked-title seeds. A title with an Outside-library choice is excluded by exact TMDb movie ID before candidate-specific evidence resolution; same-collection siblings remain eligible. The For You rows feed and Related stay library-only.
_Avoid_: wanted movie, read-only row

**Marked-title seed**
An eligible Outside-library choice whose TMDb ID is not a library movie and whose current value is Liked it or Watched it. Its stored TMDb page-1 recommendations enter the existing outside-library contribution path with the current choice title and Liked or Watched weight. A marked TMDb ID that belongs to any library movie is dropped, and Not interested contributes no seed.
_Avoid_: library seed, negative taste signal

**Outside-library choice**
One local choice for an outside-library TMDb movie ID in Not in your library yet, recorded from the closed set of wire tokens `liked`, `watched`, and `notInterested` mapped by one Enumeration to the stored tokens `liked`, `watched`, and `not-interested`. The row stores the available title, release year, and poster snapshot with the UTC recording time, or nullable metadata when no local snapshot exists, and makes no provider call. Repeating the same choice preserves the original snapshot and UTC time; a different choice replaces that row. The choice hides only that exact movie ID. From DEV-589 a current Liked it or Watched it choice supplies a marked-title seed with its stored recommendations and current choice title; Not interested carries zero seed weight. It is row-local and is not library Feedback or a Review.
_Avoid_: rating, review, verdict

**Reason**
A caller-safe explanation attached to a recommendation. The For You rows feed places the best strong seed line first in the existing `reasons` list, followed by that pair's shared-similarity evidence; Related carries the pair's shared-similarity evidence. The seed templates are constants in `RecommendationReasonBuilder` and mirror this table:

| Seed signal | Seed reason |
| --- | --- |
| Liked | Because you liked {title} |
| Watched without review | Because you watched {title} |
| Watchlist | Because {title} is on your watchlist |

_Avoid_: the superseded For you "Matches your viewing history", "Matches your {genre} interest", and "No shared features identified" lines

**Taste Profile**
The viewing-history aggregate retained as a per-seed recency input: recency-weighted playback timestamps by movie, plus the genre preferences derived from that history. The rows feed and Related do not score against a profile centroid or blend; they rank by pairwise similarity to individual seeds and use the profile only to decay positive seed weights where playback exists. Genre preferences remain informational and are not a ranking input.
_Avoid_: taste centroid, profile blend, affinity score, plot centroid, taste profile recommendations

**Feedback**
Explicit Watched and Review actions about a movie.
_Avoid_: Not interested (as an independent state), marks, flags

**Review**
An explicit opinion about a movie with state `None`, `Liked`, or `Disliked`, independent of watching and watchlist intent. A movie holds one Review; selecting the active thumb clears it to `None`, selecting the opposite thumb switches directly. Persisted by Value and exposed on the wire by the lowercase Name (`none` / `liked` / `disliked`). Legacy Not interested routes and flags are compatibility projections of `Disliked`, never a second source of truth. Distinct from the external metadata Rating (IMDb/TMDb star value) and from an engineering code review.
_Avoid_: Rating, score, vote, reaction, like/dislike flag, code review

**Mutant linkage**
Whether the mutant Stryker activates is the one executing inside the process that runs the tests. A broken linkage makes every mutant survive regardless of test quality (DEV-382).
_Avoid_: "tests are weak" for a 0-kill run before linkage is proven

**Artifact kill**
A mutant reported Killed by a test that fails because of Stryker's instrumentation itself (e.g. ArchitectureTests rejecting injected `Stryker.*` types), not because of the mutation. The mutation gate fails on any artifact kill.
A test whose kills exceed `gates.mutation.maxKillShare` percent (default 50) of tested mutants is a suspected artifact kill, usually one that carries state across mutant runs; the gate fails on it, unless fewer than 20 mutants were tested. So is a test that killed mutants in more than `gates.mutation.maxKillFileSpan` distinct source files (default 15), at any sample size, unless its class is listed in `gates.mutation.killFileSpanExempt` with a reason; the share limit still applies to it.
_Avoid_: counting it as a kill

**Mutation receipt**
The committed, compact evidence of one mutation run: SHAs, Stryker version, effective config, mutated files, per-mutant status and killedBy names, native exits, and process and assembly identity. Bulky reports stay outside the repo.
_Avoid_: report (the full Stryker output)

**Genre weight**
The library rarity multiplier for a genre; rarer genres carry more weight in genre similarity.
_Avoid_: genre preference, genre popularity score

**GenreWeights**
An immutable table of genre weights for one library catalog snapshot.
_Avoid_: user taste weights, recommendation option weights

**Genre similarity**
The overlap of two movies genre sets, weighted by library rarity.
_Avoid_: unweighted genre overlap, overall recommendation score

**Ordered criterion**
One of Collection, Director, Themes, Plot, Cast, Genre in that fixed table order, with configured weight, value in [0, 1], matched evidence, and contribution. When Crowd is active, Crowd sits immediately after Themes and the table carries seven entries; when it is inactive or TMDb is unconfigured it is omitted and the table keeps the six. The same entries and reasons supply Related ranking, rows feed seed evidence, and collection block ranking; see [docs/recommendations.md](docs/recommendations.md).
_Avoid_: legacy year/runtime/rating/writers terms, unordered evidence, a per-caller criterion list, adding a criterion without updating both consumers

**Contribution**
`weight × value / denominator`, where the denominator is the sum of the configured weights in the current table: 15 at defaults while Crowd is inactive, 17 at defaults while Crowd is active even for unlinked pairs. The contributions always sum to Score, including when a criterion has no data.
_Avoid_: normalizing only over present criteria, a denominator that skips missing inputs, dropping the Crowd weight for unlinked pairs

**Crowd**
The TMDb-sourced, binary item-to-item similarity criterion placed immediately after Themes, weight 2 by default, value 1 for a Crowd link and 0 otherwise. It is present only while TMDb is configured and Crowd activation is on; it is never sourced from local peer history.
_Avoid_: TMDb similar lists, user ratings, a second external source, local collaborative filtering, a weighted or reciprocal link value

**Crowd link**
A relationship between two distinct library movies that exists when either movie's stored recommended TMDb IDs include the other movie's TMDb ID. Either direction yields one binary link; a movie never links to itself and a reciprocal pair earns no extra weight. Links are resolved in memory at the library feature load from persisted recommendation pairs, never during scoring.
_Avoid_: self-links, reciprocal bonus, remote lookups at scoring time, links to movies outside the library

**Recommended TMDb ID**
A TMDb movie ID from the first page of a source movie's recommendations, persisted with that source movie. It may refer to a catalogue movie outside the library and is retained so a later library addition can resolve a Crowd link without re-enriching the source.
_Avoid_: library movie ID, IMDb ID, a recommendation list that only retains in-library targets

**Crowd criterion**
The ordered-table entry that carries the Crowd value, the configured Crowd weight, an empty matched-name list, and the ticket copy as its reason: `Often liked together with {seed title}` when a seed title is supplied and `Often liked together` otherwise. The seed title is quoted as literal data.
_Avoid_: Criterion-specific reason plumbing outside the shared scorer, formats that interpret the seed title

**Crowd activation**
The `Recommendations:CrowdEnabled` switch that turns Crowd scoring on independently of TMDb enrichment, so enrichment can stay on while Crowd stays off. The checked-in default is off until DEV-545 evidence supports enabling it, and an active-only `CrowdActiveStrongMatchThreshold` can replace the strong-match bar only while Crowd is active and the value is set.
_Avoid_: tying Crowd scoring solely to `Tmdb:Enabled`, enabling by default without measured evidence, applying the Crowd-active bar while Crowd is inactive

**Themes**
Rarity-weighted keyword cosine over counted library keywords, divided by ThemesCeiling and capped at 1. Stoplisted names and keywords below MinimumKeywordMovies are excluded, and evidence lists up to three shared counted names by descending rarity.
_Avoid_: treating Keyword as a separate live weight, showing stoplisted names in reasons

**Display threshold**
The minimum value a Themes, Plot, or Genre match needs to emit a reason, in addition to a positive value (defaults 0.3 / 0.5 / 0.5). Collection, Director, and Cast need only a positive value.
_Avoid_: suppressing the score contribution of a below-threshold positive value

**Keyword-count snapshot**
The library movie total `N` and distinct keyword movie counts `n_k` from one library population, cached with genre-weights-style invalidation and a version token. One snapshot is resolved per recommendation operation and reused across its pairs.
_Avoid_: TTL-based cache lifetime, a read per pair, a schema change or new architectural layer

**Keyword**
Positive external metadata keyword ID with a trimmed display name; identity and overlap use the ID.
_Avoid_: Tag, genre, free-text keyword label without ID

**Full cast**
All valid actor names returned by the extended credits cast payload, without billing cutoff; excludes crew and character/order features.
_Avoid_: Top-billed cast, credits with crew, character list

**Base cast**
Existing primary-provider `Actors` names, retained separately for disabled/ablation parity.
_Avoid_: Overwritten cast, merged-only cast

**Franchise collection**
Exact positive `belongs_to_collection` ID with display name; never inferred from title or collection-name similarity.
_Avoid_: Title-prefix franchise, fuzzy collection match, user playlist

**Unavailable signal**
No authoritative replacement from the provider lookup: preserve the corresponding persisted signal.
_Avoid_: Empty signal, cleared signal

**Known empty**
A valid empty payload (or valid no-collection) from the provider: replace/clear that signal.
_Avoid_: Unavailable signal, failed lookup

**Trailer key**
The validated YouTube video identifier selected during metadata enrichment and stored with enriched movie metadata so the Movie Details page can embed a privacy-friendly trailer. Absence is null (including existing rows) and hides the Trailer section. Never a full provider URL.
_Avoid_: trailer URL, YouTube link, video URL, embed URL (when meaning the stored value)

**Ordered language preferences**
Explicit server-configured provider-language codes in selection priority order; no invented default language.
_Avoid_: browser Accept-Language as authority, silent default language

**Selected subtitle**
Compatible SRT in the first configured preferred language that has an eligible result.
_Avoid_: multi-language pack, best overall subtitle across all languages

**Sidecar**
Subtitle file alongside the primary video with exact basename: `Film.mkv` → `Film.srt`.
_Avoid_: language-suffixed names (`Film.eng.srt`) as BS Player autodetection

**Preparation**
Explicit per-movie acquisition/save operation, separate from byte-range video streaming.
_Avoid_: auto-download on stream, background subtitle job

**Existing track**
An authorized exact-basename SRT already on library storage; its language may be unknown.
_Avoid_: treating missing language as noMatch for an already-present file

**Sidecar subtitle**
An existing SRT file in the resolved primary video's directory whose filename matches the frozen recognition policy: case-insensitive exact stem against `<stem>.srt`, `<stem>.<suffix>.srt`, or `<stem>-<suffix>.srt`, same directory only, with one suffix token and no compound grammar.
_Avoid_: downloaded subtitle, embedded stream, recursive library search

**Subtitle track**
One selectable eligible sidecar, identified through a server-issued opaque token rather than a position or a path.
_Avoid_: ordinal index as identity, client-supplied path

**Default marker**
An exact `default` filename suffix marking a track `isDefault: true`; a server-side sorting hint only, never permission to auto-enable subtitles.
_Avoid_: automatic On, preferred language

**WebVTT**
The UTF-8 browser subtitle representation produced from eligible SRT content on request.
_Avoid_: serving raw SRT to the browser as the delivery format

**Subtitle Provider**
A named upstream source that supplies remote Subtitle Candidates for explicit viewer-selected download.
_Avoid_: treating a provider as an installed local track, sharing one provider's credentials or trust with another

**Subtitle Candidate**
A remote provider search result offered for explicit download; never an installed local
track merely because it appears in search results.
_Avoid_: subtitle match, remote track, available subtitle as an installed track

**Candidate ID**
The opaque, process-local selection token the server binds to a movie, a canonical
language code and one provider candidate. It is not a path, a URL or a raw provider file
ID, and it carries no cryptographic-security claim.
_Avoid_: file id, provider link, download URL

**Hash Match**
Affirmative provider evidence that a Subtitle Candidate matched the movie hash, shown as a
positive mark in the picker only when the provider explicitly reports it. It is distinct from
Subtitle Match Percent, which is a ranking score; missing or negative evidence shows no mark.
_Avoid_: match percent, confidence score, inferred match from release-name similarity

**Local Subtitle Track**
A discovered subtitle the viewer can select and play, including a downloaded SRT
successfully published under `Subs\`. A downloaded track carries the provider and
release name recorded with its successful download; hand-added or otherwise unrecorded
tracks keep their discovery-derived filename label. It is selectable independently of
subtitle download availability.
_Avoid_: downloaded subtitle as distinct from a local track, remote candidate

**Subtitle Match Percent**
The integer 0–100 ranking score of a subtitle candidate: 100 on a moviehash match,
otherwise the rounded distinct-token overlap of the release name against the video
filename stem. It carries no confidence claim beyond that comparison.
_Avoid_: confidence score, quality rating, similarity percentage

**Subtitle Download Availability**
The server-reported acquisition write capability and its safe reason, separate from free
language search and from playing an existing local subtitle track.
_Avoid_: download quota, provider status, save permission

**HLS Playlist Discovery**
The player's play-time `GET` of the movie's complete VOD HLS playlist, before any hls.js import. A 200 playlist text hands off to hls.js; `/problems/stream-direct-play` 409 selects the direct stream source; `/problems/stream-preparing` 503 shows Preparing and re-fetches on the ruled cadence; every other catalog answer is an Error.
_Avoid_: codec sniffing in the browser, importing hls.js before a 200 playlist, treating the stream route as the discovery probe

**HLS Required**
The `/problems/stream-hls-required` 409 answer from the direct stream route for an AC3, E-AC3 or DTS movie. It is a problem type, not the player's discovery signal.
_Avoid_: HLS unavailable, conversion needed (as a player state)

**Direct Play**
The `/problems/stream-direct-play` 409 answer from the HLS playlist route for a supported-audio movie, which selects the existing `streamSource` path. It is distinct from an HLS playlist 200.
_Avoid_: fallback stream, native HLS

**Preparing**
The player state for an HLS movie whose keyframe index is not ready yet, shown with the ruled copy while the playlist is re-fetched every 5 s for at most 15 min. Distinct from Loading, from the subtitle **Preparation** operation, and from a fragment retry.
_Avoid_: buffering forever, converting spinner, preparation (for this player state)

**Source Version**
The server's stable identity for one primary video and selected audio: resolved path, size, UTC mtime and audio ordinal. It keys the HLS scratch tree, sidecar and generated media, and is never a client-supplied path.
_Avoid_: movie id as cache key, client file path, cache-busting query

**Problem Type**
The stable `/problems/stream-*` URI in an RFC 7807 body that the player branches on together with HTTP status and request context. Titles and detail are display-only.
_Avoid_: error title as a switch, status code alone, message substring matching

**Status check**
One named dependency entry returned by the status API with `kind`, `state`, owner-facing `summary`, `fix`, and optional `lastResultAt`.
_Avoid_: treating probe-only `/health/*` responses as the owner Status page; inventing states outside `ok|warning|failing|off`

**Cheap check**
A status check that uses settings, local files, in-process health results, or already-known last results — never an outside metered call on Status page load.
_Avoid_: OMDb title lookup or OpenSubtitles download on `GET /api/status`

**Live check**
An owner-triggered check (`POST /api/status/live`) that may call outside services under the Q5/Q6 no-metered-quota and Process.Start rules, each with a 5 s timeout.
_Avoid_: spending OMDb daily title quota or OpenSubtitles download quota for status
