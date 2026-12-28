/**
 * AUTO-GENERATED FILE — DO NOT EDIT DIRECTLY.
 *
 * Source:     src/api/openapi.json
 * Regenerate: npm run generate:api
 *
 * Any manual changes will be overwritten by the generator.
 */

export interface paths {
  "/api/movies": {
    /** Browse movies using the canonical library query string keys. */
    get: operations["BrowseMovies"];
  };
  "/api/movies/{id}": {
    /** Retrieve the details of a single movie by its identifier. */
    get: operations["GetMovieDetails"];
    /** Remove a movie from the library, leaving the file on disk. */
    delete: operations["DeleteMovie"];
  };
  "/api/movies/{id}/thumbnail": {
    /** Stream the cached thumbnail JPEG for a movie. */
    get: operations["GetMovieThumbnail"];
  };
  "/api/movies/{id}/stream": {
    /** Stream the primary video file of a movie. */
    get: operations["StreamMovie"];
  };
  "/api/movies/{id}/stream/hls/index.m3u8": {
    /** Get the complete VOD HLS playlist for a movie. */
    get: operations["GetHlsPlaylist"];
  };
  "/api/movies/{id}/stream/hls/init.mp4": {
    /** Get the canonical fMP4 init segment for an HLS movie. */
    get: operations["GetHlsInit"];
  };
  "/api/movies/{id}/stream/hls/seg-{segment}.m4s": {
    /** Get a stream-copied fMP4 HLS segment for a movie. */
    get: operations["GetHlsSegment"];
  };
  "/api/subtitles/languages": {
    /** List the supported subtitle languages with the configured preferences first. */
    get: operations["ListSubtitleLanguages"];
  };
  "/api/movies/{id}/subtitles/search": {
    /** Search the subtitle provider for ranked candidates in one supported language. */
    get: operations["SearchMovieSubtitles"];
  };
  "/api/movies/{id}/subtitles": {
    /** List the eligible sidecar subtitle tracks of a movie. */
    get: operations["ListMovieSubtitleTracks"];
  };
  "/api/movies/{id}/subtitles/{trackId}/content": {
    /** Serve one eligible sidecar subtitle track converted to WebVTT. */
    get: operations["GetMovieSubtitleContent"];
  };
  "/api/movies/{id}/subtitles/{trackId}/timing": {
    /** Report the measured subtitle delay for one eligible sidecar subtitle track. */
    get: operations["GetMovieSubtitleTiming"];
  };
  "/api/movies/{id}/subtitles/download": {
    /** Download one selected subtitle candidate into the movie Subs folder. */
    post: operations["DownloadMovieSubtitle"];
  };
  "/api/movies/{id}/subtitles/sidecar": {
    /** Serve the existing exact-basename sidecar subtitle of a movie without acquisition. */
    get: operations["GetMovieSubtitleSidecar"];
  };
  "/api/movies/import": {
    /** Import a movie folder into the library. */
    post: operations["ImportMovie"];
  };
  "/api/movies/import/candidates": {
    /** List library folders not yet imported. */
    get: operations["ListImportCandidates"];
  };
  "/api/movies/import/library": {
    /** Import selected library folders and retry failed enrichments. */
    post: operations["ImportLibraryFolders"];
  };
  "/api/movies/rescan": {
    /** Re-probe every stored movie folder and refresh changed formats. */
    post: operations["RescanLibrary"];
  };
  "/api/movies/{id}/rescan": {
    /** Re-probe a movie folder and refresh its stored format. */
    post: operations["RescanMovie"];
  };
  "/api/movies/{id}/enrichment": {
    /** Request a metadata enrichment retry for a movie. */
    post: operations["RequestEnrichment"];
  };
  "/api/movies/{id}/imdb": {
    /** Match a movie to a user-supplied IMDb id and request enrichment. */
    put: operations["MatchMovieImdbId"];
  };
  "/api/movies/{id}/watchlist": {
    /** Add a movie to the watchlist. */
    post: operations["AddToWatchlist"];
    /** Remove a movie from the watchlist. */
    delete: operations["RemoveFromWatchlist"];
  };
  "/api/movies/{id}/play": {
    /** Start local playback of a movie. */
    post: operations["PlayMovie"];
  };
  "/api/playback/capabilities": {
    /** Report the effective local playback capability. */
    get: operations["GetPlaybackCapabilities"];
  };
  "/api/genres": {
    /** List the stored genres. */
    get: operations["GetGenres"];
  };
  "/api/folder-collections": {
    /** List the on-disk collection folders with current members. */
    get: operations["GetFolderCollections"];
  };
  "/api/people": {
    /** List the stored actor people. */
    get: operations["GetPeople"];
  };
  "/api/directors": {
    /** List the stored directors linked to at least one movie. */
    get: operations["GetDirectors"];
  };
  "/api/movies/{id}/watched": {
    /** Mark a movie as watched. */
    post: operations["MarkWatched"];
    /** Remove the watched mark from a movie. */
    delete: operations["UnmarkWatched"];
  };
  "/api/movies/{id}/not-interested": {
    /** Mark a movie as not interested. */
    post: operations["MarkNotInterested"];
    /** Remove the not-interested mark from a movie. */
    delete: operations["UnmarkNotInterested"];
  };
  "/api/movies/{id}/review": {
    /** Set the review for a movie. */
    put: operations["SetMovieReview"];
  };
  "/api/movies/{id}/recommendations": {
    /** Get recommendations for a library movie */
    get: operations["GetRecommendations"];
  };
  "/api/recommendations/rows": {
    /** Get the composed For You rows feed */
    get: operations["GetRecommendationRows"];
  };
  "/api/recommendations/not-in-library": {
    /** Get recommendations outside the library */
    get: operations["GetOutsideLibraryRecommendations"];
  };
  "/api/recommendations/not-in-library/{tmdbId}/choice": {
    /** Record a local choice for an outside-library title */
    put: operations["RecordOutsideLibraryChoice"];
    /** Remove a local choice for an outside-library title */
    delete: operations["RemoveOutsideLibraryChoice"];
  };
  "/api/version": {
    /** Report the running release and commit metadata. */
    get: operations["GetVersion"];
  };
  "/api/status": {
    /** Report cheap status checks for every dependency. */
    get: operations["GetStatus"];
  };
  "/api/status/live": {
    /** Run live status checks without metered provider calls. */
    post: operations["RunLiveStatusChecks"];
  };
}

export type webhooks = Record<string, never>;

export interface components {
  schemas: {
    BrowseMoviesResponse: {
      items: components["schemas"]["MovieSummaryResponse"][];
      /** Format: int32 */
      totalCount: number | string;
    };
    DirectorDto: {
      /** Format: int32 */
      id: number | string;
      name: string;
      /** Format: int32 */
      movieCount: number | string;
    };
    /** @enum {string} */
    EnrichmentStatus: "Pending" | "Enriched" | "NotFound" | "Failed";
    EnrichmentStatusChangedDto: {
      /** Format: int32 */
      id: number;
      enrichmentStatus: components["schemas"]["EnrichmentStatus"];
    };
    FolderCollectionDto: {
      name: string;
      /** Format: int32 */
      movieCount: number | string;
    };
    GenreDto: {
      /** Format: int32 */
      id: number | string;
      name: string;
      /** Format: int32 */
      movieCount: number | string;
    };
    ImportCandidatesResponse: {
      newFolders: string[];
    };
    ImportFolderFailureDto: {
      folder: string;
      reason: string;
    };
    ImportLibraryRequest: {
      folders: null | string[];
      retryFailed: boolean;
    };
    ImportLibraryResponse: {
      /** Format: int32 */
      imported: number | string;
      /** Format: int32 */
      skipped: number | string;
      /** Format: int32 */
      retried: number | string;
      failures: components["schemas"]["ImportFolderFailureDto"][];
    };
    ImportMovieRequest: {
      folderPath: string;
    };
    MatchImdbIdRequest: {
      imdbId: null | string;
    };
    MovieDetailsResponse: {
      /** Format: int32 */
      id: number | string;
      title: string;
      path: string;
      format: string;
      metadata: null | components["schemas"]["MovieMetadataResponse"];
      isInWatchlist: boolean;
      isWatched: boolean;
      isNotInterested: boolean;
      review: string;
      enrichmentStatus: components["schemas"]["EnrichmentStatus"];
      failureCategory: null | string;
      failureMessage: null | string;
    };
    MovieMetadataResponse: {
      title: string;
      synopsis: null | string;
      /** Format: int32 */
      releaseYear: null | number | string;
      /** Format: int32 */
      runtime: null | number | string;
      /** Format: double */
      imdbRating: null | number | string;
      imdbId: null | string;
      posterUrl: null | string;
      /** Format: int16 */
      rottenTomatoesRating: null | number | string;
      /** Format: int16 */
      metaScore: null | number | string;
      directors: string[];
      actors: string[];
      writers: string[];
      genres: string[];
      collectionName: null | string;
      trailerKey: null | string;
    };
    MovieSummaryResponse: {
      /** Format: int32 */
      id: number | string;
      title: string;
      posterUrl: null | string;
      /** Format: int32 */
      releaseYear: null | number | string;
      /** Format: int32 */
      runtime: null | number | string;
      /** Format: double */
      imdbRating: null | number | string;
      enrichmentStatus: components["schemas"]["EnrichmentStatus"];
      isInWatchlist: boolean;
      isWatched: boolean;
      isNotInterested: boolean;
      review: string;
      failureCategory: null | string;
      failureMessage: null | string;
    };
    OutsideLibraryDecadeFacetResponseDto: {
      /** Format: int32 */
      decade: number | string;
      /** Format: int32 */
      count: number | string;
    };
    OutsideLibraryFacetsResponseDto: {
      seeds: components["schemas"]["OutsideLibrarySeedFacetResponseDto"][];
      decades: components["schemas"]["OutsideLibraryDecadeFacetResponseDto"][];
    };
    OutsideLibraryRecommendationResponseDto: {
      /** Format: int32 */
      tmdbId: number | string;
      title: string;
      /** Format: int32 */
      releaseYear: null | number | string;
      posterPath: null | string;
      reason: string;
      seeds: components["schemas"]["OutsideLibrarySeedResponseDto"][];
    };
    OutsideLibraryRecommendationsResponseDto: {
      items: components["schemas"]["OutsideLibraryRecommendationResponseDto"][];
      /** Format: int32 */
      page: number | string;
      /** Format: int32 */
      pageSize: number | string;
      /** Format: int32 */
      totalCount: number | string;
      facets: components["schemas"]["OutsideLibraryFacetsResponseDto"];
    };
    OutsideLibrarySeedFacetResponseDto: {
      key: string;
      title: string;
      /** Format: int32 */
      count: number | string;
    };
    OutsideLibrarySeedResponseDto: {
      key: string;
      title: string;
    };
    PersonDto: {
      /** Format: int32 */
      id: number | string;
      name: string;
    };
    PlaybackCapabilitiesDto: {
      localPlayEnabled: boolean;
    };
    ProblemDetails: {
      type?: null | string;
      title?: null | string;
      /** Format: int32 */
      status?: null | number | string;
      detail?: null | string;
      instance?: null | string;
      providers?: ({
          providerId?: string;
          state?: string;
          reason?: string;
          quota?: ({
            remainingDownloads?: null | number;
            /** Format: date-time */
            resetAtUtc?: null | string;
          }) | null;
        })[];
      reason?: string;
      traceId?: string;
    };
    RecommendationEvidenceDto: {
      criterion: string;
      text: string;
      matchedNames: string[];
    };
    RecommendationRowDto: {
      key: string;
      /** @enum {string} */
      kind: "actor" | "becauseYouLiked" | "decadeLoved" | "director" | "genreLoved" | "genreToWatch" | "highestRated" | "highlyRated" | "recent" | "romcomsLoved" | "series" | "short";
      rewatch: boolean;
      subject: null | components["schemas"]["RecommendationRowSubjectDto"];
      seeAll: null | components["schemas"]["RecommendationRowSeeAllDto"];
      items: components["schemas"]["RecommendationRowItemDto"][];
    };
    RecommendationRowItemDto: {
      movie: components["schemas"]["MovieSummaryResponse"];
      evidence: null | string;
    };
    RecommendationRowsDto: {
      hasSeeds: boolean;
      rows: components["schemas"]["RecommendationRowDto"][];
    };
    RecommendationRowSeeAllDto: {
      genreIds?: null | ((number | string)[]);
      /** Format: int32 */
      directorId?: null | number | string;
      actorIds?: null | ((number | string)[]);
      /** @enum {string} */
      sort?: "Added";
      /** @enum {string} */
      direction?: "Descending";
      /** Format: int32 */
      count: number | string;
    };
    RecommendationRowSubjectDto: {
      /** Format: int32 */
      id: number | string;
      name: string;
    };
    RecommendationSeedDto: {
      /** Format: int32 */
      movieId: number | string;
      title: string;
      signal: components["schemas"]["RecommendationSeedSignal"];
    };
    /** @enum {unknown} */
    RecommendationSeedSignal: "liked" | "watched" | "watchlist";
    RecommendedMovieDto: {
      /** Format: int32 */
      id: number | string;
      title: string;
      posterUrl: null | string;
      /** Format: int32 */
      releaseYear: null | number | string;
      /** Format: int32 */
      runtime: null | number | string;
      /** Format: double */
      imdbRating: null | number | string;
      enrichmentStatus: components["schemas"]["EnrichmentStatus"];
      isInWatchlist: boolean;
      isWatched: boolean;
      isNotInterested: boolean;
      review: string;
      /** Format: double */
      score: number | string;
      evidence: components["schemas"]["RecommendationEvidenceDto"][];
      seed?: null | components["schemas"]["RecommendationSeedDto"];
    };
    RescanLibraryResponse: {
      /** Format: int32 */
      changed: number | string;
      /** Format: int32 */
      unchanged: number | string;
      /** Format: int32 */
      failed: number | string;
      failedMovieIds: (number | string)[];
    };
    RescanMovieResponse: {
      /** Format: int32 */
      movieId: number | string;
      changed: boolean;
      oldFormat: string;
      newFormat: string;
    };
    SetMovieReviewRequest: {
      review: null | string;
    };
    SetOutsideLibraryChoiceRequest: {
      /** @enum {string} */
      choice: "liked" | "watched" | "notInterested";
    };
    StatusCheck: {
      name: string;
      kind: components["schemas"]["StatusKind"];
      state: components["schemas"]["StatusState"];
      summary: string;
      fix: string;
      /** Format: date-time */
      lastResultAt?: null | string;
    };
    /** @enum {string} */
    StatusKind: "cheap" | "live";
    StatusResponse: {
      checks: components["schemas"]["StatusCheck"][];
      /** Format: date-time */
      checkedAt: string;
      version: null | string;
      commit: string;
      keySet: string;
    };
    /** @enum {string} */
    StatusState: "ok" | "warning" | "failing" | "off";
    /** Format: binary */
    Stream: string;
    SubtitleDownloadAvailabilityDto: {
      enabled: boolean;
      reason: string;
    };
    SubtitleDownloadRequest: {
      candidateId: null | string;
    };
    SubtitleDownloadResponse: {
      track: components["schemas"]["SubtitleTrackDto"];
      quota: components["schemas"]["SubtitleQuotaDto"];
    };
    SubtitleLanguageOptionDto: {
      code: string;
      englishName: string;
      nativeName: string;
    };
    SubtitleLanguagesResponse: {
      defaultLanguage: null | string;
      languages: components["schemas"]["SubtitleLanguageOptionDto"][];
      preferredLanguageCodes: string[];
    };
    SubtitleProviderOutcomeDto: {
      providerId: string;
      state: string;
      reason: string;
      quota: null | components["schemas"]["SubtitleQuotaDto"];
    };
    SubtitleProviderSettledEventDto: {
      provider: components["schemas"]["SubtitleProviderOutcomeDto"];
      candidates: components["schemas"]["SubtitleSearchCandidateDto"][];
      downloadAvailability: components["schemas"]["SubtitleDownloadAvailabilityDto"];
    };
    SubtitleQuotaDto: {
      /** Format: int32 */
      remainingDownloads: null | number | string;
      /** Format: date-time */
      resetAtUtc: null | string;
    };
    SubtitleSearchCandidateDto: {
      candidateId: string;
      language: string;
      releaseName: string;
      /** Format: int32 */
      matchPercent: number | string;
      /** Format: int32 */
      downloadCount: number | string;
      providerId: string;
      hashMatch: boolean;
    };
    SubtitleSearchResponse: {
      candidates: components["schemas"]["SubtitleSearchCandidateDto"][];
      quota: components["schemas"]["SubtitleQuotaDto"];
      downloadAvailability: components["schemas"]["SubtitleDownloadAvailabilityDto"];
      providers: components["schemas"]["SubtitleProviderOutcomeDto"][];
    };
    SubtitleSearchStreamCompletedDto: {
      /** Format: int32 */
      settledProviderCount: number;
    };
    SubtitleTimingDto: {
      status: string;
      /** Format: int32 */
      delayMs: number | string;
    };
    SubtitleTrackDto: {
      id: string;
      label: string;
      language: string;
      isDefault: boolean;
      provider: null | string;
      releaseName: null | string;
    };
    VersionDto: {
      release: null | string;
      commit: string;
    };
  };
  responses: never;
  parameters: never;
  requestBodies: never;
  headers: never;
  pathItems: never;
}

export type $defs = Record<string, never>;

export type external = Record<string, never>;

export interface operations {

  /** Browse movies using the canonical library query string keys. */
  BrowseMovies: {
    parameters: {
      query: {
        Text?: string;
        GenreIds?: string[];
        ActorIds?: string[];
        DirectorId?: string;
        RuntimeMin?: string;
        RuntimeMax?: string;
        RuntimeIncludeUnknown?: string;
        YearMin?: string;
        YearMax?: string;
        MinRating?: string;
        MaxRating?: string;
        Statuses?: string[];
        InWatchlist?: string;
        FolderCollection?: string;
        sort: "Title" | "Year" | "Rating" | "Runtime" | "Added";
        direction: "Ascending" | "Descending";
        page: number;
        pageSize: number;
      };
    };
    responses: {
      /** @description OK */
      200: {
        content: {
          "application/json": components["schemas"]["BrowseMoviesResponse"];
        };
      };
      /** @description Unprocessable Entity */
      422: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
    };
  };
  /** Retrieve the details of a single movie by its identifier. */
  GetMovieDetails: {
    parameters: {
      path: {
        id: number;
      };
    };
    responses: {
      /** @description OK */
      200: {
        content: {
          "application/json": components["schemas"]["MovieDetailsResponse"];
        };
      };
      /** @description Not Found */
      404: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
    };
  };
  /** Remove a movie from the library, leaving the file on disk. */
  DeleteMovie: {
    parameters: {
      path: {
        id: number;
      };
    };
    responses: {
      /** @description No Content */
      204: {
        content: never;
      };
      /** @description Not Found */
      404: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
    };
  };
  /** Stream the cached thumbnail JPEG for a movie. */
  GetMovieThumbnail: {
    parameters: {
      path: {
        id: number;
      };
    };
    responses: {
      /** @description OK */
      200: {
        content: {
          "image/jpeg": string;
        };
      };
      /** @description Not Found */
      404: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
    };
  };
  /** Stream the primary video file of a movie. */
  StreamMovie: {
    parameters: {
      path: {
        id: number;
      };
    };
    responses: {
      /** @description OK */
      200: {
        content: {
          "application/octet-stream": components["schemas"]["Stream"];
        };
      };
      /** @description Partial Content */
      206: {
        content: {
          "application/octet-stream": components["schemas"]["Stream"];
        };
      };
      /** @description Bad Request */
      400: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Forbidden */
      403: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Not Found */
      404: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description HLS required (/problems/stream-hls-required) */
      409: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Range Not Satisfiable */
      416: {
        content: never;
      };
      /** @description Internal Server Error */
      500: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
    };
  };
  /** Get the complete VOD HLS playlist for a movie. */
  GetHlsPlaylist: {
    parameters: {
      path: {
        id: number;
      };
    };
    responses: {
      /** @description OK */
      200: {
        content: {
          "application/vnd.apple.mpegurl": string;
        };
      };
      /** @description Stream not found (/problems/stream-not-found) */
      404: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Direct play (/problems/stream-direct-play) */
      409: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Stream generation failed (/problems/stream-generation-failed) */
      500: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Preparing (/problems/stream-preparing) */
      503: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
    };
  };
  /** Get the canonical fMP4 init segment for an HLS movie. */
  GetHlsInit: {
    parameters: {
      path: {
        id: number;
      };
    };
    responses: {
      /** @description OK */
      200: {
        content: {
          "video/mp4": components["schemas"]["Stream"];
        };
      };
      /** @description Stream not found (/problems/stream-not-found) */
      404: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Stream generation failed (/problems/stream-generation-failed) */
      500: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Stream busy (/problems/stream-busy) */
      503: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
    };
  };
  /** Get a stream-copied fMP4 HLS segment for a movie. */
  GetHlsSegment: {
    parameters: {
      path: {
        id: number;
        segment: number;
      };
    };
    responses: {
      /** @description OK */
      200: {
        content: {
          "video/iso.segment": components["schemas"]["Stream"];
        };
      };
      /** @description Stream not found (/problems/stream-not-found) */
      404: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Stream generation failed (/problems/stream-generation-failed) */
      500: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Stream busy (/problems/stream-busy) */
      503: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
    };
  };
  /** List the supported subtitle languages with the configured preferences first. */
  ListSubtitleLanguages: {
    responses: {
      /** @description OK */
      200: {
        content: {
          "application/json": components["schemas"]["SubtitleLanguagesResponse"];
        };
      };
      /** @description Internal Server Error */
      500: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
    };
  };
  /** Search the subtitle provider for ranked candidates in one supported language. */
  SearchMovieSubtitles: {
    parameters: {
      query: {
        language: string;
      };
      path: {
        id: number;
      };
    };
    responses: {
      /** @description OK */
      200: {
        content: {
          "application/json": components["schemas"]["SubtitleSearchResponse"];
          "text/event-stream": components["schemas"]["SubtitleProviderSettledEventDto"] | components["schemas"]["SubtitleSearchStreamCompletedDto"];
        };
      };
      /** @description Bad Request */
      400: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Forbidden */
      403: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Not Found */
      404: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Conflict */
      409: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Unprocessable Entity */
      422: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Too Many Requests */
      429: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Internal Server Error */
      500: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Bad Gateway */
      502: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Gateway Timeout */
      504: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
    };
  };
  /** List the eligible sidecar subtitle tracks of a movie. */
  ListMovieSubtitleTracks: {
    parameters: {
      path: {
        id: number;
      };
    };
    responses: {
      /** @description OK */
      200: {
        content: {
          "application/json": components["schemas"]["SubtitleTrackDto"][];
        };
      };
      /** @description Bad Request */
      400: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Forbidden */
      403: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Not Found */
      404: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Internal Server Error */
      500: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
    };
  };
  /** Serve one eligible sidecar subtitle track converted to WebVTT. */
  GetMovieSubtitleContent: {
    parameters: {
      path: {
        id: number;
        trackId: string;
      };
    };
    responses: {
      /** @description OK */
      200: {
        content: {
          "text/vtt; charset=utf-8": string;
        };
      };
      /** @description Bad Request */
      400: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Forbidden */
      403: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Not Found */
      404: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Unprocessable Entity */
      422: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Internal Server Error */
      500: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
    };
  };
  /** Report the measured subtitle delay for one eligible sidecar subtitle track. */
  GetMovieSubtitleTiming: {
    parameters: {
      path: {
        id: number;
        trackId: string;
      };
    };
    responses: {
      /** @description OK */
      200: {
        content: {
          "application/json": components["schemas"]["SubtitleTimingDto"];
        };
      };
      /** @description Bad Request */
      400: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Forbidden */
      403: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Not Found */
      404: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Internal Server Error */
      500: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
    };
  };
  /** Download one selected subtitle candidate into the movie Subs folder. */
  DownloadMovieSubtitle: {
    parameters: {
      path: {
        id: number;
      };
    };
    requestBody: {
      content: {
        "application/json": components["schemas"]["SubtitleDownloadRequest"];
      };
    };
    responses: {
      /** @description Created */
      201: {
        content: {
          "application/json": components["schemas"]["SubtitleDownloadResponse"];
        };
      };
      /** @description Bad Request */
      400: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Forbidden */
      403: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Not Found */
      404: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Conflict */
      409: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Unprocessable Entity */
      422: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Too Many Requests */
      429: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Internal Server Error */
      500: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Bad Gateway */
      502: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Gateway Timeout */
      504: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
    };
  };
  /** Serve the existing exact-basename sidecar subtitle of a movie without acquisition. */
  GetMovieSubtitleSidecar: {
    parameters: {
      path: {
        id: string;
      };
    };
    responses: {
      /** @description OK */
      200: {
        content: {
          "application/x-subrip": string;
        };
      };
      /** @description Bad Request */
      400: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Forbidden */
      403: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Not Found */
      404: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Unprocessable Entity */
      422: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Internal Server Error */
      500: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
    };
  };
  /** Import a movie folder into the library. */
  ImportMovie: {
    requestBody: {
      content: {
        "application/json": components["schemas"]["ImportMovieRequest"];
      };
    };
    responses: {
      /** @description Accepted */
      202: {
        content: never;
      };
      /** @description Bad Request */
      400: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Not Found */
      404: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Conflict */
      409: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Unprocessable Entity */
      422: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
    };
  };
  /** List library folders not yet imported. */
  ListImportCandidates: {
    responses: {
      /** @description OK */
      200: {
        content: {
          "application/json": components["schemas"]["ImportCandidatesResponse"];
        };
      };
      /** @description Internal Server Error */
      500: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
    };
  };
  /** Import selected library folders and retry failed enrichments. */
  ImportLibraryFolders: {
    requestBody: {
      content: {
        "application/json": components["schemas"]["ImportLibraryRequest"];
      };
    };
    responses: {
      /** @description OK */
      200: {
        content: {
          "application/json": components["schemas"]["ImportLibraryResponse"];
        };
      };
      /** @description Bad Request */
      400: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Conflict */
      409: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Unprocessable Entity */
      422: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
    };
  };
  /** Re-probe every stored movie folder and refresh changed formats. */
  RescanLibrary: {
    responses: {
      /** @description OK */
      200: {
        content: {
          "application/json": components["schemas"]["RescanLibraryResponse"];
        };
      };
      /** @description Bad Request */
      400: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
    };
  };
  /** Re-probe a movie folder and refresh its stored format. */
  RescanMovie: {
    parameters: {
      path: {
        id: number | string;
      };
    };
    responses: {
      /** @description OK */
      200: {
        content: {
          "application/json": components["schemas"]["RescanMovieResponse"];
        };
      };
      /** @description Bad Request */
      400: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Not Found */
      404: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Conflict */
      409: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Unprocessable Entity */
      422: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
    };
  };
  /** Request a metadata enrichment retry for a movie. */
  RequestEnrichment: {
    parameters: {
      path: {
        id: number | string;
      };
    };
    responses: {
      /** @description Accepted */
      202: {
        content: never;
      };
      /** @description Bad Request */
      400: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Not Found */
      404: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Conflict */
      409: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Unprocessable Entity */
      422: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
    };
  };
  /** Match a movie to a user-supplied IMDb id and request enrichment. */
  MatchMovieImdbId: {
    parameters: {
      path: {
        id: number | string;
      };
    };
    requestBody: {
      content: {
        "application/json": components["schemas"]["MatchImdbIdRequest"];
      };
    };
    responses: {
      /** @description Accepted */
      202: {
        content: never;
      };
      /** @description Bad Request */
      400: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Not Found */
      404: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Conflict */
      409: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Unprocessable Entity */
      422: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
    };
  };
  /** Add a movie to the watchlist. */
  AddToWatchlist: {
    parameters: {
      path: {
        id: number | string;
      };
    };
    responses: {
      /** @description No Content */
      204: {
        content: never;
      };
      /** @description Bad Request */
      400: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Not Found */
      404: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Conflict */
      409: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Unprocessable Entity */
      422: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
    };
  };
  /** Remove a movie from the watchlist. */
  RemoveFromWatchlist: {
    parameters: {
      path: {
        id: number | string;
      };
    };
    responses: {
      /** @description No Content */
      204: {
        content: never;
      };
      /** @description Bad Request */
      400: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Not Found */
      404: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Conflict */
      409: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Unprocessable Entity */
      422: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
    };
  };
  /** Start local playback of a movie. */
  PlayMovie: {
    parameters: {
      path: {
        id: number | string;
      };
    };
    responses: {
      /** @description No Content */
      204: {
        content: never;
      };
      /** @description Bad Request */
      400: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Forbidden */
      403: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Not Found */
      404: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Conflict */
      409: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Unprocessable Entity */
      422: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
    };
  };
  /** Report the effective local playback capability. */
  GetPlaybackCapabilities: {
    responses: {
      /** @description OK */
      200: {
        content: {
          "application/json": components["schemas"]["PlaybackCapabilitiesDto"];
        };
      };
    };
  };
  /** List the stored genres. */
  GetGenres: {
    responses: {
      /** @description OK */
      200: {
        content: {
          "application/json": components["schemas"]["GenreDto"][];
        };
      };
    };
  };
  /** List the on-disk collection folders with current members. */
  GetFolderCollections: {
    responses: {
      /** @description OK */
      200: {
        content: {
          "application/json": components["schemas"]["FolderCollectionDto"][];
        };
      };
    };
  };
  /** List the stored actor people. */
  GetPeople: {
    parameters: {
      query: {
        role: "actor";
        search?: string;
        limit?: number;
        actorIds?: number[];
        movieId?: number;
      };
    };
    responses: {
      /** @description OK */
      200: {
        content: {
          "application/json": components["schemas"]["PersonDto"][];
        };
      };
      /** @description Unprocessable Entity */
      422: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
    };
  };
  /** List the stored directors linked to at least one movie. */
  GetDirectors: {
    responses: {
      /** @description OK */
      200: {
        content: {
          "application/json": components["schemas"]["DirectorDto"][];
        };
      };
    };
  };
  /** Mark a movie as watched. */
  MarkWatched: {
    parameters: {
      path: {
        id: number | string;
      };
    };
    responses: {
      /** @description No Content */
      204: {
        content: never;
      };
      /** @description Bad Request */
      400: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Not Found */
      404: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Conflict */
      409: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Unprocessable Entity */
      422: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
    };
  };
  /** Remove the watched mark from a movie. */
  UnmarkWatched: {
    parameters: {
      path: {
        id: number | string;
      };
    };
    responses: {
      /** @description No Content */
      204: {
        content: never;
      };
      /** @description Bad Request */
      400: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Not Found */
      404: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Conflict */
      409: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Unprocessable Entity */
      422: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
    };
  };
  /** Mark a movie as not interested. */
  MarkNotInterested: {
    parameters: {
      path: {
        id: number | string;
      };
    };
    responses: {
      /** @description No Content */
      204: {
        content: never;
      };
      /** @description Bad Request */
      400: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Not Found */
      404: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Conflict */
      409: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Unprocessable Entity */
      422: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
    };
  };
  /** Remove the not-interested mark from a movie. */
  UnmarkNotInterested: {
    parameters: {
      path: {
        id: number | string;
      };
    };
    responses: {
      /** @description No Content */
      204: {
        content: never;
      };
      /** @description Bad Request */
      400: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Not Found */
      404: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Conflict */
      409: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Unprocessable Entity */
      422: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
    };
  };
  /** Set the review for a movie. */
  SetMovieReview: {
    parameters: {
      path: {
        id: number | string;
      };
    };
    requestBody: {
      content: {
        "application/json": components["schemas"]["SetMovieReviewRequest"];
      };
    };
    responses: {
      /** @description No Content */
      204: {
        content: never;
      };
      /** @description Bad Request */
      400: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Not Found */
      404: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Unprocessable Entity */
      422: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
    };
  };
  /** Get recommendations for a library movie */
  GetRecommendations: {
    parameters: {
      query?: {
        /** @description The inclusive upper bound is the configured RecommendationOptions.CandidatePoolSize, which caps take and does not size any candidate load. */
        take?: number;
      };
      path: {
        id: number;
      };
    };
    responses: {
      /** @description OK */
      200: {
        content: {
          "application/json": components["schemas"]["RecommendedMovieDto"][];
        };
      };
      /** @description Bad Request */
      400: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Not Found */
      404: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
    };
  };
  /** Get the composed For You rows feed */
  GetRecommendationRows: {
    responses: {
      /** @description OK */
      200: {
        content: {
          "application/json": components["schemas"]["RecommendationRowsDto"];
        };
      };
    };
  };
  /** Get recommendations outside the library */
  GetOutsideLibraryRecommendations: {
    parameters: {
      query?: {
        page?: number;
        pageSize?: number;
        sort?: "match" | "title" | "year";
        seed?: string[];
        decade?: number[];
      };
    };
    responses: {
      /** @description OK */
      200: {
        content: {
          "application/json": components["schemas"]["OutsideLibraryRecommendationsResponseDto"];
        };
      };
      /** @description Bad Request */
      400: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
    };
  };
  /** Record a local choice for an outside-library title */
  RecordOutsideLibraryChoice: {
    parameters: {
      path: {
        tmdbId: number;
      };
    };
    requestBody?: {
      content: {
        "application/json": null | components["schemas"]["SetOutsideLibraryChoiceRequest"];
      };
    };
    responses: {
      /** @description No Content */
      204: {
        content: never;
      };
      /** @description Bad Request */
      400: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Unprocessable Entity */
      422: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
    };
  };
  /** Remove a local choice for an outside-library title */
  RemoveOutsideLibraryChoice: {
    parameters: {
      path: {
        tmdbId: number;
      };
    };
    responses: {
      /** @description No Content */
      204: {
        content: never;
      };
      /** @description Bad Request */
      400: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
      /** @description Unprocessable Entity */
      422: {
        content: {
          "application/problem+json": components["schemas"]["ProblemDetails"];
        };
      };
    };
  };
  /** Report the running release and commit metadata. */
  GetVersion: {
    responses: {
      /** @description OK */
      200: {
        content: {
          "application/json": components["schemas"]["VersionDto"];
        };
      };
    };
  };
  /** Report cheap status checks for every dependency. */
  GetStatus: {
    responses: {
      /** @description OK */
      200: {
        content: {
          "application/json": components["schemas"]["StatusResponse"];
        };
      };
    };
  };
  /** Run live status checks without metered provider calls. */
  RunLiveStatusChecks: {
    responses: {
      /** @description OK */
      200: {
        content: {
          "application/json": components["schemas"]["StatusResponse"];
        };
      };
    };
  };
}
