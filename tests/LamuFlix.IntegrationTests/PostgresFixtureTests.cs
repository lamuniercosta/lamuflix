using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Infrastructure.Persistence;
using LamuFlix.Infrastructure.Persistence.Records;
using LamuFlix.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Pgvector;
using Shouldly;
using Xunit;

namespace LamuFlix.IntegrationTests;

public sealed class PostgresFixtureTests(PostgresFixture fixture) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task ResetAsync_SeededMovie_EmptiesEveryApplicationTableAndKeepsMigrationHistory()
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var movie = MovieCatalogSeed.Create("Seeded", "fixture-reset");
        movie.Actors.Add(new ActorRecord { Name = "Ada Actor" });
        movie.Directors.Add(new DirectorRecord { Name = "Dana Director" });
        movie.Genres.Add(new GenreRecord { Name = "Drama" });
        movie.Writers.Add(new WriterRecord { Name = "Wanda Writer" });
        await using (var seeding = fixture.CreateMigratedContext())
        {
            await MovieCatalogSeed.AddAsync(seeding, movie, cancellationToken);
        }

        // act
        await fixture.ResetAsync(cancellationToken);
        await using var context = fixture.CreateMigratedContext();

        // assert
        (await context.Movies.CountAsync(cancellationToken)).ShouldBe(0);
        (await context.Actors.CountAsync(cancellationToken)).ShouldBe(0);
        (await context.Directors.CountAsync(cancellationToken)).ShouldBe(0);
        (await context.Genres.CountAsync(cancellationToken)).ShouldBe(0);
        (await context.Writers.CountAsync(cancellationToken)).ShouldBe(0);
        (await context.Movies.SelectMany(item => item.Actors).CountAsync(cancellationToken)).ShouldBe(0);
        (await context.Movies.SelectMany(item => item.Directors).CountAsync(cancellationToken)).ShouldBe(0);
        (await context.Movies.SelectMany(item => item.Genres).CountAsync(cancellationToken)).ShouldBe(0);
        (await context.Movies.SelectMany(item => item.Writers).CountAsync(cancellationToken)).ShouldBe(0);
        (await context.Database.GetAppliedMigrationsAsync(cancellationToken))
            .ShouldBe(context.Database.GetMigrations());
    }

    [Fact]
    public async Task TwoFixtures_ShareOneContainerButNotDatabases_RowWrittenThroughOneIsInvisibleThroughTheOther()
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var first = new PostgresFixture();
        var second = new PostgresFixture();
        await first.InitializeAsync();
        await second.InitializeAsync();
        try
        {
            await using (var seeding = first.CreateMigratedContext())
            {
                await MovieCatalogSeed.AddAsync(
                    seeding,
                    MovieCatalogSeed.Create("Only First", "fixture-isolation"),
                    cancellationToken);
            }

            // act
            await using var secondContext = second.CreateMigratedContext();
            var visibleThroughSecond = await secondContext.Movies.CountAsync(cancellationToken);
            await using var firstContext = first.CreateMigratedContext();
            var visibleThroughFirst = await firstContext.Movies.CountAsync(cancellationToken);

            // assert
            second.Container.Id.ShouldBe(first.Container.Id);
            second.ConnectionString.ShouldNotBe(first.ConnectionString);
            visibleThroughSecond.ShouldBe(0);
            visibleThroughFirst.ShouldBe(1);
        }
        finally
        {
            await first.DisposeAsync();
            await second.DisposeAsync();
        }
    }

    [Fact]
    public async Task SharedFactory_RoundTripsAParameterizedVectorAndMovieFeaturesOwnsTheOnlyVectorColumn()
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var context = LamuFlixDbContextFactory.OpenContext(fixture.ConnectionString);
        var sent = new Vector(new float[] { 1, 2, 3 });

        // act
        var received = await RoundTripVectorAsync(context, sent, cancellationToken);

        // assert
        received.ShouldBe(sent);
        (await ListVectorColumnsAsync(context, cancellationToken))
            .ShouldBe(["movie_features.vector"]);
    }

    private static async Task<Vector?> RoundTripVectorAsync(
        LamuFlixDbContext context,
        Vector value,
        CancellationToken cancellationToken)
    {
        var connection = context.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open)
        {
            await connection.OpenAsync(cancellationToken);
        }

        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT @value::vector";
        var parameter = command.CreateParameter();
        parameter.ParameterName = "value";
        parameter.Value = value;
        command.Parameters.Add(parameter);
        return (Vector?)await command.ExecuteScalarAsync(cancellationToken);
    }

    private static async Task<List<string>> ListVectorColumnsAsync(
        LamuFlixDbContext context,
        CancellationToken cancellationToken)
    {
        var connection = context.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open)
        {
            await connection.OpenAsync(cancellationToken);
        }

        await using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT table_name || '.' || column_name FROM information_schema.columns WHERE table_schema = 'public' AND udt_name = 'vector' ORDER BY 1";
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var columns = new List<string>();
        while (await reader.ReadAsync(cancellationToken))
        {
            columns.Add(reader.GetString(0));
        }

        return columns;
    }
}