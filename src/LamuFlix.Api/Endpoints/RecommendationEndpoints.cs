using LamuFlix.Core.Library;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Recommendations;
using LamuFlix.Core.Options;
using LamuFlix.Core.Pipeline;
using LamuFlix.Core.Ports;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LamuFlix.Api.Endpoints;

internal static class RecommendationEndpoints
{
    private const string LoggerCategory = "LamuFlix.Api.Endpoints.RecommendationEndpoints";

    private const int DefaultTake = 10;
    private const string TakeKey = "take";
    private const string OffsetKey = "offset";
    private const string ExcludeKey = "exclude";
    private const string PageKey = "page";
    private const string PageSizeKey = "pageSize";
    private const string SortKey = "sort";
    private const string SeedKey = "seed";
    private const string DecadeKey = "decade";

    internal static RouteGroupBuilder MapRecommendationEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/movies/{id:int}/recommendations", GetRecommendationsAsync)
            .WithName("GetRecommendations")
            .WithSummary("Get recommendations for a library movie")
            .Produces<List<RecommendedMovieDto>>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);

        api.MapGet("/recommendations/rows", GetRecommendationRowsAsync)
            .WithName("GetRecommendationRows")
            .WithSummary("Get the composed For You rows feed")
            .Produces<RecommendationRowsDto>();

        api.MapGet("/recommendations/for-you", GetForYouRecommendationsAsync)
            .WithName("GetForYouRecommendations")
            .WithSummary("Get personalized recommendations from the taste profile")
            .Produces<ForYouRecommendationsPageDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        api.MapGet("/recommendations/not-in-library", GetOutsideLibraryRecommendationsAsync)
            .WithName("GetOutsideLibraryRecommendations")
            .WithSummary("Get recommendations outside the library")
            .Produces<OutsideLibraryRecommendationsResponseDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest);

        api.MapPut("/recommendations/not-in-library/{tmdbId:int}/choice", RecordOutsideLibraryChoiceAsync)
            .WithName("RecordOutsideLibraryChoice")
            .WithSummary("Record a local choice for an outside-library title")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        api.MapDelete("/recommendations/not-in-library/{tmdbId:int}/choice", RemoveOutsideLibraryChoiceAsync)
            .WithName("RemoveOutsideLibraryChoice")
            .WithSummary("Remove a local choice for an outside-library title")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        return api;
    }

    private static async Task<Results<Ok<OutsideLibraryRecommendationsResponseDto>, BadRequest>> GetOutsideLibraryRecommendationsAsync(
        HttpRequest request,
        IQueryHandler<GetOutsideLibraryRecommendationsQuery, GetOutsideLibraryRecommendationsResult> handler,
        IOptions<TmdbOptions> tmdb,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        var query = ParseOutsideLibraryQuery(request.Query);

        cancellationToken.ThrowIfCancellationRequested();

        if (!tmdb.Value.Enabled || string.IsNullOrWhiteSpace(tmdb.Value.ApiKey))
        {
            RecommendationEndpointLog.TmdbDisabled(loggerFactory.CreateLogger(LoggerCategory));
            return TypedResults.Ok(new OutsideLibraryRecommendationsResponseDto(
                [],
                query.Page,
                query.PageSize,
                0,
                new OutsideLibraryFacetsResponseDto([], [])));
        }

        var result = await handler.HandleAsync(query, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        return TypedResults.Ok(ToResponseDto(result.Page));
    }

    private static async Task<Ok<RecommendationRowsDto>> GetRecommendationRowsAsync(
        IQueryHandler<GetRecommendationRowsQuery, GetRecommendationRowsResult> handler,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var result = await handler.HandleAsync(new GetRecommendationRowsQuery(), cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        return TypedResults.Ok(ToDto(result));
    }

    private static RecommendationRowsDto ToDto(GetRecommendationRowsResult result) =>
        new(result.HasSeeds, [.. result.Rows.Select(ToDto)]);

    private static RecommendationRowDto ToDto(RecommendationComposedRow row) =>
        new(
            row.Key,
            row.Kind.Name,
            row.Rewatch,
            row.Subject is null ? null : new RecommendationRowSubjectDto(row.Subject.Id, row.Subject.Name),
            row.SeeAll is null ? null : ToDto(row.SeeAll),
            [.. row.Items.Select(item => new RecommendationRowItemDto(ToDto(item.Movie), item.Evidence))]);

    private static RecommendationRowSeeAllDto ToDto(RecommendationSeeAllTarget target) =>
        new(
            target.GenreIds,
            target.DirectorId,
            target.ActorIds,
            target.Sort?.Name,
            target.Direction?.Name,
            target.Count);

    private static MovieSummaryResponse ToDto(MovieSummary summary) =>
        new(
            summary.Id.Value,
            summary.Title,
            summary.PosterUrl,
            summary.ReleaseYear,
            summary.Runtime,
            summary.ImdbRating,
            summary.EnrichmentStatus,
            summary.IsInWatchlist,
            summary.IsWatched,
            summary.IsNotInterested,
            summary.Review.Name,
            summary.FailedCategory?.Code,
            summary.FailedCategory?.SafeDescription);

    private static async Task<Results<NoContent, BadRequest>> RecordOutsideLibraryChoiceAsync(
        int tmdbId,
        SetOutsideLibraryChoiceRequest? request,
        ICommandHandler<RecordOutsideLibraryChoiceCommand, Unit> handler,
        CancellationToken cancellationToken)
    {
        ThrowIfInvalidTmdbId(tmdbId);

        if (!OutsideLibraryChoice.TryFromWireValue(request?.Choice, out var choice))
        {
            throw new BadHttpRequestException("'choice' must be 'liked', 'watched' or 'notInterested'.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        await handler.HandleAsync(new RecordOutsideLibraryChoiceCommand(tmdbId, choice), cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<NoContent> RemoveOutsideLibraryChoiceAsync(
        int tmdbId,
        ICommandHandler<RemoveOutsideLibraryChoiceCommand, Unit> handler,
        CancellationToken cancellationToken)
    {
        ThrowIfInvalidTmdbId(tmdbId);

        cancellationToken.ThrowIfCancellationRequested();
        await handler.HandleAsync(new RemoveOutsideLibraryChoiceCommand(tmdbId), cancellationToken);
        return TypedResults.NoContent();
    }

    private static void ThrowIfInvalidTmdbId(int tmdbId)
    {
        if (tmdbId <= 0)
        {
            throw new BadHttpRequestException("'tmdbId' must be a positive TMDb movie identifier.");
        }
    }

    private static async Task<Results<Ok<ForYouRecommendationsPageDto>, BadRequest>> GetForYouRecommendationsAsync(
        HttpRequest request,
        IQueryHandler<GetForYouRecommendationsQuery, ForYouRecommendationsPage> handler,
        IOptions<RecommendationOptions> options,
        CancellationToken cancellationToken)
    {
        var take = ParseTake(request.Query, options.Value.CandidatePoolSize);
        var offset = ParseOffset(request.Query);
        var excludedMovieIds = ParseExcludedMovieIds(request.Query, options.Value.MaxExcludeCount);

        cancellationToken.ThrowIfCancellationRequested();

        var page = await handler.HandleAsync(
            new GetForYouRecommendationsQuery(take, offset, excludedMovieIds), cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        return TypedResults.Ok(new ForYouRecommendationsPageDto(
            [.. page.Items.Select(item => ToDto(item, item.StartedCollectionId))],
            page.HasMore,
            page.HasSeeds));
    }

    private static async Task<Results<Ok<List<RecommendedMovieDto>>, BadRequest, NotFound>> GetRecommendationsAsync(
        int id,
        HttpRequest request,
        IMovieRepository movies,
        IQueryHandler<GetRecommendationsQuery, ImmutableList<RecommendedMovie>> handler,
        IOptions<RecommendationOptions> options,
        CancellationToken cancellationToken)
    {
        var take = ParseTake(request.Query, options.Value.CandidatePoolSize);

        if (!MovieId.TryCreate(id, out var movieId))
        {
            throw new NotFoundException();
        }

        cancellationToken.ThrowIfCancellationRequested();

        var selected = await movies.GetAsync(movieId, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        if (selected is null)
        {
            throw new NotFoundException();
        }

        if (selected.Status == EnrichmentStatus.Pending)
        {
            return TypedResults.Ok(new List<RecommendedMovieDto>());
        }

        var recommended = await handler.HandleAsync(new GetRecommendationsQuery(movieId, take), cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        return TypedResults.Ok<List<RecommendedMovieDto>>([.. recommended.Select(item => ToDto(item))]);
    }

    private static GetOutsideLibraryRecommendationsQuery ParseOutsideLibraryQuery(IQueryCollection query) =>
        new(
            ParseOutsideLibraryPage(query),
            ParseOutsideLibraryPageSize(query),
            ParseOutsideLibrarySort(query),
            ParseOutsideLibrarySeeds(query),
            ParseOutsideLibraryDecades(query));

    private static int ParseOutsideLibraryPage(IQueryCollection query)
    {
        var page = ParseOutsideLibraryInteger(query, PageKey, 1);
        if (page < 1)
        {
            throw new BadHttpRequestException($"'{PageKey}' must be a single positive integer.");
        }

        return page;
    }

    private static int ParseOutsideLibraryPageSize(IQueryCollection query)
    {
        var pageSize = ParseOutsideLibraryInteger(query, PageSizeKey, 20);
        if (pageSize is < 1 or > 100)
        {
            throw new BadHttpRequestException($"'{PageSizeKey}' must be a single integer between 1 and 100.");
        }

        return pageSize;
    }

    private static int ParseOutsideLibraryInteger(IQueryCollection query, string key, int defaultValue)
    {
        var raw = SingleOutsideLibraryValue(query, key);
        if (raw is null)
        {
            return defaultValue;
        }

        if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
        {
            throw new BadHttpRequestException($"'{key}' must be a single integer.");
        }

        return value;
    }

    private static OutsideLibrarySort ParseOutsideLibrarySort(IQueryCollection query)
    {
        var raw = SingleOutsideLibraryValue(query, SortKey);
        if (raw is null)
        {
            return OutsideLibrarySort.Match;
        }

        if (!OutsideLibrarySort.TryFromName(raw, false, out var sort) || sort is null)
        {
            throw new BadHttpRequestException($"'{SortKey}' must be one of 'match', 'title' or 'year'.");
        }

        return sort;
    }

    private static IReadOnlyList<string> ParseOutsideLibrarySeeds(IQueryCollection query)
    {
        if (!query.TryGetValue(SeedKey, out var values))
        {
            return [];
        }

        var seeds = new List<string>();
        foreach (var raw in values)
        {
            if (string.IsNullOrWhiteSpace(raw) || !IsCanonicalOutsideLibrarySeed(raw))
            {
                throw new BadHttpRequestException(
                    $"'{SeedKey}' must be 'movie:' or 'tmdb:' followed by a canonical positive integer.");
            }

            seeds.Add(raw);
        }

        return seeds;
    }

    private static IReadOnlyList<int> ParseOutsideLibraryDecades(IQueryCollection query)
    {
        if (!query.TryGetValue(DecadeKey, out var values))
        {
            return [];
        }

        var decades = new List<int>();
        foreach (var raw in values)
        {
            if (string.IsNullOrWhiteSpace(raw) || !IsCanonicalOutsideLibraryDecade(raw, out var decade))
            {
                throw new BadHttpRequestException(
                    $"'{DecadeKey}' must be a canonical four-digit year divisible by ten.");
            }

            decades.Add(decade);
        }

        return decades;
    }

    private static string? SingleOutsideLibraryValue(IQueryCollection query, string key)
    {
        if (!query.TryGetValue(key, out var values))
        {
            return null;
        }

        if (values.Count != 1 || string.IsNullOrWhiteSpace(values[0]))
        {
            throw new BadHttpRequestException($"'{key}' must be a single non-empty value.");
        }

        return values[0];
    }

    private static bool IsCanonicalOutsideLibrarySeed(string raw)
    {
        var separator = raw.IndexOf(':');
        if (separator <= 0)
        {
            return false;
        }

        var prefix = raw[..separator];
        return prefix is "movie" or "tmdb"
            && IsCanonicalPositiveId(raw[(separator + 1)..]);
    }

    private static bool IsCanonicalPositiveId(string value)
    {
        if (value.Length == 0 || value[0] == '0')
        {
            return false;
        }

        foreach (var character in value)
        {
            if (character is < '0' or > '9')
            {
                return false;
            }
        }

        return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0;
    }

    private static bool IsCanonicalOutsideLibraryDecade(string raw, out int decade)
    {
        decade = 0;
        if (raw.Length != 4 || raw[0] == '0')
        {
            return false;
        }

        foreach (var character in raw)
        {
            if (character is < '0' or > '9')
            {
                return false;
            }
        }

        return int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out decade)
            && decade % 10 == 0;
    }

    private static OutsideLibraryRecommendationsResponseDto ToResponseDto(OutsideLibraryPageResult page) =>
        new(
            [.. page.Items.Select(ToOutsideLibraryCardDto)],
            page.Page,
            page.PageSize,
            page.TotalCount,
            new OutsideLibraryFacetsResponseDto(
                [.. page.Facets.Seeds.Select(seed => new OutsideLibrarySeedFacetResponseDto(seed.Key, seed.Title, seed.Count))],
                [.. page.Facets.Decades.Select(facet => new OutsideLibraryDecadeFacetResponseDto(facet.Decade, facet.Count))]));

    private static OutsideLibraryRecommendationResponseDto ToOutsideLibraryCardDto(
        OutsideLibraryRecommendation card) =>
        new(
            card.TmdbId,
            card.Title,
            card.ReleaseYear,
            card.PosterPath,
            card.Reason,
            [.. card.Seeds.Select(seed => new OutsideLibrarySeedResponseDto(seed.Key, seed.Title))]);

    private static int ParseTake(IQueryCollection query, int candidatePoolSize)
    {
        var take = DefaultTake;

        if (query.TryGetValue(TakeKey, out var values))
        {
            if (values.Count != 1
                || !int.TryParse(values[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
            {
                throw new BadHttpRequestException($"'{TakeKey}' must be a single integer.");
            }

            take = parsed;
        }

        if (take < 1 || take > candidatePoolSize)
        {
            throw new BadHttpRequestException(
                $"'{TakeKey}' must be between 1 and the configured candidate pool size.");
        }

        return take;
    }

    private static int ParseOffset(IQueryCollection query)
    {
        if (!query.TryGetValue(OffsetKey, out var values))
        {
            return 0;
        }

        if (values.Count != 1
            || !int.TryParse(values[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var offset)
            || offset < 0)
        {
            throw new BadHttpRequestException($"'{OffsetKey}' must be a single nonnegative integer.");
        }

        return offset;
    }

    private static ImmutableHashSet<MovieId> ParseExcludedMovieIds(IQueryCollection query, int maxExcludeCount)
    {
        if (!query.TryGetValue(ExcludeKey, out var values))
        {
            return ImmutableHashSet<MovieId>.Empty;
        }

        if (values.Count > maxExcludeCount)
        {
            throw new BadHttpRequestException($"'{ExcludeKey}' must contain no more than the configured maximum number of values.");
        }

        var ids = ImmutableHashSet.CreateBuilder<MovieId>();
        foreach (var value in values)
        {
            if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id)
                || !MovieId.TryCreate(id, out var movieId))
            {
                throw new BadHttpRequestException($"'{ExcludeKey}' values must be valid movie IDs.");
            }

            ids.Add(movieId);
        }

        return ids.ToImmutable();
    }

    private static RecommendedMovieDto ToDto(RecommendedMovie recommendedMovie, int? startedCollectionId = null)
    {
        var summary = recommendedMovie.Summary;

        return new RecommendedMovieDto(
            summary.Id.Value,
            summary.Title,
            summary.PosterUrl,
            summary.ReleaseYear,
            summary.Runtime,
            summary.ImdbRating,
            summary.EnrichmentStatus,
            summary.IsInWatchlist,
            summary.IsWatched,
            summary.IsNotInterested,
            summary.Review.Name,
            recommendedMovie.Score,
            [.. recommendedMovie.Evidence.Select(ToEvidenceDto)],
            ToSeedDto(recommendedMovie.Seed),
            startedCollectionId);
    }

    private static RecommendationSeedDto? ToSeedDto(RecommendationSeed? seed) =>
        seed is null ? null : new RecommendationSeedDto(seed.MovieId, seed.Title, Signal(seed.Signal));

    private static RecommendationSeedSignal Signal(SeedSignal signal) =>
        signal switch
        {
            SeedSignal.Liked => RecommendationSeedSignal.Liked,
            SeedSignal.WatchedWithoutReview => RecommendationSeedSignal.Watched,
            SeedSignal.Watchlist => RecommendationSeedSignal.Watchlist,
            _ => throw new ArgumentOutOfRangeException(nameof(signal), signal, "Unknown seed signal."),
        };

    private static RecommendationEvidenceDto ToEvidenceDto(RecommendationEvidence evidence) =>
        new(evidence.Criterion, evidence.Text, evidence.MatchedNames);

    // ReSharper disable NotAccessedPositionalProperty.Local // Serialized by System.Text.Json as the wire shape, never read in code
    private sealed record OutsideLibraryRecommendationsResponseDto(
        OutsideLibraryRecommendationResponseDto[] Items,
        int Page,
        int PageSize,
        int TotalCount,
        OutsideLibraryFacetsResponseDto Facets);

    private sealed record OutsideLibraryRecommendationResponseDto(
        int TmdbId,
        string Title,
        int? ReleaseYear,
        string? PosterPath,
        string Reason,
        OutsideLibrarySeedResponseDto[] Seeds);

    private sealed record OutsideLibrarySeedResponseDto(string Key, string Title);

    private sealed record OutsideLibraryFacetsResponseDto(
        OutsideLibrarySeedFacetResponseDto[] Seeds,
        OutsideLibraryDecadeFacetResponseDto[] Decades);

    private sealed record OutsideLibrarySeedFacetResponseDto(string Key, string Title, int Count);

    private sealed record OutsideLibraryDecadeFacetResponseDto(int Decade, int Count);
    // ReSharper restore NotAccessedPositionalProperty.Local
}
