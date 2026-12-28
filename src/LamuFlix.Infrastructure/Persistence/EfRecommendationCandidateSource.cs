using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Data;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Recommendations;
using LamuFlix.Core.Options;
using LamuFlix.Core.Ports;
using LamuFlix.Infrastructure.Adapters;
using LamuFlix.Infrastructure.Enrichment;
using LamuFlix.Infrastructure.Persistence.Records;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Pgvector;

namespace LamuFlix.Infrastructure.Persistence;

public sealed class EfRecommendationCandidateSource(
    LamuFlixDbContext db,
    ICandidateEvidenceStore? evidenceStore = null,
    IOptions<RecommendationOptions>? options = null,
    TimeProvider? timeProvider = null,
    IOutsideLibraryEvidenceResolver? evidenceResolver = null,
    IOptions<OmdbQuotaOptions>? quotaOptions = null,
    EfOutsideLibraryChoiceStore? choiceStore = null,
    IEnrichmentOutbox? outbox = null,
    OutboxRelayWakeSignal? wakeSignal = null) : IRecommendationCandidateSource
{
    private readonly LamuFlixDbContext db = db ?? throw new ArgumentNullException(nameof(db));

    private readonly TimeProvider clock = timeProvider ?? TimeProvider.System;

    private readonly EfOutsideLibraryChoiceStore? choices = choiceStore;

    private readonly IEnrichmentOutbox? outbox = outbox;

    private readonly OutboxRelayWakeSignal? wakeSignal = wakeSignal;

    public async Task<RecommendationLibrarySnapshot> GetLibraryFeaturesAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var rows = await db.Movies
            .AsNoTracking()
            .Where(movie => movie.Status == EnrichmentStatus.Enriched)
            .OrderBy(movie => movie.Id)
            .Select(movie => new LibraryMovieRow(
                movie.Id,
                movie.Title,
                movie.Status,
                movie.IsInWatchlist,
                movie.IsWatched,
                movie.Review,
                movie.TmdbId,
                movie.MetadataTitle,
                movie.Plot,
                movie.ReleaseYear,
                movie.RuntimeMinutes,
                movie.ImdbRating,
                movie.MetaScore,
                movie.PosterUrl,
                movie.CollectionId,
                movie.Collection == null ? null : movie.Collection.Name))
            .ToListAsync(ct);

        ct.ThrowIfCancellationRequested();

        var directors = await ReadNamesByMovieAsync(
            db.Movies
                .AsNoTracking()
                .Where(movie => movie.Status == EnrichmentStatus.Enriched)
                .SelectMany(movie => movie.Directors.Select(
                    director => new LibraryNameRow(movie.Id, director.Id, director.Name))),
            ct);
        ct.ThrowIfCancellationRequested();

        var actors = await ReadNamesByMovieAsync(
            db.Movies
                .AsNoTracking()
                .Where(movie => movie.Status == EnrichmentStatus.Enriched)
                .SelectMany(movie => movie.Actors.Select(
                    actor => new LibraryNameRow(movie.Id, actor.Id, actor.Name))),
            ct);
        ct.ThrowIfCancellationRequested();

        var genres = await ReadNamesByMovieAsync(
            db.Movies
                .AsNoTracking()
                .Where(movie => movie.Status == EnrichmentStatus.Enriched)
                .SelectMany(movie => movie.Genres.Select(
                    genre => new LibraryNameRow(movie.Id, genre.Id, genre.Name))),
            ct);
        ct.ThrowIfCancellationRequested();

        var writers = await ReadNamesByMovieAsync(
            db.Movies
                .AsNoTracking()
                .Where(movie => movie.Status == EnrichmentStatus.Enriched)
                .SelectMany(movie => movie.Writers.Select(
                    writer => new LibraryNameRow(movie.Id, writer.Id, writer.Name))),
            ct);
        ct.ThrowIfCancellationRequested();

        var fullCast = await ReadNamesByMovieAsync(
            db.Movies
                .AsNoTracking()
                .Where(movie => movie.Status == EnrichmentStatus.Enriched)
                .SelectMany(movie => movie.FullCast.Select(
                    actor => new LibraryNameRow(movie.Id, actor.Id, actor.Name))),
            ct);
        ct.ThrowIfCancellationRequested();

        var keywords = await ReadKeywordsByMovieAsync(ct);
        ct.ThrowIfCancellationRequested();

        var vectors = await db.MovieFeatures
            .AsNoTracking()
            .Select(feature => new { feature.MovieId, feature.Vector })
            .ToDictionaryAsync(feature => feature.MovieId.Value, feature => feature.Vector, ct);

        ct.ThrowIfCancellationRequested();

        var pairs = await db.Set<MovieRecommendationRecord>()
            .AsNoTracking()
            .Select(pair => new LibraryPairRow(pair.SourceMovieId, pair.RecommendedTmdbId))
            .ToListAsync(ct);

        ct.ThrowIfCancellationRequested();

        var entries = new List<RecommendationLibraryEntry>(rows.Count);
        foreach (var row in rows)
        {
            ct.ThrowIfCancellationRequested();
            var movieId = row.Id
                ?? throw new InvalidOperationException("The database returned a movie row without an id.");
            entries.Add(ToLibraryEntry(
                row,
                CollectionsFor(movieId, directors, actors, genres, writers, fullCast, keywords),
                vectors.GetValueOrDefault(movieId.Value)));
        }

        return new RecommendationLibrarySnapshot(entries, ResolveCrowdLinks(rows, pairs));
    }

    private async Task<Dictionary<MovieId, List<LibraryKeywordRow>>> ReadKeywordsByMovieAsync(
        CancellationToken ct)
    {
        var rows = await db.Movies
            .AsNoTracking()
            .Where(movie => movie.Status == EnrichmentStatus.Enriched)
            .SelectMany(movie => movie.Keywords.Select(
                keyword => new LibraryKeywordRow(movie.Id, keyword.Id, keyword.Name)))
            .ToListAsync(ct);
        var byMovie = new Dictionary<MovieId, List<LibraryKeywordRow>>();
        foreach (var row in rows
            .OrderBy(row => row.MovieId?.Value)
            .ThenBy(row => row.KeywordId))
        {
            if (row.MovieId is { } movieId)
            {
                AddName(byMovie, movieId, row);
            }
        }

        return byMovie;
    }

    private static async Task<Dictionary<MovieId, List<string>>> ReadNamesByMovieAsync(
        IQueryable<LibraryNameRow> query,
        CancellationToken ct)
    {
        var rows = await query.ToListAsync(ct);
        var byMovie = new Dictionary<MovieId, List<string>>();
        foreach (var row in rows
            .OrderBy(row => row.MovieId?.Value)
            .ThenBy(row => row.EntityId))
        {
            if (row.MovieId is { } movieId)
            {
                AddName(byMovie, movieId, row.Name);
            }
        }

        return byMovie;
    }

    private static void AddName<T>(
        Dictionary<MovieId, List<T>> byMovie,
        MovieId movieId,
        T value)
    {
        if (!byMovie.TryGetValue(movieId, out var names))
        {
            names = [];
            byMovie[movieId] = names;
        }

        names.Add(value);
    }

    private static LibraryMovieCollections CollectionsFor(
        MovieId movieId,
        Dictionary<MovieId, List<string>> directors,
        Dictionary<MovieId, List<string>> actors,
        Dictionary<MovieId, List<string>> genres,
        Dictionary<MovieId, List<string>> writers,
        Dictionary<MovieId, List<string>> fullCast,
        Dictionary<MovieId, List<LibraryKeywordRow>> keywords) =>
        new(
            directors.GetValueOrDefault(movieId, []),
            actors.GetValueOrDefault(movieId, []),
            genres.GetValueOrDefault(movieId, []),
            writers.GetValueOrDefault(movieId, []),
            fullCast.GetValueOrDefault(movieId, []),
            keywords.GetValueOrDefault(movieId, []));

    private sealed record LibraryMovieRow(
        MovieId? Id,
        string Title,
        EnrichmentStatus Status,
        bool IsInWatchlist,
        bool IsWatched,
        Review Review,
        int? TmdbId,
        string? MetadataTitle,
        string? Plot,
        ReleaseYear? ReleaseYear,
        Runtime? RuntimeMinutes,
        ImdbRating? ImdbRating,
        short? MetaScore,
        string? PosterUrl,
        int? CollectionId,
        string? CollectionName);

    private sealed record LibraryNameRow(MovieId? MovieId, int EntityId, string Name);

    private sealed record LibraryKeywordRow(MovieId? MovieId, int KeywordId, string Name);

    private sealed record LibraryPairRow(MovieId? SourceMovieId, int RecommendedTmdbId);

    private sealed record LibraryMovieCollections(
        IReadOnlyList<string> Directors,
        IReadOnlyList<string> Actors,
        IReadOnlyList<string> Genres,
        IReadOnlyList<string> Writers,
        IReadOnlyList<string> FullCast,
        IReadOnlyList<LibraryKeywordRow> Keywords);

    public async Task<IReadOnlyList<RecommendationLibraryEntryIdentities>> GetLibraryEntityIdentitiesAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var rows = await db.Movies
                .AsNoTracking()
                .Where(movie => movie.Status == EnrichmentStatus.Enriched)
                .Include(movie => movie.Genres)
                .Include(movie => movie.Directors)
                .Include(movie => movie.Actors)
                .AsSplitQuery()
                .OrderBy(movie => movie.Id)
                .ToListAsync(ct);

        ct.ThrowIfCancellationRequested();

        var identities = new List<RecommendationLibraryEntryIdentities>(rows.Count);
        foreach (var row in rows)
        {
            ct.ThrowIfCancellationRequested();
            var movieId = row.Id
                ?? throw new InvalidOperationException("The database returned a movie row without an id.");
            identities.Add(new RecommendationLibraryEntryIdentities(
                movieId,
                [.. row.Genres.OrderBy(genre => genre.Id).Select(genre => new RecommendationEntityIdentity(genre.Id, genre.Name))],
                [.. row.Directors.OrderBy(director => director.Id).Select(director => new RecommendationEntityIdentity(director.Id, director.Name))],
                [.. row.Actors.OrderBy(actor => actor.Id).Select(actor => new RecommendationEntityIdentity(actor.Id, actor.Name))]));
        }

        return identities;
    }

    public async Task<OutsideLibraryRecommendationSnapshot> GetOutsideLibraryRecommendationsAsync(
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var choiceRows = await db.Set<OutsideLibraryChoiceRecord>()
            .AsNoTracking()
            .Select(choice => new OutsideLibraryChoiceProjection(choice.TmdbId, choice.Choice, choice.Title))
            .ToListAsync(ct);
        var chosenIds = choiceRows.Select(choice => choice.TmdbId).ToHashSet();
        ct.ThrowIfCancellationRequested();

        var contributions = await (
                from recommendation in db.Set<MovieRecommendationRecord>().AsNoTracking()
                where !chosenIds.Contains(recommendation.RecommendedTmdbId)
                join movie in db.Movies.AsNoTracking()
                    on recommendation.SourceMovieId equals movie.Id
                select new OutsideLibraryContributionRow(
                    recommendation.SourceMovieId,
                    movie.Title,
                    movie.Review,
                    movie.IsWatched,
                    movie.IsInWatchlist,
                    recommendation.RecommendedTmdbId,
                    recommendation.Title,
                    recommendation.ReleaseYear,
                    recommendation.PosterPath))
            .ToListAsync(ct);

        ct.ThrowIfCancellationRequested();

        var library = await db.Movies
            .AsNoTracking()
            .Select(movie => new OutsideLibraryIdentityRow(
                movie.TmdbId,
                movie.Title,
                movie.ReleaseYear,
                movie.ParsedReleaseYear))
            .ToListAsync(ct);

        ct.ThrowIfCancellationRequested();

        var libraryTmdbIds = LibraryTmdbIds(library);

        var marked = await ReadMarkedContributionsAsync(choiceRows, chosenIds, libraryTmdbIds, ct);
        OutsideLibraryRecommendationContribution[] allContributions =
        [
            .. contributions.Select(ToContribution),
            .. marked,
        ];
        var snapshot = new OutsideLibraryRecommendationSnapshot(
            allContributions,
            [.. library.Select(ToIdentity)]);
        if (evidenceStore is null || options is null)
        {
            return snapshot;
        }

        var evidence = await evidenceStore.ReadManyAsync(
            [.. allContributions
                .Select(contribution => contribution.TmdbId)
                .Distinct()],
            ct);

        if (evidenceResolver is null || quotaOptions is null)
        {
            var admitted = OutsideLibraryRanking.RankAdmitted(
                snapshot,
                options.Value,
                evidence,
                clock);
            return snapshot with { AdmittedCards = admitted };
        }

        return await ResolveOutsideLibraryAsync(
            snapshot,
            options.Value,
            evidence,
            evidenceResolver,
            quotaOptions.Value,
            ct);
    }

    public async Task RecordOutsideLibraryChoiceAsync(
        int tmdbId,
        OutsideLibraryChoice choice,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(choice);
        var activeOutbox = outbox;
        var stageRefresh = activeOutbox is not null
                           && (choice.Equals(OutsideLibraryChoice.Liked)
                               || choice.Equals(OutsideLibraryChoice.Watched));
        if (!stageRefresh || activeOutbox is null)
        {
            _ = await RequireChoices("record").RecordAsync(tmdbId, choice, ct);
            return;
        }

        await InChoiceTransactionAsync(async token =>
        {
            await MarkedTitleRecommendationCoordination.AcquireChoiceLockAsync(db, tmdbId, token);
            _ = await RequireChoices("record").RecordAsync(tmdbId, choice, token);
            activeOutbox.Stage(new MarkedTitleRecommendationRequested(tmdbId, 1));
            await db.SaveChangesAsync(token);
        }, ct);
        NotifyWakeSignalAfterCommit();
    }

    private void NotifyWakeSignalAfterCommit()
    {
        if (db.Database.CurrentTransaction is null)
        {
            wakeSignal?.Notify();
        }
    }

    public async Task RemoveOutsideLibraryChoiceAsync(int tmdbId, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await InChoiceTransactionAsync(async token =>
        {
            await MarkedTitleRecommendationCoordination.AcquireChoiceLockAsync(db, tmdbId, token);
            await MarkedTitleRecommendationCoordination.DeleteRecommendationsAsync(db, tmdbId, token);
            await RequireChoices("remove").RemoveAsync(tmdbId, token);
            await db.SaveChangesAsync(token);
        }, ct);
    }

    private async Task InChoiceTransactionAsync(Func<CancellationToken, Task> write, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is not null)
        {
            await write(ct);
            return;
        }

        await using var transaction = await db.Database
            .BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        await write(ct);
        await transaction.CommitAsync(ct);
    }

    private EfOutsideLibraryChoiceStore RequireChoices(string action) =>
        choices ?? throw new InvalidOperationException(
            $"An outside-library choice store is required to {action} a choice.");

    private async Task<OutsideLibraryRecommendationSnapshot> ResolveOutsideLibraryAsync(
        OutsideLibraryRecommendationSnapshot snapshot,
        RecommendationOptions recommendationOptions,
        IReadOnlyDictionary<int, CandidateImdbEvidence> evidence,
        IOutsideLibraryEvidenceResolver resolver,
        OmdbQuotaOptions quota,
        CancellationToken ct)
    {
        var budget = await CreateBudgetAsync(quota, ct);
        var resolvedEvidence = new Dictionary<int, CandidateImdbEvidence>();
        var imdbFloorRejected = 0;
        var evidenceDeferred = 0;
        var admitted = await OutsideLibraryRanking.RankAdmittedAsync(
            snapshot,
            recommendationOptions,
            evidence,
            async (tmdbId, token) =>
            {
                var resolved = await resolver.ResolveAsync(
                    tmdbId,
                    evidence.GetValueOrDefault(tmdbId),
                    budget,
                    token);
                if (resolved is not null)
                {
                    resolvedEvidence[tmdbId] = resolved;
                }

                return resolved;
            },
            ct,
            clock,
            resolvedEvidence,
            verdict =>
            {
                imdbFloorRejected += verdict is OutsideLibraryVerdict.Reject ? 1 : 0;
                evidenceDeferred += verdict is OutsideLibraryVerdict.Defer ? 1 : 0;
            });

        return snapshot with
        {
            AdmittedCards = admitted,
            AdmissionDiagnostics = admitted.Count == 0
                ? new OutsideLibraryAdmissionDiagnostics(
                    imdbFloorRejected,
                    evidenceDeferred,
                    evidenceDeferred > 0 ? budget.GetLimitReason(quota.IsEnabled) : null)
                : null,
        };
    }

    private async Task<OutsideLibraryEvidenceBudget> CreateBudgetAsync(OmdbQuotaOptions quota, CancellationToken ct)
    {
        var usageDate = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var remaining = 0;
        if (quota.IsEnabled)
        {
            var used = await db.DailyRequestUsages
                .AsNoTracking()
                .Where(row => row.UsageDate == usageDate)
                .Select(row => row.RequestCount)
                .SingleOrDefaultAsync(ct);
            remaining = Math.Max(0, quota.DailyLimit - used);
        }

        return new OutsideLibraryEvidenceBudget(
            Math.Min(OutsideLibraryCollectionSelection.MaxAdmitted, remaining),
            usageDate);
    }

    public async Task<IReadOnlyList<RecommendationCandidate>> GetCandidatesAsync(
        MovieId selectedMovieId,
        int? collectionId,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        _ = collectionId;

        var selectedVector = await ReadSelectedVectorAsync(selectedMovieId, ct);
        if (selectedVector is null)
        {
            return [];
        }

        ct.ThrowIfCancellationRequested();

        var library = await GetLibraryFeaturesAsync(ct);
        ct.ThrowIfCancellationRequested();

        var selected = selectedVector.ToArray();
        var candidates = new List<RecommendationCandidate>(library.Count);

        foreach (var entry in library.Entries)
        {
            ct.ThrowIfCancellationRequested();

            if (entry.Id == selectedMovieId)
            {
                continue;
            }

            candidates.Add(new RecommendationCandidate(entry, SelectedRelativeCosine(selected, entry.Features.PlotEmbedding)));
        }

        return [.. candidates
            .OrderByDescending(candidate => candidate.CosineSimilarity)
            .ThenBy(candidate => candidate.Library.Id.Value)];
    }

    private async Task<List<OutsideLibraryRecommendationContribution>> ReadMarkedContributionsAsync(
        IReadOnlyList<OutsideLibraryChoiceProjection> choiceRows,
        IReadOnlySet<int> chosenIds,
        IReadOnlySet<int> libraryTmdbIds,
        CancellationToken ct)
    {
        var contributions = new List<OutsideLibraryRecommendationContribution>();
        if (choiceRows.Count == 0)
        {
            return contributions;
        }

        ct.ThrowIfCancellationRequested();
        var choiceByTmdbId = choiceRows.ToDictionary(choice => choice.TmdbId);
        var rows = await db.Set<MarkedTitleRecommendationRecord>().AsNoTracking().ToListAsync(ct);
        foreach (var row in rows)
        {
            ct.ThrowIfCancellationRequested();
            if (TryCreateMarkedContribution(row, choiceByTmdbId, libraryTmdbIds, chosenIds) is { } contribution)
            {
                contributions.Add(contribution);
            }
        }

        return contributions;
    }

    private static OutsideLibraryRecommendationContribution? TryCreateMarkedContribution(
        MarkedTitleRecommendationRecord row,
        IReadOnlyDictionary<int, OutsideLibraryChoiceProjection> choiceByTmdbId,
        IReadOnlySet<int> libraryTmdbIds,
        IReadOnlySet<int> chosenIds)
    {
        if (!choiceByTmdbId.TryGetValue(row.MarkedTmdbId, out var choice)
            || !OutsideLibraryRanking.IsMarkedSeedEligible(choice.Choice)
            || libraryTmdbIds.Contains(row.MarkedTmdbId)
            || chosenIds.Contains(row.RecommendedTmdbId))
        {
            return null;
        }

        var seed = new OutsideLibraryMarkedSeed(
            row.MarkedTmdbId,
            choice.Title ?? string.Empty,
            choice.Choice);
        return new OutsideLibraryRecommendationContribution(
            new MovieId(row.MarkedTmdbId),
            seed.Title,
            Review.None,
            false,
            false,
            row.RecommendedTmdbId,
            row.Title,
            row.ReleaseYear,
            row.PosterPath,
            seed);
    }

    private sealed record OutsideLibraryChoiceProjection(int TmdbId, OutsideLibraryChoice Choice, string? Title);

    private sealed record OutsideLibraryContributionRow(
        MovieId? SourceMovieId,
        string SeedTitle,
        Review SeedReview,
        bool SeedWatched,
        bool SeedWatchlist,
        int RecommendedTmdbId,
        string? Title,
        int? ReleaseYear,
        string? PosterPath);

    private sealed record OutsideLibraryIdentityRow(
        int? TmdbId,
        string Title,
        ReleaseYear? ReleaseYear,
        ReleaseYear? ParsedReleaseYear);

    private static OutsideLibraryRecommendationContribution ToContribution(OutsideLibraryContributionRow row) =>
        new(
            row.SourceMovieId ?? throw new InvalidOperationException("A recommendation has no source movie."),
            row.SeedTitle,
            row.SeedReview,
            row.SeedWatched,
            row.SeedWatchlist,
            row.RecommendedTmdbId,
            row.Title,
            row.ReleaseYear,
            row.PosterPath);

    private static HashSet<int> LibraryTmdbIds(IEnumerable<OutsideLibraryIdentityRow> library) =>
        [.. library.Select(movie => movie.TmdbId).OfType<int>()];

    private static OutsideLibraryMovieIdentity ToIdentity(OutsideLibraryIdentityRow row) =>
        new(row.TmdbId, row.Title, row.ReleaseYear?.Value ?? row.ParsedReleaseYear?.Value);

    private static CrowdLinks ResolveCrowdLinks(
        IReadOnlyList<LibraryMovieRow> rows,
        IReadOnlyList<LibraryPairRow> pairs)
    {
        var (tmdbIdByMovieId, movieIdsByTmdbId) = BuildCrowdIndexes(rows);
        var links = new List<(MovieId First, MovieId Second)>();
        foreach (var pair in pairs)
        {
            AddCrowdLinks(pair, tmdbIdByMovieId, movieIdsByTmdbId, links);
        }

        return CrowdLinks.Create(links);
    }

    private static (Dictionary<MovieId, int> TmdbIdByMovieId, Dictionary<int, List<MovieId>> MovieIdsByTmdbId)
        BuildCrowdIndexes(IReadOnlyList<LibraryMovieRow> rows)
    {
        var tmdbIdByMovieId = new Dictionary<MovieId, int>();
        var movieIdsByTmdbId = new Dictionary<int, List<MovieId>>();
        foreach (var row in rows)
        {
            IndexCrowdRow(row, tmdbIdByMovieId, movieIdsByTmdbId);
        }

        return (tmdbIdByMovieId, movieIdsByTmdbId);
    }

    private static void IndexCrowdRow(
        LibraryMovieRow row,
        Dictionary<MovieId, int> tmdbIdByMovieId,
        Dictionary<int, List<MovieId>> movieIdsByTmdbId)
    {
        if (row.Id is not { } movieId || row.TmdbId is not { } tmdbId)
        {
            return;
        }

        tmdbIdByMovieId[movieId] = tmdbId;
        if (!movieIdsByTmdbId.TryGetValue(tmdbId, out var libraryIds))
        {
            libraryIds = [];
            movieIdsByTmdbId[tmdbId] = libraryIds;
        }

        libraryIds.Add(movieId);
    }

    private static void AddCrowdLinks(
        LibraryPairRow pair,
        Dictionary<MovieId, int> tmdbIdByMovieId,
        Dictionary<int, List<MovieId>> movieIdsByTmdbId,
        List<(MovieId First, MovieId Second)> links)
    {
        if (!TryGetCrowdTargets(pair, tmdbIdByMovieId, movieIdsByTmdbId, out var sourceId, out var targets)
            || sourceId is null)
        {
            return;
        }

        foreach (var target in targets)
        {
            links.Add((sourceId, target));
        }
    }

    private static bool TryGetCrowdTargets(
        LibraryPairRow pair,
        Dictionary<MovieId, int> tmdbIdByMovieId,
        Dictionary<int, List<MovieId>> movieIdsByTmdbId,
        out MovieId? sourceId,
        out List<MovieId> targets)
    {
        sourceId = null;
        targets = [];
        if (pair.SourceMovieId is not { } resolvedSourceId
            || !tmdbIdByMovieId.TryGetValue(resolvedSourceId, out var sourceTmdbId)
            || !movieIdsByTmdbId.TryGetValue(pair.RecommendedTmdbId, out var resolvedTargets))
        {
            return false;
        }

        if (sourceTmdbId == pair.RecommendedTmdbId)
        {
            return false;
        }

        sourceId = resolvedSourceId;
        targets = resolvedTargets;
        return true;
    }

    private static RecommendationLibraryEntry ToLibraryEntry(
        LibraryMovieRow row,
        LibraryMovieCollections collections,
        Vector? vector)
    {
        var embedding = vector is not null && IsUsable(vector) ? vector.ToArray() : null;
        var movieId = row.Id
            ?? throw new InvalidOperationException("The database returned a movie row without an id.");
        if (row.MetadataTitle is not { } metadataTitle)
        {
            return new RecommendationLibraryEntry(
                new MovieFeatures(plotEmbedding: embedding),
                new MovieSummary(
                    movieId,
                    row.Title,
                    null,
                    null,
                    null,
                    null,
                    row.Status,
                    row.IsInWatchlist,
                    row.IsWatched,
                    row.Review));
        }

        var metadata = ToMetadata(row, collections, metadataTitle);
        var signals = metadata.Signals;
        var cast = signals is null
            ? metadata.Actors
            : [.. metadata.Actors, .. signals.FullCast];

        return new RecommendationLibraryEntry(
            new MovieFeatures(
                metadata.Genres,
                metadata.Directors,
                metadata.Writers,
                cast,
                metadata.ReleaseYear,
                metadata.Runtime,
                metadata.ImdbRating,
                metadata.MetaScore,
                metadata.Synopsis,
                signals?.Keywords.Select(keyword => keyword.Id),
                metadata.CollectionId,
                signals?.Keywords.Select(keyword => keyword.Name),
                metadata.CollectionName,
                embedding),
            new MovieSummary(
                movieId,
                row.Title,
                metadata.PosterUrl,
                metadata.ReleaseYear?.Value,
                metadata.Runtime?.Minutes,
                metadata.ImdbRating?.Value,
                row.Status,
                row.IsInWatchlist,
                row.IsWatched,
                row.Review));
    }

    private static MovieMetadata ToMetadata(
        LibraryMovieRow row,
        LibraryMovieCollections collections,
        string metadataTitle)
    {
        var hasCollection = row.CollectionId is not null && row.CollectionName is not null;
        return new MovieMetadata(
            metadataTitle,
            row.Plot,
            row.ReleaseYear,
            row.RuntimeMinutes,
            row.ImdbRating,
            null,
            row.PosterUrl,
            null,
            row.MetaScore,
            collections.Directors,
            collections.Actors,
            collections.Genres,
            collections.Writers,
            hasCollection ? row.CollectionId : null,
            hasCollection ? row.CollectionName : null,
            Signals(row, collections));
    }

    private static MovieSignalSnapshot? Signals(
        LibraryMovieRow row,
        LibraryMovieCollections collections) =>
        MovieSignalSnapshot.FromPersisted(
            collections.Keywords
                .OrderBy(keyword => keyword.KeywordId)
                .Select(keyword => new MovieKeyword(keyword.KeywordId, keyword.Name)),
            collections.FullCast,
            row.CollectionId is not null);

    private async Task<Vector?> ReadSelectedVectorAsync(MovieId movieId, CancellationToken ct)
    {
        var vector = await db.MovieFeatures
            .AsNoTracking()
            .Where(feature => feature.MovieId == movieId)
            .Select(feature => feature.Vector)
            .SingleOrDefaultAsync(ct);

        return vector is not null && IsUsable(vector) ? vector : null;
    }

    private static bool IsUsable(Vector vector)
    {
        var values = vector.ToArray();
        if (values.Length != EmbeddingDimensions.Value)
        {
            return false;
        }

        var normSquared = 0.0;
        foreach (var value in values)
        {
            if (!float.IsFinite(value))
            {
                return false;
            }

            normSquared += value * value;
        }

        return normSquared > 0.0;
    }

    private static double SelectedRelativeCosine(float[] selected, ImmutableArray<float> candidate)
    {
        if (candidate.IsDefaultOrEmpty || candidate.Length != selected.Length)
        {
            return 0.0;
        }

        if (!TryComputeCosineSums(
                selected,
                candidate,
                out var dot,
                out var selectedNormSquared,
                out var candidateNormSquared))
        {
            return 0.0;
        }

        if (selectedNormSquared <= 0.0 || candidateNormSquared <= 0.0)
        {
            return 0.0;
        }

        return Math.Clamp(dot / (Math.Sqrt(selectedNormSquared) * Math.Sqrt(candidateNormSquared)), -1.0, 1.0);
    }

    private static bool TryComputeCosineSums(
        float[] selected,
        ImmutableArray<float> candidate,
        out double dot,
        out double selectedNormSquared,
        out double candidateNormSquared)
    {
        dot = 0.0;
        selectedNormSquared = 0.0;
        candidateNormSquared = 0.0;
        for (var index = 0; index < selected.Length; index++)
        {
            var left = selected[index];
            var right = candidate[index];
            if (!float.IsFinite(left) || !float.IsFinite(right))
            {
                return false;
            }

            dot += left * right;
            selectedNormSquared += left * left;
            candidateNormSquared += right * right;
        }

        return true;
    }

}

