using System;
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

[Collection(nameof(PostgresCollection))]
public sealed class PostgresFixtureTests(PostgresFixture fixture)
{
    [Fact]
    public async Task Startup_MigratedDatabase_AppliesTheKnownMigrationsAndOpensAConnection()
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var context = fixture.CreateMigratedContext();

        // act
        var applied = await context.Database.GetAppliedMigrationsAsync(cancellationToken);
        var version = await ServerVersionAsync(context, cancellationToken);
        var connected = await context.Database.CanConnectAsync(cancellationToken);
        TestContext.Current.TestOutputHelper?.WriteLine($"[postgres-server-version] {version}");
        TestContext.Current.TestOutputHelper?.WriteLine($"[postgres-container-id] {fixture.Container.Id}");

        // assert
        applied.ShouldBe(context.Database.GetMigrations());
        version.ShouldNotBeNullOrWhiteSpace();
        connected.ShouldBeTrue();
    }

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
    public async Task ResetAsync_AfterTwoResets_TheFirstInsertGetsTheSameIdentity()
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;

        // act
        var first = await FirstIdentityAsync(cancellationToken);
        var second = await FirstIdentityAsync(cancellationToken);

        // assert
        second.ShouldBe(first);
    }

    [Fact]
    public async Task ResetAsync_Afterwards_InsertsAndQueriesAgain()
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await fixture.ResetAsync(cancellationToken);

        // act
        await using var context = fixture.CreateMigratedContext();
        await MovieCatalogSeed.AddAsync(context, MovieCatalogSeed.Create("After Reset", "reset-usable"), cancellationToken);
        var titles = await context.Movies.Select(movie => movie.Title).ToArrayAsync(cancellationToken);

        // assert
        titles.ShouldBe(["After Reset"]);
    }

    [Fact]
    public async Task DisposeAsync_WithoutInitialization_Completes()
    {
        // arrange
        var neverInitialized = new PostgresFixture();

        // act
        var act = () => neverInitialized.DisposeAsync().AsTask();

        // assert
        await Should.NotThrowAsync(act);
    }

    [Fact]
    public async Task DisposeAsync_CalledTwice_Completes()
    {
        // arrange
        var neverInitialized = new PostgresFixture();
        await neverInitialized.DisposeAsync();

        // act
        var act = () => neverInitialized.DisposeAsync().AsTask();

        // assert
        await Should.NotThrowAsync(act);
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
    public async Task DisposeAsync_OneFixture_LeavesTheOtherUsableAndDisposingTwiceDoesNotThrow()
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var first = new PostgresFixture();
        var second = new PostgresFixture();
        await first.InitializeAsync();
        await second.InitializeAsync();
        try
        {
            // act
            await first.DisposeAsync();
            await using var context = second.CreateMigratedContext();
            await MovieCatalogSeed.AddAsync(
                context,
                MovieCatalogSeed.Create("Still Usable", "fixture-dispose-other"),
                cancellationToken);
            var titles = await context.Movies.Select(movie => movie.Title).ToArrayAsync(cancellationToken);

            // assert
            titles.ShouldBe(["Still Usable"]);
            await Should.NotThrowAsync(() => first.DisposeAsync().AsTask());
        }
        finally
        {
            await second.DisposeAsync();
        }
    }

    [Fact]
    public async Task NewFixture_Database_HasMigrationsAppliedAndLibraryPathKeyActivated()
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var fresh = new PostgresFixture();
        await fresh.InitializeAsync();
        try
        {
            await using var context = fresh.CreateMigratedContext();

            // act
            var applied = await context.Database.GetAppliedMigrationsAsync(cancellationToken);
            var definitions = await context.Database
                .SqlQueryRaw<string>(
                    "SELECT indexdef AS \"Value\" FROM pg_indexes WHERE schemaname = 'public' AND tablename = 'movies'")
                .ToListAsync(cancellationToken);

            // assert
            applied.ShouldBe(context.Database.GetMigrations());
            definitions.ShouldContain(definition => definition.Contains("IX_movies_library_path_key", StringComparison.Ordinal)
                && definition.Contains("UNIQUE", StringComparison.Ordinal)
                && definition.Contains("(library_path_key)", StringComparison.Ordinal));
        }
        finally
        {
            await fresh.DisposeAsync();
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

    private async Task<int> FirstIdentityAsync(CancellationToken cancellationToken)
    {
        await fixture.ResetAsync(cancellationToken);
        await using var context = fixture.CreateMigratedContext();
        var movie = await MovieCatalogSeed.AddAsync(
            context,
            MovieCatalogSeed.Create("Identity", "fixture-identity"),
            cancellationToken);
        var id = movie.Id;
        id.ShouldNotBeNull();
        return id.Value;
    }

    private static async Task<string> ServerVersionAsync(LamuFlixDbContext context, CancellationToken cancellationToken)
    {
        var connection = context.Database.GetDbConnection();
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SHOW server_version";
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? reader.GetString(0)
            : throw new InvalidOperationException("PostgreSQL reported no server version.");
    }
}