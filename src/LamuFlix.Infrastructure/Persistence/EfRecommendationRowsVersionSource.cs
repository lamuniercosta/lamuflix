using System;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Ports;
using Microsoft.EntityFrameworkCore;

namespace LamuFlix.Infrastructure.Persistence;

public sealed class EfRecommendationRowsVersionSource(LamuFlixDbContext db) : IRecommendationRowsVersionSource
{
    private const string VersionSql =
        "SELECT ("
        + "(SELECT count(*)::text || ':' || coalesce(sum(hashtextextended(r.ctid::text || ':' || r.xmin::text, 0)), 0)::text FROM movies AS r) || '|' || "
        + "(SELECT count(*)::text || ':' || coalesce(sum(hashtextextended(r.ctid::text || ':' || r.xmin::text, 0)), 0)::text FROM collections AS r) || '|' || "
        + "(SELECT count(*)::text || ':' || coalesce(sum(hashtextextended(r.ctid::text || ':' || r.xmin::text, 0)), 0)::text FROM actors AS r) || '|' || "
        + "(SELECT count(*)::text || ':' || coalesce(sum(hashtextextended(r.ctid::text || ':' || r.xmin::text, 0)), 0)::text FROM directors AS r) || '|' || "
        + "(SELECT count(*)::text || ':' || coalesce(sum(hashtextextended(r.ctid::text || ':' || r.xmin::text, 0)), 0)::text FROM genres AS r) || '|' || "
        + "(SELECT count(*)::text || ':' || coalesce(sum(hashtextextended(r.ctid::text || ':' || r.xmin::text, 0)), 0)::text FROM writers AS r) || '|' || "
        + "(SELECT count(*)::text || ':' || coalesce(sum(hashtextextended(r.ctid::text || ':' || r.xmin::text, 0)), 0)::text FROM keywords AS r) || '|' || "
        + "(SELECT count(*)::text || ':' || coalesce(sum(hashtextextended(r.ctid::text || ':' || r.xmin::text, 0)), 0)::text FROM movie_actors AS r) || '|' || "
        + "(SELECT count(*)::text || ':' || coalesce(sum(hashtextextended(r.ctid::text || ':' || r.xmin::text, 0)), 0)::text FROM movie_directors AS r) || '|' || "
        + "(SELECT count(*)::text || ':' || coalesce(sum(hashtextextended(r.ctid::text || ':' || r.xmin::text, 0)), 0)::text FROM movie_genres AS r) || '|' || "
        + "(SELECT count(*)::text || ':' || coalesce(sum(hashtextextended(r.ctid::text || ':' || r.xmin::text, 0)), 0)::text FROM movie_writers AS r) || '|' || "
        + "(SELECT count(*)::text || ':' || coalesce(sum(hashtextextended(r.ctid::text || ':' || r.xmin::text, 0)), 0)::text FROM movie_keywords AS r) || '|' || "
        + "(SELECT count(*)::text || ':' || coalesce(sum(hashtextextended(r.ctid::text || ':' || r.xmin::text, 0)), 0)::text FROM movie_tmdb_cast AS r) || '|' || "
        + "(SELECT count(*)::text || ':' || coalesce(sum(hashtextextended(r.ctid::text || ':' || r.xmin::text, 0)), 0)::text FROM movie_features AS r) || '|' || "
        + "(SELECT count(*)::text || ':' || coalesce(sum(hashtextextended(r.ctid::text || ':' || r.xmin::text, 0)), 0)::text FROM movie_recommendations AS r) || '|' || "
        + "(SELECT count(*)::text || ':' || coalesce(sum(hashtextextended(r.ctid::text || ':' || r.xmin::text, 0)), 0)::text FROM playback_events AS r)"
        + ") AS \"Version\"";

    public async Task<string> GetVersionAsync(CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        var row = await db.Database
            .SqlQueryRaw<VersionRow>(VersionSql)
            .SingleAsync(ct);
        return row.Version;
    }

    // ReSharper disable UnusedAutoPropertyAccessor.Global // EF SqlQueryRaw materialization sets this property reflectively.
    private sealed class VersionRow
    {
        public string Version { get; set; } = string.Empty;
    }
    // ReSharper restore UnusedAutoPropertyAccessor.Global
}
