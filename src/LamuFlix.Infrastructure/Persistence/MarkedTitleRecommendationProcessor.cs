using System;
using System.Collections.Generic;
using System.Data;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Enrichment;
using LamuFlix.Core.Features.Recommendations;
using LamuFlix.Infrastructure.Persistence.Records;
using Microsoft.EntityFrameworkCore;

namespace LamuFlix.Infrastructure.Persistence;

internal static class MarkedTitleRecommendationCoordination
{
    private const int ChoiceLockNamespace = 6;

    internal static Task AcquireChoiceLockAsync(
        LamuFlixDbContext db,
        int tmdbId,
        CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlRawAsync(
            "SELECT pg_advisory_xact_lock({0}, {1})",
            [ChoiceLockNamespace, tmdbId],
            cancellationToken);

    internal static Task DeleteRecommendationsAsync(
        LamuFlixDbContext db,
        int tmdbId,
        CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlInterpolatedAsync(
            $"DELETE FROM marked_title_recommendations WHERE marked_tmdb_id = {tmdbId}",
            cancellationToken);
}

public sealed record MarkedTitleRecommendationFetchResult(
    IReadOnlyList<MarkedTitleRecommendation>? Recommendations,
    EnrichmentFailureCategory? Failure)
{
    public static MarkedTitleRecommendationFetchResult Succeeded(
        IReadOnlyList<MarkedTitleRecommendation> recommendations) =>
        new(recommendations, null);

    public static MarkedTitleRecommendationFetchResult Failed(EnrichmentFailureCategory failure) =>
        new(null, failure);
}

public sealed record MarkedTitleRecommendationProcessResult(
    bool Applied,
    bool Skipped,
    EnrichmentFailureCategory? Failure)
{
    public static MarkedTitleRecommendationProcessResult Completed() => new(true, false, null);

    public static MarkedTitleRecommendationProcessResult Noop() => new(false, true, null);

    public static MarkedTitleRecommendationProcessResult Failed(EnrichmentFailureCategory failure) =>
        new(false, false, failure);
}

public interface IMarkedTitleRecommendationFetcher
{
    Task<MarkedTitleRecommendationFetchResult> FetchAsync(int tmdbId, CancellationToken cancellationToken);
}

public sealed class MarkedTitleRecommendationProcessor(
    LamuFlixDbContext db,
    EfOutsideLibraryChoiceStore choices,
    IMarkedTitleRecommendationFetcher fetcher)
{
    private async Task<bool> IsEligibleAsync(int tmdbId, CancellationToken cancellationToken)
    {
        var choice = await choices.ReadAsync(tmdbId, cancellationToken);
        return IsEligible(choice?.Choice);
    }

    public async Task<MarkedTitleRecommendationProcessResult> FetchAndReplaceAsync(
        int tmdbId,
        CancellationToken cancellationToken,
        Func<Task>? afterAuthoritativeRecheck = null)
    {
        if (!await IsEligibleAsync(tmdbId, cancellationToken))
        {
            return MarkedTitleRecommendationProcessResult.Noop();
        }

        MarkedTitleRecommendationFetchResult fetch;
        try
        {
            fetch = await fetcher.FetchAsync(tmdbId, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            fetch = MarkedTitleRecommendationFetchResult.Failed(EnrichmentFailureClassifier.Classify(exception));
        }

        if (fetch.Failure is { } failure)
        {
            return MarkedTitleRecommendationProcessResult.Failed(failure);
        }

        return await ReplaceAsync(tmdbId, fetch.Recommendations ?? [], cancellationToken, afterAuthoritativeRecheck);
    }

    public async Task<MarkedTitleRecommendationProcessResult> ReplaceAsync(
        int tmdbId,
        IReadOnlyList<MarkedTitleRecommendation> recommendations,
        CancellationToken cancellationToken,
        Func<Task>? afterAuthoritativeRecheck = null)
    {
        ArgumentNullException.ThrowIfNull(recommendations);
        var ownsTransaction = db.Database.CurrentTransaction is null;
        await using var transaction = ownsTransaction
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken)
            : null;

        await MarkedTitleRecommendationCoordination.AcquireChoiceLockAsync(db, tmdbId, cancellationToken);
        var choice = await choices.ReadAsync(tmdbId, cancellationToken);
        if (!IsEligible(choice?.Choice))
        {
            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return MarkedTitleRecommendationProcessResult.Noop();
        }

        if (afterAuthoritativeRecheck is not null)
        {
            await afterAuthoritativeRecheck();
        }

        await MarkedTitleRecommendationCoordination.DeleteRecommendationsAsync(db, tmdbId, cancellationToken);
        db.MarkedTitleRecommendations.AddRange(Normalize(tmdbId, recommendations));
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        return MarkedTitleRecommendationProcessResult.Completed();
    }

    private static bool IsEligible(OutsideLibraryChoice? choice) =>
        choice is not null
        && (choice.Equals(OutsideLibraryChoice.Liked) || choice.Equals(OutsideLibraryChoice.Watched));

    private static IEnumerable<MarkedTitleRecommendationRecord> Normalize(
        int tmdbId,
        IReadOnlyList<MarkedTitleRecommendation> recommendations)
    {
        var seen = new HashSet<int>();
        foreach (var recommendation in recommendations)
        {
            if (recommendation.RecommendedTmdbId <= 0 || !seen.Add(recommendation.RecommendedTmdbId))
            {
                continue;
            }

            yield return new MarkedTitleRecommendationRecord
            {
                MarkedTmdbId = tmdbId,
                RecommendedTmdbId = recommendation.RecommendedTmdbId,
                Title = string.IsNullOrWhiteSpace(recommendation.Title)
                    ? string.Empty
                    : recommendation.Title.Trim(),
                ReleaseYear = recommendation.ReleaseYear,
                PosterPath = recommendation.PosterPath,
            };
        }
    }
}
