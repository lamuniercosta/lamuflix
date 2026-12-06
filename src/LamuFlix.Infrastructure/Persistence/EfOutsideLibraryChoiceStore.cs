using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Infrastructure.Persistence.Records;
using Microsoft.EntityFrameworkCore;

namespace LamuFlix.Infrastructure.Persistence;

public sealed class EfOutsideLibraryChoiceStore
{
    private readonly LamuFlixDbContext db;
    private readonly TimeProvider timeProvider;

    public EfOutsideLibraryChoiceStore(LamuFlixDbContext db, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(timeProvider);
        this.db = db;
        this.timeProvider = timeProvider;
    }

    public Task<OutsideLibraryChoiceRecord?> ReadAsync(int tmdbId, CancellationToken cancellationToken) =>
        db.Set<OutsideLibraryChoiceRecord>()
            .AsNoTracking()
            .SingleOrDefaultAsync(choice => choice.TmdbId == tmdbId, cancellationToken);

    public async Task<OutsideLibraryChoiceRecord> RecordAsync(
        int tmdbId,
        OutsideLibraryChoice choice,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tmdbId);
        ArgumentNullException.ThrowIfNull(choice);
        cancellationToken.ThrowIfCancellationRequested();
        var snapshot = await ResolveSnapshotAsync(tmdbId, cancellationToken);
        var recordedAtUtc = timeProvider.GetUtcNow();

        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO outside_library_choices AS record
                (tmdb_id, choice, title, release_year, poster_path, recorded_at_utc)
            VALUES
                ({tmdbId}, {choice.StoredValue}, {snapshot.Title}, {snapshot.ReleaseYear}, {snapshot.PosterPath},
                 {recordedAtUtc})
            ON CONFLICT (tmdb_id) DO UPDATE
            SET choice = EXCLUDED.choice,
                title = EXCLUDED.title,
                release_year = EXCLUDED.release_year,
                poster_path = EXCLUDED.poster_path,
                recorded_at_utc = EXCLUDED.recorded_at_utc
            WHERE record.choice <> EXCLUDED.choice
            """,
            cancellationToken);

        var readBack = await ReadAsync(tmdbId, cancellationToken);
        return readBack ?? new OutsideLibraryChoiceRecord
        {
            TmdbId = tmdbId,
            Choice = choice,
            Title = snapshot.Title,
            ReleaseYear = snapshot.ReleaseYear,
            PosterPath = snapshot.PosterPath,
            RecordedAtUtc = recordedAtUtc,
        };
    }

    public Task RemoveAsync(int tmdbId, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tmdbId);
        return db.Database.ExecuteSqlInterpolatedAsync(
            $"DELETE FROM outside_library_choices WHERE tmdb_id = {tmdbId}",
            cancellationToken);
    }

    private async Task<LocalSnapshot> ResolveSnapshotAsync(int tmdbId, CancellationToken cancellationToken)
    {
        var contribution = await (from recommendation in db.Set<MovieRecommendationRecord>().AsNoTracking()
                                  where recommendation.RecommendedTmdbId == tmdbId
                                  select new LocalSnapshot(
                                      recommendation.Title,
                                      recommendation.ReleaseYear,
                                      recommendation.PosterPath))
            .FirstOrDefaultAsync(cancellationToken);

        return contribution ?? new LocalSnapshot(null, null, null);
    }

    private sealed record LocalSnapshot(string? Title, int? ReleaseYear, string? PosterPath);
}
