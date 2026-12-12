using System.IO;
using System.Linq;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Infrastructure.Persistence;
using LamuFlix.Infrastructure.Persistence.Records;
using LamuFlix.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Xunit;

namespace LamuFlix.IntegrationTests;

[Collection(nameof(PostgresCollection))]
public sealed class CastOrderBackfillTests(PostgresFixture fixture)
{
    [Fact]
    public async Task RunAsync_ConcurrentIdentityChange_DoesNotWriteOldCredits()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        await fixture.ResetAsync(ct);
        await using var db = fixture.CreateMigratedContext();
        db.Movies.Add(Movie("Changed", 101));
        await db.SaveChangesAsync(ct);

        // act
        var result = await TmdbCastOrderBackfill.RunAsync(db, async (_, token) =>
        {
            await using var other = fixture.CreateMigratedContext();
            await other.Movies.Where(movie => movie.TmdbId == 101)
                .ExecuteUpdateAsync(setters => setters.SetProperty(movie => movie.TmdbId, 102), token);
            return ["Old movie actor"];
        }, new StringWriter(), ct);

        // assert
        result.ShouldBe(1);
        var record = await db.Movies.AsNoTracking().SingleAsync(ct);
        record.TmdbId.ShouldBe(102);
        record.TmdbCastOrder.ShouldBeNull();
    }

    [Fact]
    public async Task RunAsync_FailureThenRetry_ResumesWithoutOverwritingCompletedMovies()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        await fixture.ResetAsync(ct);
        await using var db = fixture.CreateMigratedContext();
        db.Movies.AddRange(Movie("First", 101), Movie("Second", 102), Movie("Already ordered", 103, ["Existing"]), Movie("Unmatched", null));
        await db.SaveChangesAsync(ct);
        var calls = 0;

        // act
        var first = await TmdbCastOrderBackfill.RunAsync(db, (id, _) =>
        {
            calls++;
            return Task.FromResult<string[]?>(calls == 1 ? [$"Lead {id}"] : null);
        }, new StringWriter(), ct);
        var retry = await TmdbCastOrderBackfill.RunAsync(db, (id, _) =>
        {
            calls++;
            return Task.FromResult<string[]?>([$"Lead {id}"]);
        }, new StringWriter(), ct);

        // assert
        first.ShouldBe(1);
        retry.ShouldBe(0);
        calls.ShouldBe(3);
        var movies = await db.Movies.AsNoTracking().OrderBy(movie => movie.Title).ToListAsync(ct);
        movies.Single(movie => movie.TmdbId == 101).TmdbCastOrder.ShouldBe(["Lead 101"]);
        movies.Single(movie => movie.TmdbId == 102).TmdbCastOrder.ShouldBe(["Lead 102"]);
        movies.Single(movie => movie.TmdbId == 103).TmdbCastOrder.ShouldBe(["Existing"]);
        movies.Single(movie => movie.TmdbId == null).TmdbCastOrder.ShouldBeNull();
    }

    private static MovieRecord Movie(string title, int? tmdbId, string[]? order = null) => new()
    {
        Title = title,
        LibraryPath = new LibraryPath($"C:/library/{title}.mkv"),
        Format = new MediaFormat("mkv"),
        Status = EnrichmentStatus.Pending,
        TmdbId = tmdbId,
        TmdbCastOrder = order
    };
}
