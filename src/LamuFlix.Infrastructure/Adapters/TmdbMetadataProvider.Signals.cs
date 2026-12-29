using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Recommendations;
using LamuFlix.Core.Ports;
using LamuFlix.Infrastructure.Persistence;

namespace LamuFlix.Infrastructure.Adapters;

public sealed partial class TmdbMetadataProvider
{
    private const string MalformedKeywords = "malformed keywords payload";
    private const string MalformedCredits = "malformed credits payload";
    private const string MalformedRecommendations = "malformed recommendations page";
    private const string RecommendationsRequestFailed = "recommendations request failed";

    private async Task<SignalBundle> FetchSignalsAsync(Response detailsBody, int movieId, bool hasCollection, CancellationToken ct)
    {
        var useCombined = detailsBody.Id == movieId;
        var keywords = (useCombined ? CombinedKeywords(detailsBody, movieId) : null) ?? await ReadKeywordsAsync(movieId, ct);
        var credits = (useCombined ? CombinedCredits(detailsBody, movieId) : null) ?? await ReadCreditsAsync(movieId, ct);
        var recommendations = (useCombined ? CombinedRecommendations(detailsBody, movieId) : null) ?? await ReadRecommendationsAsync(movieId, ct);
        if (!keywords.Failed && !credits.Failed)
        {
            healthState.Record(category: null, wasUnauthorized: false);
        }

        return new SignalBundle(
            new MovieSignalSnapshot(
                keywords.Availability,
                keywords.Values,
                credits.Availability,
                credits.Values,
                hasCollection ? SignalAvailability.Available : SignalAvailability.KnownEmpty,
                credits.Ordered),
            recommendations);
    }

    private async Task<RecommendationSignal> ReadRecommendationsAsync(int movieId, CancellationToken ct)
    {
        var fetch = await FetchAsync(BuildRecommendationsUri(movieId), RequestKind.Recommendations, ct);
        if (fetch is not Fetch.Succeeded succeeded)
        {
            Log.RecommendationsUnavailable(logger, RecommendationsRequestFailed);
            return UnavailableRecommendations();
        }

        return MapRecommendations(succeeded.Body, movieId);
    }

    public async Task<MarkedTitleRecommendationFetchResult> FetchMarkedTitleRecommendationsAsync(
        int movieId,
        CancellationToken ct)
    {
        var fetch = await FetchAsync(BuildRecommendationsUri(movieId), RequestKind.Recommendations, ct);
        if (fetch is Fetch.Rejected { Failure: MetadataLookupResult.Failed failed })
        {
            return MarkedTitleRecommendationFetchResult.Failed(failed.Category);
        }

        if (fetch is Fetch.Rejected { Failure: MetadataLookupResult.NotFound })
        {
            return MarkedTitleRecommendationFetchResult.Succeeded([]);
        }

        if (fetch is not Fetch.Succeeded succeeded
            || !TryMapRecommendations(succeeded.Body, movieId, out var movies))
        {
            return MarkedTitleRecommendationFetchResult.Failed(EnrichmentFailureCategory.InvalidResponse);
        }

        return MarkedTitleRecommendationFetchResult.Succeeded(
        [
            .. movies.Select(movie => new MarkedTitleRecommendation(
                movie.TmdbId,
                movie.Title ?? string.Empty,
                movie.ReleaseYear,
                movie.PosterPath)),
        ]);
    }

    private RecommendationSignal MapRecommendations(Response body, int movieId)
    {
        if (!TryMapRecommendations(body, movieId, out var ids))
        {
            Log.RecommendationsUnavailable(logger, MalformedRecommendations);
            return UnavailableRecommendations();
        }

        return new RecommendationSignal(ids);
    }

    private static bool TryMapRecommendations(
        Response body,
        int movieId,
        out IReadOnlyList<RecommendedTmdbMovie> movies)
    {
        movies = [];
        if (body.Success == false
            || (body.Id is { } echoedSourceId && echoedSourceId != movieId)
            || body.Results is not { } results
            || body.Page is not null and not 1)
        {
            return false;
        }

        var mapped = new List<RecommendedTmdbMovie>(results.Count);
        var seen = new HashSet<int>();
        foreach (var hit in results)
        {
            if (hit.Id is not { } id || id <= 0)
            {
                return false;
            }

            if (seen.Add(id))
            {
                mapped.Add(new RecommendedTmdbMovie(
                    id,
                    string.IsNullOrWhiteSpace(hit.Title) ? null : hit.Title.Trim(),
                    ResponseMapper.MapYear(hit.ReleaseDate),
                    ResponseMapper.MapRecommendationPosterPath(hit.PosterPath)));
            }
        }

        movies = mapped;
        return true;
    }

    private async Task<KeywordSignal> ReadKeywordsAsync(int movieId, CancellationToken ct)
    {
        var fetch = await FetchAsync(BuildKeywordsUri(movieId), RequestKind.Keywords, ct);
        return fetch is Fetch.Succeeded succeeded
            ? MapKeywords(succeeded.Body, movieId)
            : UnavailableKeywords();
    }

    private async Task<CastSignal> ReadCreditsAsync(int movieId, CancellationToken ct)
    {
        var fetch = await FetchAsync(BuildCreditsUri(movieId), RequestKind.Credits, ct);
        return fetch is Fetch.Succeeded succeeded
            ? MapCredits(succeeded.Body, movieId)
            : UnavailableCredits();
    }

    private static KeywordSignal? CombinedKeywords(Response detailsBody, int movieId) =>
        TryMapKeywords(detailsBody, movieId, allowMissingSourceId: true, out var signal) ? signal : null;

    private static CastSignal? CombinedCredits(Response detailsBody, int movieId)
    {
        if (detailsBody.Credits is not { } credits)
        {
            return null;
        }

        var appended = new Response { Id = credits.Id, Success = credits.Success, Cast = credits.Cast };
        return TryMapCredits(appended, movieId, allowMissingSourceId: true, out var signal) ? signal : null;
    }

    private static RecommendationSignal? CombinedRecommendations(Response detailsBody, int movieId)
    {
        if (detailsBody.Recommendations is not { } recommendations)
        {
            return null;
        }

        var appended = new Response
        {
            Id = recommendations.Id,
            Success = recommendations.Success,
            Page = recommendations.Page,
            Results = recommendations.Results,
        };
        return TryMapRecommendations(appended, movieId, out var movies)
            ? new RecommendationSignal(movies)
            : null;
    }

    private KeywordSignal MapKeywords(Response? body, int movieId) =>
        TryMapKeywords(body, movieId, allowMissingSourceId: false, out var signal) ? signal : MalformedKeywordsSignal();

    private static bool TryMapKeywords(Response? body, int movieId, bool allowMissingSourceId, out KeywordSignal signal)
    {
        signal = UnavailableKeywords();
        if (SignalKeywords(body, movieId, allowMissingSourceId) is not { } keywords)
        {
            return false;
        }

        var names = new Dictionary<int, string>();
        foreach (var keyword in keywords)
        {
            if (!TryAddKeyword(names, keyword))
            {
                return false;
            }
        }

        signal = names.Count == 0
            ? new KeywordSignal(SignalAvailability.KnownEmpty, ImmutableArray<MovieKeyword>.Empty, Failed: false)
            : new KeywordSignal(
                SignalAvailability.Available,
                [.. names.OrderBy(pair => pair.Key).Select(pair => new MovieKeyword(pair.Key, pair.Value))],
                Failed: false);
        return true;
    }

    private CastSignal MapCredits(Response? body, int movieId) =>
        TryMapCredits(body, movieId, allowMissingSourceId: false, out var signal) ? signal : MalformedCreditsSignal();

    private static bool TryMapCredits(Response? body, int movieId, bool allowMissingSourceId, out CastSignal signal)
    {
        signal = UnavailableCredits();
        if (SignalCast(body, movieId, allowMissingSourceId) is not { } cast)
        {
            return false;
        }

        var names = ImmutableHashSet.CreateBuilder<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var credit in cast)
        {
            if (!TryAddCredit(names, credit))
            {
                return false;
            }
        }

        signal = names.Count == 0
            ? new CastSignal(SignalAvailability.KnownEmpty, EmptyCast(), [], Failed: false)
            : new CastSignal(SignalAvailability.Available, names.ToImmutable(), BillingOrder(cast), Failed: false);
        return true;
    }

    private static ImmutableArray<string>? BillingOrder(List<CastPayload> cast) =>
        cast.Any(credit => credit.Order is null or < 0)
            ? null
            : [.. cast.OrderBy(credit => credit.Order)
                .Select(credit => credit.Name?.Trim() ?? string.Empty)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(10)];

    private static List<KeywordPayload>? SignalKeywords(Response? body, int movieId, bool allowMissingSourceId) =>
        body is { Keywords: { Keywords: { } keywords } source }
        && KeywordSourceMatches(source, body, movieId, allowMissingSourceId)
            ? keywords
            : null;

    private static bool KeywordSourceMatches(KeywordList source, Response body, int movieId, bool allowMissingSourceId) =>
        source.HasSourceId
            ? source.Success != false && (source.SourceId == movieId || (allowMissingSourceId && source.SourceId is null))
            : body.Success != false && body.Id == movieId;

    private static List<CastPayload>? SignalCast(Response? body, int movieId, bool allowMissingSourceId) =>
        body is not null && body.Success != false && (body.Id == movieId || (allowMissingSourceId && body.Id is null))
            ? body.Cast
            : null;

    private static bool TryAddKeyword(Dictionary<int, string> names, KeywordPayload keyword)
    {
        if (keyword.Id is not { } id || id <= 0 || string.IsNullOrWhiteSpace(keyword.Name))
        {
            return false;
        }

        var name = keyword.Name.Trim();
        if (!names.TryGetValue(id, out var existing) || string.CompareOrdinal(name, existing) < 0)
        {
            names[id] = name;
        }

        return true;
    }

    private static bool TryAddCredit(ImmutableHashSet<string>.Builder names, CastPayload credit)
    {
        if (credit.Id is not { } id || id <= 0 || string.IsNullOrWhiteSpace(credit.Name))
        {
            return false;
        }

        names.Add(credit.Name.Trim());
        return true;
    }

    private KeywordSignal MalformedKeywordsSignal()
    {
        RecordSignalFailure(MalformedKeywords);
        return UnavailableKeywords();
    }

    private CastSignal MalformedCreditsSignal()
    {
        RecordSignalFailure(MalformedCredits);
        return UnavailableCredits();
    }

    private void RecordSignalFailure(string reason)
    {
        Log.SignalUnavailable(logger, reason);
        healthState.Record(EnrichmentFailureCategory.InvalidResponse, wasUnauthorized: false);
    }

    private static KeywordSignal UnavailableKeywords() =>
        new(SignalAvailability.Unavailable, ImmutableArray<MovieKeyword>.Empty, Failed: true);

    private static CastSignal UnavailableCredits() =>
        new(SignalAvailability.Unavailable, EmptyCast(), null, Failed: true);

    private static RecommendationSignal UnavailableRecommendations() => new(null);

    private static ImmutableHashSet<string> EmptyCast() =>
        ImmutableHashSet.Create<string>(StringComparer.OrdinalIgnoreCase);

    private readonly record struct RecommendationSignal(IReadOnlyList<RecommendedTmdbMovie>? Values);

    private readonly record struct SignalBundle(
        MovieSignalSnapshot Snapshot,
        RecommendationSignal Recommendations);

    private readonly record struct KeywordSignal(
        SignalAvailability Availability,
        ImmutableArray<MovieKeyword> Values,
        bool Failed);

    private readonly record struct CastSignal(
        SignalAvailability Availability,
        ImmutableHashSet<string> Values,
        ImmutableArray<string>? Ordered,
        bool Failed);
}

