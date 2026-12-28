using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Data;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Options;
using LamuFlix.Core.Pipeline;
using LamuFlix.Core.Ports;
using LamuFlix.Infrastructure.Enrichment;
using LamuFlix.Infrastructure.Persistence.Records;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;

namespace LamuFlix.Infrastructure.Persistence;

public sealed class EfMovieRepository : IMovieRepository, IAsyncDisposable, IDisposable
{
    private const string ImdbIdIndexName = "IX_movies_imdb_id";
    private const string LibraryPathIndexName = "IX_movies_library_path";
    private const string LibraryPathKeyIndexName = "IX_movies_library_path_key";
    private const string ManualImdbIdIndexName = "IX_movies_manual_imdb_id";
    private const int KeywordLockNamespace = 5;

    private static readonly EnrichmentFailureCategory[] KnownCategories =
    [
        EnrichmentFailureCategory.ProviderUnavailable,
        EnrichmentFailureCategory.RateLimited,
        EnrichmentFailureCategory.InvalidResponse,
        EnrichmentFailureCategory.Unknown,
        EnrichmentFailureCategory.DuplicateImdbId,
        EnrichmentFailureCategory.QuotaExhausted,
    ];

    private readonly TimeSpan[] metadataRetryDelays =
    [
        TimeSpan.FromMilliseconds(25),
        TimeSpan.FromMilliseconds(50),
    ];

    private readonly LamuFlixDbContext db;
    private readonly TimeProvider timeProvider;
    private readonly IEnrichmentStatusNotifier notifier;
    private readonly ILogger<EfMovieRepository> logger;
    private readonly TimeSpan claimLease;
    private readonly GenreWeightsCache cache;
    private readonly KeywordWeightsCache keywordWeightsCache;
    private readonly HybridCachedRecommendationProfileSource? tasteProfileCache;
    private readonly OutboxRelayWakeSignal? outboxWakeSignal;
    private readonly Dictionary<MovieId, TrackedMovie> identityMap = [];

    private List<StatusTransition> pendingAmbientTransitions = [];
    private bool disposed;

    public EfMovieRepository(
        LamuFlixDbContext db,
        TimeProvider timeProvider,
        IOptions<EnrichmentOptions> options,
        IEnrichmentStatusNotifier notifier,
        ILogger<EfMovieRepository> logger,
        GenreWeightsCache? cache = null,
        HybridCachedRecommendationProfileSource? tasteProfileCache = null,
        KeywordWeightsCache? keywordWeightsCache = null,
        OutboxRelayWakeSignal? outboxWakeSignal = null)
    {
        this.db = db;
        this.timeProvider = timeProvider;
        this.notifier = notifier;
        this.logger = logger;
        claimLease = options.Value.ClaimLease;
        this.cache = cache ?? new GenreWeightsCache();
        this.keywordWeightsCache = keywordWeightsCache ?? new KeywordWeightsCache();
        this.tasteProfileCache = tasteProfileCache;
        this.outboxWakeSignal = outboxWakeSignal;
        if (claimLease <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(options), claimLease, "Claim lease must be positive.");
        }
    }

    public async Task<Movie?> GetAsync(MovieId id, CancellationToken ct)
    {
        if (identityMap.TryGetValue(id, out var tracked))
        {
            return tracked.Movie;
        }

        var record = await LoadTrackedRecordAsync(id, ct);
        if (record is null)
        {
            return null;
        }

        var movie = ToDomain(record);
        identityMap.Add(id, new TrackedMovie(movie, record, Baseline.From(movie)));
        return movie;
    }

    public Task AddAsync(Movie movie, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (identityMap.ContainsKey(movie.Id))
        {
            throw new InvalidOperationException($"Movie {movie.Id.Value} is already tracked.");
        }

        var record = ToRecord(movie);
        db.Movies.Add(record);
        identityMap.Add(movie.Id, new TrackedMovie(movie, record, Baseline.From(movie)) { IsNew = true });
        return Task.CompletedTask;
    }

    public async Task<bool> TryDeleteAsync(MovieId id, CancellationToken ct)
    {
        var rows = await db.Movies
            .Where(movie => movie.Id == id)
            .ExecuteDeleteAsync(ct);

        if (rows == 1)
        {
            if (identityMap.Remove(id, out var tracked))
            {
                db.Entry(tracked.Record).State = EntityState.Detached;
            }

            cache.Invalidate();
            keywordWeightsCache.Invalidate();
            await InvalidateTasteProfileAsync(ct);
        }

        return rows == 1;
    }

    private MovieRecord ToRecord(Movie movie)
    {
        var record = new MovieRecord
        {
            Id = movie.Id,
            Title = movie.Title,
            AddedAt = timeProvider.GetUtcNow(),
            LibraryPath = movie.Path,
            Format = movie.Format,
            IsInWatchlist = movie.IsInWatchlist,
            IsWatched = movie.IsWatched,
            Review = movie.Review,
            Status = movie.Status,
            EnrichedAt = movie.EnrichedAt,
            EnrichmentAttempts = movie.EnrichmentAttempts,
            EnrichmentFailureCategory = movie.LastFailureCategory,
            LastAttemptAt = movie.LastAttemptAt,
            EnrichmentDeferredUntil = movie.EnrichmentDeferredUntil,
            ParsedReleaseYear = movie.ParsedReleaseYear,
            ManualImdbId = movie.ManualImdbId,
            TmdbId = movie.TmdbId,
        };
        CopyMetadata(record, movie.Metadata);
        CopyRecommendations(record, movie.RecommendedTmdbMovies);
        return record;
    }

    private static void CopyRecommendations(MovieRecord record, IReadOnlyList<RecommendedTmdbMovie>? recommended)
    {
        record.Recommendations.Clear();
        if (recommended is null)
        {
            return;
        }

        foreach (var movie in recommended)
        {
            record.Recommendations.Add(ToRecommendationRecord(record.Id, movie));
        }
    }

    private static MovieRecommendationRecord ToRecommendationRecord(MovieId? sourceId, RecommendedTmdbMovie movie) =>
        new()
        {
            SourceMovieId = sourceId,
            RecommendedTmdbId = movie.TmdbId,
            Title = movie.Title,
            ReleaseYear = movie.ReleaseYear,
            PosterPath = movie.PosterPath,
        };

    private static void CopyMetadata(MovieRecord record, MovieMetadata? metadata)
    {
        if (metadata is null)
        {
            ClearMetadata(record);
            return;
        }

        record.MetadataTitle = metadata.Title;
        record.Plot = metadata.Synopsis;
        record.ReleaseYear = metadata.ReleaseYear;
        record.RuntimeMinutes = metadata.Runtime;
        record.ImdbRating = metadata.ImdbRating;
        record.ImdbId = metadata.ImdbId;
        record.PosterUrl = metadata.PosterUrl;
        record.MetaScore = metadata.MetaScore;
        record.TrailerKey = metadata.TrailerKey;
        ApplyCollectionIdentity(record, metadata);
    }

    private static void ApplyCollectionIdentity(MovieRecord record, MovieMetadata metadata)
    {
        var availability = metadata.Signals?.CollectionAvailability ?? SignalAvailability.Unavailable;
        if (availability == SignalAvailability.Unavailable)
        {
            return;
        }

        record.CollectionId = metadata.CollectionId;
    }

    private static void ClearMetadata(MovieRecord record)
    {
        record.MetadataTitle = null;
        record.Plot = null;
        record.ReleaseYear = null;
        record.RuntimeMinutes = null;
        record.ImdbRating = null;
        record.ImdbId = null;
        record.PosterUrl = null;
        record.MetaScore = null;
        record.TrailerKey = null;
        record.CollectionId = null;
        record.Keywords.Clear();
        record.FullCast.Clear();
    }

    public async Task<MovieId> NextIdentityAsync(CancellationToken ct)
    {
        var value = await db.Database
            .SqlQuery<long>($"SELECT nextval(pg_get_serial_sequence('movies', 'id')) AS \"Value\"")
            .SingleAsync(ct);
        if (value > int.MaxValue || !MovieId.TryCreate((int)value, out var id))
        {
            throw new InvalidOperationException($"The database generated an invalid movie id: {value}.");
        }

        return id;
    }

    public async Task SaveChangesAsync(CancellationToken ct)
    {
        var stagedOutbox = HasStagedOutboxRows();
        var ambientTransaction = db.Database.CurrentTransaction is not null;
        var transitions = CaptureStatusTransitions();
        var committedDeferred = await TakeCommittedDeferredAsync();
        var carryOver = identityMap.Values.Any(tracked =>
            tracked.Movie.TmdbId is > 0 && tracked.Baseline.TmdbId != tracked.Movie.TmdbId);

        if (carryOver && db.Database.CurrentTransaction is null)
        {
            await using var transaction = await db.Database
                .BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            await ApplyMarkedTitleCarryOverAsync(ct);
            await RunAmbientMetadataWriteAsync(ct);
            await transaction.CommitAsync(ct);
        }
        else
        {
            await SaveInlineAsync(carryOver, ct);
        }

        NotifyOutboxStaged(stagedOutbox, ambientTransaction);

        cache.Invalidate();
        keywordWeightsCache.Invalidate();
        try
        {
            await InvalidateTasteProfileAsync(ct);
        }
        finally
        {
            await DispatchStatusTransitionsAsync(transitions, committedDeferred);
        }
    }

    private void NotifyOutboxStaged(bool stagedOutbox, bool ambientTransaction)
    {
        if (stagedOutbox && !ambientTransaction)
        {
            outboxWakeSignal?.Notify();
        }
    }

    private bool HasStagedOutboxRows() =>
        db.ChangeTracker.Entries<OutboxMessageRecord>().Any(entry => entry.State == EntityState.Added);

    private async Task SaveInlineAsync(bool carryOver, CancellationToken ct)
    {
        if (carryOver)
        {
            await ApplyMarkedTitleCarryOverAsync(ct);
        }

        if (!HasMetadataWrites())
        {
            await ApplyAndPersistAsync(ct);
        }
        else if (db.Database.CurrentTransaction is not null)
        {
            await RunAmbientMetadataWriteAsync(ct);
        }
        else
        {
            await SaveMetadataWithRetryAsync(ct);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        try
        {
            await FlushPendingAsync();
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Flushing deferred enrichment status notifications failed while disposing the movie repository.");
        }
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        try
        {
            FlushPendingAsync().GetAwaiter().GetResult();
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Flushing deferred enrichment status notifications failed while disposing the movie repository.");
        }
    }

    private List<StatusTransition> CaptureStatusTransitions()
    {
        var transitions = new List<StatusTransition>();
        foreach (var tracked in identityMap.Values)
        {
            if (!tracked.IsNew && tracked.Baseline.Status == tracked.Movie.Status)
            {
                continue;
            }

            transitions.Add(new StatusTransition(tracked.Movie.Id, tracked.Movie.Status));
        }

        return transitions;
    }

    private async Task DispatchStatusTransitionsAsync(
        IReadOnlyList<StatusTransition> transitions,
        IReadOnlyList<StatusTransition> committedDeferred)
    {
        if (db.Database.CurrentTransaction is not null)
        {
            foreach (var transition in transitions)
            {
                DeferOrReplace(pendingAmbientTransitions, transition);
            }

            return;
        }

        foreach (var transition in committedDeferred)
        {
            await NotifyAsync(transition);
        }

        foreach (var transition in transitions)
        {
            await NotifyAsync(transition);
        }
    }

    private async Task<List<StatusTransition>> TakeCommittedDeferredAsync()
    {
        var deferred = pendingAmbientTransitions;
        pendingAmbientTransitions = [];
        if (db.Database.CurrentTransaction is not null)
        {
            pendingAmbientTransitions = deferred;
            return [];
        }

        var committed = new List<StatusTransition>(deferred.Count);
        foreach (var transition in deferred)
        {
            if (await IsStatusCommittedAsync(transition))
            {
                committed.Add(transition);
            }
        }

        return committed;
    }

    private async Task FlushPendingAsync()
    {
        var deferred = pendingAmbientTransitions;
        pendingAmbientTransitions = [];
        if (db.Database.CurrentTransaction is not null)
        {
            pendingAmbientTransitions = deferred;
            return;
        }

        foreach (var transition in deferred)
        {
            try
            {
                if (await IsStatusCommittedAsync(transition))
                {
                    await NotifyAsync(transition);
                }
            }
            catch (Exception exception)
            {
                logger.LogWarning(
                    exception,
                    "Deferred enrichment status notification failed for movie {MovieId}.",
                    transition.MovieId.Value);
            }
        }
    }

    private static void DeferOrReplace(List<StatusTransition> deferred, StatusTransition transition)
    {
        var index = deferred.FindIndex(candidate => candidate.MovieId == transition.MovieId);
        if (index >= 0)
        {
            deferred[index] = transition;
            return;
        }

        deferred.Add(transition);
    }

    private async Task<bool> IsStatusCommittedAsync(StatusTransition transition)
    {
        var status = await db.Movies
            .AsNoTracking()
            .Where(movie => movie.Id == transition.MovieId)
            .Select(movie => movie.Status)
            .SingleOrDefaultAsync(CancellationToken.None);
        return status == transition.Status;
    }

    private async Task NotifyAsync(StatusTransition transition)
    {
        try
        {
            await notifier.NotifyAsync(transition.MovieId, transition.Status, CancellationToken.None);
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                exception,
                "Post-commit enrichment status notification failed for movie {MovieId} at {EnrichmentStatus}.",
                transition.MovieId.Value,
                transition.Status.Name);
        }
    }

    private async Task InvalidateTasteProfileAsync(CancellationToken ct)
    {
        if (tasteProfileCache is not null)
        {
            await tasteProfileCache.InvalidateAsync(ct);
        }
    }

    private async Task ApplyMarkedTitleCarryOverAsync(CancellationToken ct)
    {
        var candidates = identityMap.Values
            .Where(tracked => tracked.Movie.TmdbId is > 0
                              && tracked.Baseline.TmdbId != tracked.Movie.TmdbId)
            .ToList();
        foreach (var tracked in candidates)
        {
            if (tracked.Movie.TmdbId is not { } tmdbId)
            {
                continue;
            }

            await ApplyCarryOverForAsync(tracked, tmdbId, ct);
        }
    }

    private async Task ApplyCarryOverForAsync(TrackedMovie tracked, int tmdbId, CancellationToken ct)
    {
        await MarkedTitleRecommendationCoordination.AcquireChoiceLockAsync(db, tmdbId, ct);
        var choice = await db.Set<OutsideLibraryChoiceRecord>()
            .AsNoTracking()
            .SingleOrDefaultAsync(record => record.TmdbId == tmdbId, ct);
        if (choice is null)
        {
            return;
        }

        ApplyCarryOverUserState(tracked, choice.Choice);
        await MarkedTitleRecommendationCoordination.DeleteRecommendationsAsync(db, tmdbId, ct);
        await db.Set<OutsideLibraryChoiceRecord>()
            .Where(record => record.TmdbId == tmdbId)
            .ExecuteDeleteAsync(ct);
    }

    private static void ApplyCarryOverUserState(TrackedMovie tracked, OutsideLibraryChoice choice)
    {
        if (choice.Equals(OutsideLibraryChoice.Watched))
        {
            if (!tracked.Movie.IsWatched)
            {
                tracked.Movie.MarkWatched();
            }

            return;
        }

        if (!choice.Equals(OutsideLibraryChoice.Liked))
        {
            return;
        }

        if (tracked.Movie.Review.Equals(Review.None))
        {
            tracked.Movie.AssignReview(Review.Liked);
        }

        if (!tracked.Movie.IsWatched)
        {
            tracked.Movie.MarkWatched();
        }
    }

    private async Task ApplyAndPersistAsync(CancellationToken ct)
    {
        foreach (var tracked in identityMap.Values)
        {
            Apply(tracked.Movie, tracked.Record, tracked.Baseline);
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException exception) when (IsLibraryPathConflict(exception))
        {
            db.ChangeTracker.Clear();
            identityMap.Clear();
            throw new DuplicateLibraryPathException(
                "A movie already holds this library path.",
                exception);
        }
        catch (Exception exception) when (IsImdbIdConflict(exception))
        {
            ResetAfterDuplicateImdbId();
            throw new DuplicateImdbIdException(exception.Message, exception);
        }

        RefreshBaselines();
    }

    private void RefreshBaselines()
    {
        foreach (var tracked in identityMap.Values)
        {
            tracked.Baseline = Baseline.From(tracked.Movie);
            tracked.IsNew = false;
        }
    }

    private bool HasMetadataWrites() =>
        identityMap.Values.Any(tracked => MetadataWriteRequired(tracked.Baseline.Metadata, tracked.Movie.Metadata));

    internal static bool MetadataWriteRequired(MovieMetadata? baseline, MovieMetadata? current)
    {
        if (Equals(baseline, current))
        {
            return false;
        }

        return baseline is null
            || current is null
            || !WithoutRecommendationOutcome(baseline).Equals(WithoutRecommendationOutcome(current));
    }

    private static MovieMetadata WithoutRecommendationOutcome(MovieMetadata metadata) =>
        metadata.RecommendedTmdbIds is { Count: > 0 }
            ? metadata
            : metadata.WithTmdbIdentity(metadata.TmdbId, recommendedTmdbMovies: null);

    private async Task SaveMetadataWithRetryAsync(CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await using var transaction = await db.Database
                    .BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
                await RunMetadataWriteAsync(ct);
                await transaction.CommitAsync(ct);
                return;
            }
            catch (Exception exception) when (attempt <= metadataRetryDelays.Length && IsRetryableConflict(exception))
            {
                await Task.Delay(metadataRetryDelays[attempt - 1], timeProvider, ct);
            }
            catch (Exception exception) when (IsImdbIdConflict(exception))
            {
                ResetAfterDuplicateImdbId();
                throw new DuplicateImdbIdException(exception.Message, exception);
            }
            catch
            {
                db.ChangeTracker.Clear();
                throw;
            }
        }
    }

    private async Task RunAmbientMetadataWriteAsync(CancellationToken ct)
    {
        try
        {
            await RunMetadataWriteAsync(ct);
        }
        catch (Exception exception) when (IsImdbIdConflict(exception))
        {
            ResetAfterDuplicateImdbId();
            throw new DuplicateImdbIdException(exception.Message, exception);
        }
        catch
        {
            db.ChangeTracker.Clear();
            throw;
        }
    }

    private void ResetAfterDuplicateImdbId()
    {
        db.ChangeTracker.Clear();
        identityMap.Clear();
    }

    private async Task RunMetadataWriteAsync(CancellationToken ct)
    {
        await RebuildTrackingAsync(ct);

        var metadataTracked = identityMap.Values
            .Where(tracked => MetadataWriteRequired(tracked.Baseline.Metadata, tracked.Movie.Metadata))
            .ToList();

        foreach (var tracked in identityMap.Values)
        {
            Apply(tracked.Movie, tracked.Record, tracked.Baseline);
        }

        await AcquireSnapshotLocksAsync(metadataTracked, ct);
        foreach (var tracked in metadataTracked)
        {
            await ReplaceAssociationsAsync(tracked.Record, tracked.Movie.Metadata, ct);
        }

        await ApplyCollectionsAsync(metadataTracked, ct);

        await db.SaveChangesAsync(ct);

        RefreshBaselines();
    }

    private async Task ApplyCollectionsAsync(IReadOnlyList<TrackedMovie> metadataTracked, CancellationToken ct)
    {
        var desired = CollectDesiredCollections(metadataTracked);
        if (desired.Count == 0)
        {
            return;
        }

        await UpsertCollectionsAsync(desired, ct);
    }

    private static Dictionary<int, string> CollectDesiredCollections(IReadOnlyList<TrackedMovie> metadataTracked)
    {
        var desired = new Dictionary<int, string>();
        foreach (var tracked in metadataTracked)
        {
            if (tracked.Movie.Metadata is { CollectionId: { } id, CollectionName: { } name })
            {
                desired[id] = name;
            }
        }

        return desired;
    }

    private async Task UpsertCollectionsAsync(Dictionary<int, string> desired, CancellationToken ct)
    {
        var ids = desired.Keys.Order().ToArray();
        var existing = await db.Collections
            .Where(collection => ids.Contains(collection.Id))
            .ToDictionaryAsync(collection => collection.Id, ct);
        foreach (var id in ids)
        {
            ApplyCollection(id, desired[id], existing);
        }
    }

    private void ApplyCollection(int id, string name, Dictionary<int, CollectionRecord> existing)
    {
        if (!existing.TryGetValue(id, out var collection))
        {
            db.Collections.Add(new CollectionRecord { Id = id, Name = name });
            return;
        }

        if (!string.Equals(collection.Name, name, StringComparison.Ordinal))
        {
            collection.Name = name;
        }
    }

    private async Task RebuildTrackingAsync(CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        foreach (var tracked in identityMap.Values)
        {
            var record = await LoadTrackedRecordAsync(tracked.Movie.Id, ct);
            if (record is null)
            {
                record = ToRecord(tracked.Movie);
                db.Movies.Add(record);
            }

            tracked.Record = record;
        }
    }

    private Task<MovieRecord?> LoadTrackedRecordAsync(MovieId id, CancellationToken ct) =>
        db.Movies
            .Include(movie => movie.Actors)
            .Include(movie => movie.Directors)
            .Include(movie => movie.Genres)
            .Include(movie => movie.Writers)
            .Include(movie => movie.Keywords)
            .Include(movie => movie.FullCast)
            .Include(movie => movie.Collection)
            .Include(movie => movie.Recommendations)
            .AsSplitQuery()
            .SingleOrDefaultAsync(movie => movie.Id == id, ct);

    private async Task AcquireSnapshotLocksAsync(IReadOnlyList<TrackedMovie> tracked, CancellationToken ct)
    {
        var keys = new List<(int RoleId, string Name)>();
        var keywordIds = new SortedSet<int>();
        foreach (var item in tracked)
        {
            CollectAssociationLocks(keys, item.Movie.Metadata);
            CollectSignalLocks(keys, keywordIds, item.Movie.Metadata?.Signals);
        }

        var ordered = keys
            .Distinct()
            .OrderBy(key => key.RoleId)
            .ThenBy(key => key.Name, StringComparer.Ordinal);

        foreach (var (roleId, name) in ordered)
        {
            await db.Database.ExecuteSqlRawAsync(
                "SELECT pg_advisory_xact_lock({0}, hashtext({1}))",
                [roleId, name],
                ct);
        }

        foreach (var keywordId in keywordIds)
        {
            await db.Database.ExecuteSqlRawAsync(
                "SELECT pg_advisory_xact_lock({0}, {1})",
                [KeywordLockNamespace, keywordId],
                ct);
        }
    }

    private static void CollectAssociationLocks(List<(int RoleId, string Name)> keys, MovieMetadata? metadata)
    {
        if (metadata is not { } present)
        {
            return;
        }

        CollectKeys(keys, 1, NormalizeUnique(present.Genres));
        CollectKeys(keys, 2, NormalizeUnique(present.Directors));
        CollectKeys(keys, 3, NormalizeUnique(present.Writers));
        CollectKeys(keys, 4, NormalizeUnique(present.Actors));
    }

    private static void CollectSignalLocks(
        List<(int RoleId, string Name)> keys,
        SortedSet<int> keywordIds,
        MovieSignalSnapshot? signals)
    {
        if (signals is null)
        {
            return;
        }

        if (signals.KeywordAvailability == SignalAvailability.Available)
        {
            keywordIds.UnionWith(signals.Keywords.Select(keyword => keyword.Id));
        }

        if (signals.FullCastAvailability == SignalAvailability.Available)
        {
            CollectKeys(keys, 4, NormalizeUnique(signals.FullCast));
        }
    }

    private static void CollectKeys(List<(int RoleId, string Name)> keys, int roleId, List<string> names)
    {
        foreach (var name in names)
        {
            keys.Add((roleId, Normalize(name)));
        }
    }

    private async Task ReplaceAssociationsAsync(MovieRecord record, MovieMetadata? metadata, CancellationToken ct)
    {
        if (metadata is null)
        {
            record.TmdbCastOrder = null;
            record.Actors.Clear();
            record.Directors.Clear();
            record.Genres.Clear();
            record.Writers.Clear();
            record.Keywords.Clear();
            record.FullCast.Clear();
            return;
        }

        await ReplaceRoleAsync(db.Actors, record.Actors, metadata.Actors, actor => actor.Name,
            name => new ActorRecord { Name = name }, ct);
        await ReplaceRoleAsync(db.Directors, record.Directors, metadata.Directors, director => director.Name,
            name => new DirectorRecord { Name = name }, ct);
        await ReplaceRoleAsync(db.Genres, record.Genres, metadata.Genres, genre => genre.Name,
            name => new GenreRecord { Name = name }, ct);
        await ReplaceRoleAsync(db.Writers, record.Writers, metadata.Writers, writer => writer.Name,
            name => new WriterRecord { Name = name }, ct);
        await ReplaceSignalAssociationsAsync(record, metadata.Signals, ct);
    }

    private async Task ReplaceSignalAssociationsAsync(
        MovieRecord record,
        MovieSignalSnapshot? signals,
        CancellationToken ct)
    {
        await ReplaceKeywordsAsync(record, signals, ct);
        await ReplaceFullCastAsync(record, signals, ct);
    }

    private async Task ReplaceKeywordsAsync(MovieRecord record, MovieSignalSnapshot? signals, CancellationToken ct)
    {
        var availability = signals?.KeywordAvailability ?? SignalAvailability.Unavailable;
        if (availability == SignalAvailability.Unavailable)
        {
            return;
        }

        var desired = DesiredKeywords(signals, availability);
        var existing = await LoadKeywordCacheAsync(desired, ct);
        RemoveMissingKeywords(record, desired);
        AddMissingKeywords(record, desired, existing);
    }

    private static ImmutableArray<MovieKeyword> DesiredKeywords(MovieSignalSnapshot? signals, SignalAvailability availability) =>
        availability == SignalAvailability.KnownEmpty
            ? ImmutableArray<MovieKeyword>.Empty
            : signals?.Keywords ?? ImmutableArray<MovieKeyword>.Empty;

    private static void RemoveMissingKeywords(MovieRecord record, ImmutableArray<MovieKeyword> desired)
    {
        var wanted = new HashSet<int>(desired.Select(keyword => keyword.Id));
        foreach (var current in record.Keywords.Where(keyword => !wanted.Contains(keyword.Id)).ToList())
        {
            record.Keywords.Remove(current);
        }
    }

    private void AddMissingKeywords(MovieRecord record, ImmutableArray<MovieKeyword> desired, Dictionary<int, KeywordRecord> existing)
    {
        var present = new HashSet<int>(record.Keywords.Select(keyword => keyword.Id));
        foreach (var keyword in desired)
        {
            if (present.Add(keyword.Id))
            {
                record.Keywords.Add(ResolveKeyword(keyword, existing));
            }
            else
            {
                ResolveKeyword(keyword, existing);
            }
        }
    }

    private async Task<Dictionary<int, KeywordRecord>> LoadKeywordCacheAsync(
        IEnumerable<MovieKeyword> keywords,
        CancellationToken ct)
    {
        var ids = keywords.Select(keyword => keyword.Id).Distinct().ToArray();
        var existing = await db.Keywords
            .Where(keyword => ids.Contains(keyword.Id))
            .ToDictionaryAsync(keyword => keyword.Id, ct);
        foreach (var tracked in db.Keywords.Local)
        {
            if (Array.IndexOf(ids, tracked.Id) >= 0)
            {
                existing[tracked.Id] = tracked;
            }
        }

        return existing;
    }

    private KeywordRecord ResolveKeyword(MovieKeyword keyword, Dictionary<int, KeywordRecord> existing)
    {
        if (existing.TryGetValue(keyword.Id, out var record))
        {
            if (!string.Equals(record.Name, keyword.Name, StringComparison.Ordinal))
            {
                record.Name = keyword.Name;
            }

            return record;
        }

        var created = new KeywordRecord { Id = keyword.Id, Name = keyword.Name };
        existing.Add(keyword.Id, created);
        db.Keywords.Add(created);
        return created;
    }

    private async Task ReplaceFullCastAsync(MovieRecord record, MovieSignalSnapshot? signals, CancellationToken ct)
    {
        var availability = signals?.FullCastAvailability ?? SignalAvailability.Unavailable;
        if (availability == SignalAvailability.Unavailable)
        {
            return;
        }

        if (signals?.OrderedCast is { } ordered)
        {
            record.TmdbCastOrder = [.. ordered];
        }

        await ReplaceRoleAsync(db.Actors, record.FullCast, DesiredFullCast(signals, availability), actor => actor.Name,
            name => new ActorRecord { Name = name }, ct);
    }

    private static IEnumerable<string> DesiredFullCast(MovieSignalSnapshot? signals, SignalAvailability availability) =>
        availability == SignalAvailability.KnownEmpty
            ? Enumerable.Empty<string>()
            : signals?.FullCast ?? Enumerable.Empty<string>();

    private static async Task ReplaceRoleAsync<TEntity>(
        DbSet<TEntity> set,
        ICollection<TEntity> collection,
        IEnumerable<string> names,
        Func<TEntity, string> nameOf,
        Func<string, TEntity> create,
        CancellationToken ct)
        where TEntity : class
    {
        var desired = NormalizeUnique(names);
        var existing = await LoadMatchingAsync(set, desired, nameOf, ct);
        var byKey = new Dictionary<string, TEntity>(StringComparer.Ordinal);
        foreach (var entity in existing)
        {
            byKey[Normalize(nameOf(entity))] = entity;
        }

        var wanted = new HashSet<string>(desired.Select(Normalize), StringComparer.Ordinal);
        foreach (var entity in collection.ToList())
        {
            if (!wanted.Contains(Normalize(nameOf(entity))))
            {
                collection.Remove(entity);
            }
        }

        var present = new HashSet<string>(collection.Select(entity => Normalize(nameOf(entity))), StringComparer.Ordinal);
        foreach (var name in desired)
        {
            var key = Normalize(name);
            if (present.Add(key))
            {
                collection.Add(ResolveRoleEntity(set, byKey, key, name, create));
            }
        }
    }

    private static TEntity ResolveRoleEntity<TEntity>(
        DbSet<TEntity> set,
        Dictionary<string, TEntity> byKey,
        string key,
        string name,
        Func<string, TEntity> create)
        where TEntity : class
    {
        if (byKey.TryGetValue(key, out var entity))
        {
            return entity;
        }

        entity = create(name);
        set.Add(entity);
        byKey[key] = entity;
        return entity;
    }

    private static async Task<List<TEntity>> LoadMatchingAsync<TEntity>(
        DbSet<TEntity> set,
        IReadOnlyList<string> candidateNames,
        Func<TEntity, string> nameOf,
        CancellationToken ct)
        where TEntity : class
    {
        var wanted = new HashSet<string>(candidateNames.Select(Normalize), StringComparer.Ordinal);
        var candidates = await set
            .Where(entity => wanted.Contains(EF.Property<string>(entity, "Name").Trim().ToLower()))
            .ToListAsync(ct);
        candidates.AddRange(set.Local);
        var matches = new List<TEntity>();
        foreach (var entity in candidates)
        {
            if (wanted.Contains(Normalize(nameOf(entity))))
            {
                matches.Add(entity);
            }
        }

        return matches;
    }

    private static List<string> NormalizeUnique(IEnumerable<string> names)
    {
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var raw in names)
        {
            var trimmed = raw.Trim();
            if (trimmed.Length == 0)
            {
                continue;
            }

            if (seen.Add(Normalize(trimmed)))
            {
                result.Add(trimmed);
            }
        }

        return result;
    }

    private static string Normalize(string name) => name.Trim().ToLowerInvariant();

    private static bool IsRetryableConflict(Exception exception) =>
        UnwrapPostgres(exception) is { } postgres && IsRetryableSqlState(postgres);

    private static bool IsImdbIdConflict(Exception exception) =>
        UnwrapPostgres(exception) is { SqlState: "23505" } postgres && IsImdbIdUniqueIndex(postgres.ConstraintName);

    private static bool IsImdbIdUniqueIndex(string? constraintName) =>
        constraintName is not null
        && (string.Equals(constraintName, ImdbIdIndexName, StringComparison.Ordinal)
            || string.Equals(constraintName, ManualImdbIdIndexName, StringComparison.Ordinal));

    private static bool IsLibraryPathConflict(Exception exception) =>
        UnwrapPostgres(exception) is { SqlState: "23505" } postgres
        && postgres.ConstraintName is LibraryPathIndexName or LibraryPathKeyIndexName;

    private static PostgresException? UnwrapPostgres(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is PostgresException postgres)
            {
                return postgres;
            }
        }

        return null;
    }

    internal static bool IsRetryableSqlState(string? sqlState, string? constraintName) =>
        sqlState switch
        {
            "40001" or "40P01" => true,
            "23505" => IsMovieOrJoinPrimaryKey(constraintName)
                || IsCollectionPrimaryKey(constraintName)
                || IsKeywordPrimaryKey(constraintName),
            _ => false,
        };

    internal static bool IsMovieOrJoinPrimaryKey(string? constraintName) =>
        constraintName is not null
        && (string.Equals(constraintName, "PK_movies", StringComparison.Ordinal)
            || constraintName.StartsWith("PK_movie_", StringComparison.Ordinal));

    private static bool IsCollectionPrimaryKey(string? constraintName) =>
        string.Equals(constraintName, "PK_collections", StringComparison.Ordinal);

    private static bool IsKeywordPrimaryKey(string? constraintName) =>
        string.Equals(constraintName, "PK_keywords", StringComparison.Ordinal);

    private static bool IsRetryableSqlState(PostgresException exception) =>
        IsRetryableSqlState(exception.SqlState, exception.ConstraintName);

    public async Task<bool> TryClaimForEnrichmentAsync(MovieId id, CancellationToken ct)
    {
        var now = timeProvider.GetUtcNow();
        var leaseExpiry = now - claimLease;
        var rows = await db.Movies
            .Where(movie => movie.Id == id
                && movie.Status == EnrichmentStatus.Pending
                && (movie.LastAttemptAt == null || movie.LastAttemptAt < leaseExpiry))
            .Where(IsDeferralElapsed(now))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(movie => movie.LastAttemptAt, now)
                .SetProperty(movie => movie.EnrichmentAttempts, movie => movie.EnrichmentAttempts + 1)
                .SetProperty(movie => movie.EnrichmentDeferredUntil, (DateTimeOffset?)null), ct);

        if (rows != 1)
        {
            return false;
        }

        return true;
    }

    public async Task<IReadOnlyList<MovieId>> FindStrandedMovieIdsAsync(DateTimeOffset leaseCutoff, CancellationToken ct)
    {
        var now = timeProvider.GetUtcNow();
        var ids = await db.Movies
            .AsNoTracking()
            .Where(movie => movie.Status == EnrichmentStatus.Pending
                && (movie.LastAttemptAt == null || movie.LastAttemptAt < leaseCutoff))
            .Where(IsDeferralElapsed(now))
            .Select(movie => movie.Id)
            .ToArrayAsync(ct);
        return PresentIds(ids);
    }

    public async Task<IReadOnlyList<MovieId>> SnapshotMovieIdsAsync(CancellationToken ct)
    {
        var ids = await db.Movies
            .AsNoTracking()
            .OrderBy(movie => movie.Id)
            .Select(movie => movie.Id)
            .ToArrayAsync(ct);
        return PresentIds(ids);
    }

    public async Task<IReadOnlyList<LibraryPath>> SnapshotMoviePathsAsync(CancellationToken ct)
    {
        var paths = await db.Movies
            .AsNoTracking()
            .OrderBy(movie => movie.Id)
            .Select(movie => movie.LibraryPath)
            .ToArrayAsync(ct);
        return paths;
    }

    public async Task<IReadOnlyList<Movie>> FindFailedMoviesAsync(CancellationToken ct)
    {
        var records = await db.Movies
            .Include(movie => movie.Actors)
            .Include(movie => movie.Directors)
            .Include(movie => movie.Genres)
            .Include(movie => movie.Writers)
            .Include(movie => movie.Keywords)
            .Include(movie => movie.FullCast)
            .Include(movie => movie.Collection)
            .Include(movie => movie.Recommendations)
            .AsSplitQuery()
            .Where(movie => movie.Status == EnrichmentStatus.Failed)
            .OrderBy(movie => movie.Id)
            .ToArrayAsync(ct);
        var movies = new List<Movie>(records.Length);
        foreach (var record in records)
        {
            if (record.Id is not { } id)
            {
                continue;
            }

            if (identityMap.TryGetValue(id, out var tracked))
            {
                movies.Add(tracked.Movie);
            }
            else
            {
                var movie = ToDomain(record);
                identityMap.Add(movie.Id, new TrackedMovie(movie, record, Baseline.From(movie)));
                movies.Add(movie);
            }
        }

        return movies;
    }

    private static Expression<Func<MovieRecord, bool>> IsDeferralElapsed(DateTimeOffset now) =>
        movie => movie.EnrichmentDeferredUntil == null || movie.EnrichmentDeferredUntil <= now;

    public async Task<string?> GetPlotAsync(MovieId id, CancellationToken ct) =>
        await db.Movies
            .AsNoTracking()
            .Where(movie => movie.Id == id)
            .Select(movie => movie.Plot)
            .SingleOrDefaultAsync(ct);

    public async Task<EnrichmentResultSummary> GetEnrichmentResultSummaryAsync(CancellationToken ct)
    {
        const string sql = """
            SELECT MAX(enriched_at) AS "LatestEnrichedAt",
                   COUNT(*) FILTER (WHERE enrichment_failure_category IS NOT NULL)::int AS "FailedCount",
                   (SELECT enrichment_failure_category
                    FROM movies
                    WHERE enrichment_failure_category IS NOT NULL
                    GROUP BY enrichment_failure_category
                    ORDER BY COUNT(*) DESC, enrichment_failure_category ASC
                    LIMIT 1) AS "MostFrequentCategory"
            FROM movies
            """;
        var row = await db.Database.SqlQueryRaw<EnrichmentAggregateRow>(sql).SingleAsync(ct);
        return new EnrichmentResultSummary(row.LatestEnrichedAt, row.FailedCount, FromCode(row.MostFrequentCategory));
    }

    private static EnrichmentFailureCategory? FromCode(string? code)
    {
        foreach (var category in KnownCategories)
        {
            if (string.Equals(code, category.Code, StringComparison.Ordinal))
            {
                return category;
            }
        }

        return null;
    }

    public async Task<MovieId?> FindMovieIdByImdbIdAsync(ImdbId imdbId, CancellationToken ct)
    {
        var ids = await db.Movies
            .AsNoTracking()
            .Where(movie => movie.ImdbId == imdbId || movie.ManualImdbId == imdbId)
            .Select(movie => movie.Id)
            .ToArrayAsync(ct);
        return PresentIds(ids).FirstOrDefault();
    }

    private static MovieId[] PresentIds(MovieId?[] ids)
    {
        var present = new List<MovieId>(ids.Length);
        foreach (var id in ids)
        {
            if (id is not null)
            {
                present.Add(id);
            }
        }

        return [.. present];
    }

    private static void Apply(Movie movie, MovieRecord record, Baseline baseline)
    {
        ApplyFormat(movie, record, baseline);
        ApplyState(movie, record, baseline);
        ApplyAttempts(movie, record, baseline);
        ApplyMetadata(movie, record, baseline);
        ApplyRecommendations(movie, record, baseline);
    }

    private static void ApplyRecommendations(Movie movie, MovieRecord record, Baseline baseline)
    {
        if (movie.RecommendedTmdbMovies is { } recommended)
        {
            ReplaceRecommendations(record, recommended);
            return;
        }

        if (baseline.TmdbId != movie.TmdbId)
        {
            record.Recommendations.Clear();
        }
    }

    private static void ReplaceRecommendations(MovieRecord record, IReadOnlyList<RecommendedTmdbMovie> recommended)
    {
        var wanted = new HashSet<int>(recommended.Select(movie => movie.TmdbId));
        foreach (var current in record.Recommendations
            .Where(existing => !wanted.Contains(existing.RecommendedTmdbId))
            .ToList())
        {
            record.Recommendations.Remove(current);
        }

        var present = record.Recommendations.ToDictionary(
            existing => existing.RecommendedTmdbId,
            existing => existing);
        foreach (var movie in recommended)
        {
            if (present.TryGetValue(movie.TmdbId, out var existing))
            {
                ApplyRecommendationMetadata(existing, movie);
                continue;
            }

            var added = ToRecommendationRecord(record.Id, movie);
            present.Add(added.RecommendedTmdbId, added);
            record.Recommendations.Add(added);
        }
    }

    private static void ApplyRecommendationMetadata(MovieRecommendationRecord record, RecommendedTmdbMovie movie)
    {
        if (!movie.HasTitle)
        {
            return;
        }

        record.Title = movie.Title;
        record.ReleaseYear = movie.ReleaseYear;
        record.PosterPath = movie.PosterPath;
    }

    private static void ApplyFormat(Movie movie, MovieRecord record, Baseline baseline)
    {
        if (baseline.Format != movie.Format)
        {
            record.Format = movie.Format;
        }
    }

    private static void ApplyState(Movie movie, MovieRecord record, Baseline baseline)
    {
        ApplyWatchState(movie, record, baseline);
        ApplyEnrichmentState(movie, record, baseline);
    }

    private static void ApplyWatchState(Movie movie, MovieRecord record, Baseline baseline)
    {
        if (baseline.IsInWatchlist != movie.IsInWatchlist)
        {
            record.IsInWatchlist = movie.IsInWatchlist;
        }

        if (baseline.IsWatched != movie.IsWatched)
        {
            record.IsWatched = movie.IsWatched;
        }

        if (baseline.Review != movie.Review)
        {
            record.Review = movie.Review;
        }
    }

    private static void ApplyEnrichmentState(Movie movie, MovieRecord record, Baseline baseline)
    {
        if (baseline.Status != movie.Status)
        {
            record.Status = movie.Status;
        }

        if (baseline.EnrichedAt != movie.EnrichedAt)
        {
            record.EnrichedAt = movie.EnrichedAt;
        }

        if (baseline.ManualImdbId != movie.ManualImdbId)
        {
            record.ManualImdbId = movie.ManualImdbId;
        }

        if (baseline.TmdbId != movie.TmdbId)
        {
            record.TmdbCastOrder = null;
            record.TmdbId = movie.TmdbId;
        }
    }

    private static void ApplyAttempts(Movie movie, MovieRecord record, Baseline baseline)
    {
        if (baseline.LastFailureCategory != movie.LastFailureCategory)
        {
            record.EnrichmentFailureCategory = movie.LastFailureCategory;
        }

        if (baseline.LastAttemptAt != movie.LastAttemptAt)
        {
            record.LastAttemptAt = movie.LastAttemptAt;
        }

        if (baseline.EnrichmentDeferredUntil != movie.EnrichmentDeferredUntil)
        {
            record.EnrichmentDeferredUntil = movie.EnrichmentDeferredUntil;
        }
    }

    private static void ApplyMetadata(Movie movie, MovieRecord record, Baseline baseline)
    {
        if (MetadataWriteRequired(baseline.Metadata, movie.Metadata))
        {
            CopyMetadata(record, movie.Metadata);
        }
    }

    private static Movie ToDomain(MovieRecord record)
    {
        if (record.Id is null)
        {
            throw new InvalidOperationException("The database returned a movie row without an id.");
        }

        var collectionId = record.CollectionId is { } availableId && record.Collection is not null
            ? availableId
            : (int?)null;
        var collectionName = record.Collection?.Name;
        var recommendedTmdbMovies = record.Recommendations
            .OrderBy(recommendation => recommendation.RecommendedTmdbId)
            .Select(recommendation => new RecommendedTmdbMovie(
                recommendation.RecommendedTmdbId,
                recommendation.Title,
                recommendation.ReleaseYear,
                recommendation.PosterPath))
            .ToArray();
        MovieMetadata? metadata = record.MetadataTitle is null
            ? null
            : new MovieMetadata(
                record.MetadataTitle,
                record.Plot,
                record.ReleaseYear,
                record.RuntimeMinutes,
                record.ImdbRating,
                record.ImdbId,
                record.PosterUrl,
                record.RottenTomatoesRating,
                record.MetaScore,
                record.Directors.Select(director => director.Name),
                record.Actors.Select(actor => actor.Name),
                record.Genres.Select(genre => genre.Name),
                record.Writers.Select(writer => writer.Name),
                collectionId,
                collectionName,
                Signals(record),
                record.TrailerKey,
                record.TmdbId,
                recommendedTmdbMovies: recommendedTmdbMovies.Length == 0 ? null : recommendedTmdbMovies);

        return Movie.Rehydrate(
            id: record.Id,
            title: record.Title,
            path: record.LibraryPath,
            format: record.Format,
            isInWatchlist: record.IsInWatchlist,
            metadata: metadata,
            status: record.Status,
            enrichedAt: record.EnrichedAt,
            enrichmentAttempts: record.EnrichmentAttempts,
            lastFailureCategory: record.EnrichmentFailureCategory,
            lastAttemptAt: record.LastAttemptAt,
            parsedReleaseYear: record.ParsedReleaseYear,
            manualImdbId: record.ManualImdbId,
            isWatched: record.IsWatched,
            review: record.Review,
            enrichmentDeferredUntil: record.EnrichmentDeferredUntil,
            tmdbId: record.TmdbId,
            recommendedTmdbMovies: recommendedTmdbMovies.Length == 0 ? null : recommendedTmdbMovies);
    }

    private static MovieSignalSnapshot? Signals(MovieRecord record) =>
        MovieSignalSnapshot.FromPersisted(
            record.Keywords
                .OrderBy(keyword => keyword.Id)
                .Select(keyword => new MovieKeyword(keyword.Id, keyword.Name)),
            record.FullCast.Select(actor => actor.Name),
            record.CollectionId is not null,
            record.TmdbCastOrder);

    private sealed class TrackedMovie(Movie movie, MovieRecord record, Baseline baseline)
    {
        public Movie Movie { get; } = movie;
        public MovieRecord Record { get; set; } = record;
        public Baseline Baseline { get; set; } = baseline;
        public bool IsNew { get; set; }
    }

    private readonly record struct StatusTransition(MovieId MovieId, EnrichmentStatus Status);

    // ReSharper disable UnusedAutoPropertyAccessor.Local // EF SqlQueryRaw materializes these properties reflectively.
    private sealed class EnrichmentAggregateRow
    {
        public DateTimeOffset? LatestEnrichedAt { get; set; }

        public int FailedCount { get; set; }

        public string? MostFrequentCategory { get; set; }
    }
    // ReSharper restore UnusedAutoPropertyAccessor.Local

    private sealed record Baseline(
        MediaFormat Format,
        bool IsInWatchlist,
        bool IsWatched,
        Review Review,
        EnrichmentStatus Status,
        DateTimeOffset? EnrichedAt,
        EnrichmentFailureCategory? LastFailureCategory,
        DateTimeOffset? LastAttemptAt,
        DateTimeOffset? EnrichmentDeferredUntil,
        MovieMetadata? Metadata,
        ImdbId? ManualImdbId,
        int? TmdbId)
    {
        public static Baseline From(Movie movie) => new(
            movie.Format,
            movie.IsInWatchlist,
            movie.IsWatched,
            movie.Review,
            movie.Status,
            movie.EnrichedAt,
            movie.LastFailureCategory,
            movie.LastAttemptAt,
            movie.EnrichmentDeferredUntil,
            movie.Metadata,
            movie.ManualImdbId,
            movie.TmdbId);
    }
}

