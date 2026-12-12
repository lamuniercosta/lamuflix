using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;

namespace LamuFlix.Infrastructure.Persistence;

public static class TmdbCastOrderBackfill
{
    public static async Task<int> RunAsync(
        LamuFlixDbContext db,
        Func<int, CancellationToken, Task<string[]?>> fetch,
        TextWriter output,
        CancellationToken ct)
    {
        var candidates = await db.Movies.AsNoTracking()
            .Where(movie => movie.TmdbId != null && movie.TmdbCastOrder == null)
            .OrderBy(movie => movie.Id)
            .Select(movie => new { movie.Id, movie.TmdbId })
            .ToListAsync(ct);
        var updated = 0;
        foreach (var candidate in candidates)
        {
            if (candidate.TmdbId is not { } tmdbId)
            {
                continue;
            }

            var cast = await fetch(tmdbId, ct);
            if (cast is null)
            {
                await output.WriteLineAsync($"cast-order-backfill: stopped movie={candidate.Id} updated={updated}");
                return 1;
            }

            var changed = await db.Movies
                .Where(movie => movie.Id == candidate.Id && movie.TmdbId == tmdbId && movie.TmdbCastOrder == null)
                .ExecuteUpdateAsync(setters => setters.SetProperty(movie => movie.TmdbCastOrder, cast), ct);
            if (changed != 1)
            {
                await output.WriteLineAsync($"cast-order-backfill: movie changed movie={candidate.Id} updated={updated}");
                return 1;
            }

            updated++;
        }

        await output.WriteLineAsync($"cast-order-backfill: completed candidates={candidates.Count} updated={updated}");
        return 0;
    }
}
