using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Infrastructure.Persistence;
using LamuFlix.Infrastructure.Persistence.Records;
using LamuFlix.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Pgvector;
using Shouldly;
using Xunit;

namespace LamuFlix.IntegrationTests;

public sealed class EfRecommendationRowsVersionSourceTests(PostgresFixture fixture)
    : IAsyncLifetime, IClassFixture<PostgresFixture>
{
    private static readonly DateTimeOffset Now = new(2026, 9, 30, 12, 0, 0, TimeSpan.Zero);

    public async ValueTask InitializeAsync() => await fixture.ResetAsync(TestContext.Current.CancellationToken);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task GetVersionAsync_NoWrite_Stable()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        await using var db = fixture.CreateMigratedContext();
        await SeedAsync(db, ct);
        var source = new EfRecommendationRowsVersionSource(db);

        // act
        var first = await source.GetVersionAsync(ct);
        var second = await source.GetVersionAsync(ct);

        // assert
        second.ShouldBe(first);
    }

    [Theory]
    [InlineData("movies", "UPDATE movies SET review = 1 WHERE id = 1")]
    [InlineData("collections", "UPDATE collections SET name = name || ' x' WHERE id = 900")]
    [InlineData("actors", "UPDATE actors SET name = name || ' x' WHERE name = 'Base Actor'")]
    [InlineData("directors", "UPDATE directors SET name = name || ' x' WHERE name = 'Base Director'")]
    [InlineData("genres", "UPDATE genres SET name = name || ' x' WHERE name = 'Drama'")]
    [InlineData("writers", "UPDATE writers SET name = name || ' x' WHERE name = 'Base Writer'")]
    [InlineData("keywords", "UPDATE keywords SET name = name || ' x' WHERE name = 'Heist'")]
    [InlineData("movie_actors", "INSERT INTO movie_actors (movie_id, actor_id) SELECT 2, id FROM actors WHERE name = 'Guest Actor'")]
    [InlineData("movie_directors", "INSERT INTO movie_directors (movie_id, director_id) SELECT 2, id FROM directors WHERE name = 'Base Director'")]
    [InlineData("movie_genres", "WITH g AS (INSERT INTO genres (name) VALUES ('Second Genre') RETURNING id) INSERT INTO movie_genres (movie_id, genre_id) SELECT 2, id FROM g")]
    [InlineData("movie_writers", "WITH w AS (INSERT INTO writers (name) VALUES ('Second Writer') RETURNING id) INSERT INTO movie_writers (movie_id, writer_id) SELECT 2, id FROM w")]
    [InlineData("movie_keywords", "WITH k AS (INSERT INTO keywords (id, name) VALUES (999001, 'Noir') RETURNING id) INSERT INTO movie_keywords (movie_id, keyword_id) SELECT 2, id FROM k")]
    [InlineData("movie_tmdb_cast", "INSERT INTO movie_tmdb_cast (movie_id, actor_id) SELECT 2, id FROM actors WHERE name = 'Base Actor'")]
    [InlineData("movie_features", "INSERT INTO movie_features (movie_id, vector, computed_at) VALUES (2, @v::vector, now())")]
    [InlineData("movie_recommendations", "INSERT INTO movie_recommendations (source_movie_id, recommended_tmdb_id, title, release_year, poster_path) VALUES (1, 999999, 'Crowd Pick', 2024, '/x.jpg')")]
    [InlineData("playback_events", "INSERT INTO playback_events (movie_id, played_at) VALUES (1, now())")]
    public async Task GetVersionAsync_WriteToAnyRowsTable_ChangesVersion(string table, string writeSql)
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        await using var db = fixture.CreateMigratedContext();
        await SeedAsync(db, ct);
        var source = new EfRecommendationRowsVersionSource(db);
        var before = await source.GetVersionAsync(ct);
        var sql = table == "movie_features"
            ? writeSql.Replace("@v", "'" + VectorLiteral() + "'")
            : writeSql;

        // act
        _ = await db.Database.ExecuteSqlRawAsync(sql, ct);
        var after = await source.GetVersionAsync(ct);

        // assert
        after.ShouldNotBe(before);
    }

    [Fact]
    public async Task GetVersionAsync_DeleteMovie_ChangesVersion()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        await using var db = fixture.CreateMigratedContext();
        await SeedAsync(db, ct);
        var source = new EfRecommendationRowsVersionSource(db);
        var before = await source.GetVersionAsync(ct);

        // act
        _ = await db.Database.ExecuteSqlRawAsync("DELETE FROM movies WHERE id = 2", ct);
        var after = await source.GetVersionAsync(ct);

        // assert
        after.ShouldNotBe(before);
    }

    private static string VectorLiteral() => "[" + string.Join(",", Enumerable.Repeat("0.1", 384)) + "]";

    private static async Task SeedAsync(LamuFlixDbContext db, CancellationToken ct)
    {
        db.Set<CollectionRecord>().Add(new CollectionRecord { Id = 900, Name = "Saga" });
        var first = Movie(1, "First");
        first.CollectionId = 900;
        first.Actors.Add(new ActorRecord { Name = "Base Actor" });
        first.Directors.Add(new DirectorRecord { Name = "Base Director" });
        first.Genres.Add(new GenreRecord { Name = "Drama" });
        first.Writers.Add(new WriterRecord { Name = "Base Writer" });
        first.Keywords.Add(new KeywordRecord { Name = "Heist" });
        first.FullCast.Add(new ActorRecord { Name = "Guest Actor" });
        var second = Movie(2, "Second");
        db.Movies.AddRange(first, second);
        db.Set<MovieFeaturesRecord>().Add(new MovieFeaturesRecord
        {
            MovieId = new MovieId(1),
            Vector = new Vector(Enumerable.Repeat(0.1f, 384).ToArray()),
            ComputedAt = Now,
        });
        db.Set<PlaybackEventRecord>().Add(new PlaybackEventRecord
        {
            MovieId = new MovieId(1),
            PlayedAt = Now,
        });
        await db.SaveChangesAsync(ct);
    }

    private static MovieRecord Movie(int id, string title) =>
        new()
        {
            Id = new MovieId(id),
            Title = title,
            LibraryPath = new LibraryPath($"C:/library/rows-version-{id}.mkv"),
            Format = new MediaFormat("mkv"),
            Status = EnrichmentStatus.Enriched,
            AddedAt = Now,
        };
}
