using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Ports;
using Microsoft.EntityFrameworkCore;

namespace LamuFlix.Infrastructure.Persistence;

public sealed class EfSubtitleDownloadStore(LamuFlixDbContext db) : ISubtitleDownloadRecordStore
{
    public async Task UpsertAsync(SubtitleDownloadProvenance download, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(download);
        cancellationToken.ThrowIfCancellationRequested();

        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO subtitle_downloads AS record
                (movie_id, relative_path, provider_id, release_name, language,
                 matches_movie_hash, match_percent, downloaded_at_utc)
            VALUES
                ({download.MovieId.Value}, {download.RelativePath}, {download.ProviderId}, {download.ReleaseName},
                 {download.Language}, {download.MatchesMovieHash}, {download.MatchPercent}, {download.DownloadedAtUtc})
            ON CONFLICT (movie_id, relative_path) DO UPDATE
            SET provider_id = EXCLUDED.provider_id,
                release_name = EXCLUDED.release_name,
                language = EXCLUDED.language,
                matches_movie_hash = EXCLUDED.matches_movie_hash,
                match_percent = EXCLUDED.match_percent,
                downloaded_at_utc = EXCLUDED.downloaded_at_utc
            """,
            cancellationToken);
    }

    public async Task<IReadOnlyList<SubtitleDownloadProvenance>> ReadByMovieAsync(
        MovieId movieId,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(movieId);

        var records = await db.SubtitleDownloads
            .AsNoTracking()
            .Where(record => record.MovieId == movieId.Value)
            .OrderBy(record => record.RelativePath)
            .ToListAsync(cancellationToken);

        return
        [
            .. records.Select(record => new SubtitleDownloadProvenance(
                new MovieId(record.MovieId),
                record.RelativePath,
                record.ProviderId,
                record.ReleaseName,
                record.Language,
                record.MatchesMovieHash,
                record.MatchPercent,
                record.DownloadedAtUtc))
        ];
    }
}
