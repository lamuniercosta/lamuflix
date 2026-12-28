using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Library;
using LamuFlix.Core.Options;
using LamuFlix.Core.Ports;
using LamuFlix.Infrastructure.Persistence;
using LamuFlix.Infrastructure.Persistence.Records;
using LamuFlix.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Shouldly;
using Xunit;

namespace LamuFlix.IntegrationTests;

[Collection(nameof(PostgresCollection))]
public sealed class EfMovieCatalogFacetsTests(PostgresFixture fixture) : IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await fixture.ResetAsync(TestContext.Current.CancellationToken);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task GetGenresAsync_StoredGenres_ReturnsAllRowsSortedNameThenId()
    {
        // arrange
        await using var context = fixture.CreateMigratedContext();
        var zoe = new GenreRecord { Name = "Zoe" };
        var drama = new GenreRecord { Name = "Drama" };
        var dramaAgain = new GenreRecord { Name = "Drama" };
        context.Genres.AddRange(zoe, drama, dramaAgain);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var catalog = new EfMovieCatalog(context);

        // act
        var facets = await catalog.GetGenresAsync(TestContext.Current.CancellationToken);

        // assert
        facets.Select(facet => facet.Name).ShouldBe(["Drama", "Drama", "Zoe"]);
        facets.Select(facet => facet.Id).ShouldBe([drama.Id, dramaAgain.Id, zoe.Id]);
        facets.Select(facet => facet.MovieCount).ShouldBe([0, 0, 0]);
        facets.Select(facet => facet.Id).Distinct().Count().ShouldBe(facets.Count);
    }

    [Fact]
    public async Task GetGenresAsync_EmptyTable_ReturnsEmpty()
    {
        // arrange
        await using var context = fixture.CreateMigratedContext();
        var catalog = new EfMovieCatalog(context);

        // act
        var facets = await catalog.GetGenresAsync(TestContext.Current.CancellationToken);

        // assert
        facets.ShouldBeEmpty();
    }

    [Fact]
    public async Task GetGenresAsync_SharedMovie_CountsOncePerGenre()
    {
        // arrange
        await using var context = fixture.CreateMigratedContext();
        var drama = new GenreRecord { Name = "Drama" };
        var comedy = new GenreRecord { Name = "Comedy" };
        context.Genres.AddRange(drama, comedy);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var movie = new MovieRecord
        {
            Title = "Shared",
            LibraryPath = new LibraryPath("C:/library/shared.mkv"),
            Format = new MediaFormat("mkv"),
            Status = EnrichmentStatus.Pending
        };
        movie.Genres.Add(drama);
        movie.Genres.Add(comedy);
        context.Movies.Add(movie);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var catalog = new EfMovieCatalog(context);

        // act
        var facets = await catalog.GetGenresAsync(TestContext.Current.CancellationToken);

        // assert
        facets.ShouldContain(f => f.Name == "Drama" && f.MovieCount == 1);
        facets.ShouldContain(f => f.Name == "Comedy" && f.MovieCount == 1);
    }

    [Fact]
    public async Task GetGenresAsync_DistinctTotals_ReturnsPerGenreCounts()
    {
        // arrange
        await using var context = fixture.CreateMigratedContext();
        var drama = new GenreRecord { Name = "Drama" };
        var comedy = new GenreRecord { Name = "Comedy" };
        var unused = new GenreRecord { Name = "Unused" };
        context.Genres.AddRange(drama, comedy, unused);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var first = new MovieRecord
        {
            Title = "One",
            LibraryPath = new LibraryPath("C:/library/one.mkv"),
            Format = new MediaFormat("mkv"),
            Status = EnrichmentStatus.Pending
        };
        first.Genres.Add(drama);
        first.Genres.Add(comedy);
        var second = new MovieRecord
        {
            Title = "Two",
            LibraryPath = new LibraryPath("C:/library/two.mkv"),
            Format = new MediaFormat("mkv"),
            Status = EnrichmentStatus.Pending
        };
        second.Genres.Add(drama);
        context.Movies.AddRange(first, second);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var catalog = new EfMovieCatalog(context);

        // act
        var facets = await catalog.GetGenresAsync(TestContext.Current.CancellationToken);

        // assert
        facets.Single(f => f.Name == "Drama").MovieCount.ShouldBe(2);
        facets.Single(f => f.Name == "Comedy").MovieCount.ShouldBe(1);
        facets.Single(f => f.Name == "Unused").MovieCount.ShouldBe(0);
    }

    [Fact]
    public async Task GetGenresAsync_GenresPersistedThroughRepository_ReturnsNewlyStoredGenres()
    {
        // arrange
        await using var context = fixture.CreateMigratedContext();
        var repository = new EfMovieRepository(
            context,
            TimeProvider.System,
            Options.Create(new EnrichmentOptions { ClaimLease = TimeSpan.FromMinutes(5) }),
            new RecordingEnrichmentStatusNotifier(),
            NullLogger<EfMovieRepository>.Instance);
        var id = await repository.NextIdentityAsync(TestContext.Current.CancellationToken);
        var movie = Movie.Create(id, "Facet persisted", new LibraryPath("C:/library/facet-persisted.mkv"), new MediaFormat("mkv"));
        await repository.AddAsync(movie, TestContext.Current.CancellationToken);
        await repository.SaveChangesAsync(TestContext.Current.CancellationToken);
        movie.MarkEnriched(
            new MovieMetadata("Facet persisted", "Synopsis", genres: ["Drama", "Comedy"]),
            TimeProvider.System.GetUtcNow());
        await repository.SaveChangesAsync(TestContext.Current.CancellationToken);

        var connectionString = fixture.ConnectionString;
        connectionString.ShouldNotBeNullOrWhiteSpace();
        await using var readContext = LamuFlixDbContextFactory.OpenContext(connectionString);
        var catalog = new EfMovieCatalog(readContext);

        // act
        var facets = await catalog.GetGenresAsync(TestContext.Current.CancellationToken);

        // assert
        facets.ShouldContain(facet => facet.Name == "Drama" && facet.MovieCount == 1);
        facets.ShouldContain(facet => facet.Name == "Comedy" && facet.MovieCount == 1);
    }

    [Fact]
    public async Task GetGenreCountsAsync_NoMoviesOrGenres_ReturnsZeroTotalAndEmptyMap()
    {
        // arrange
        await using var context = fixture.CreateMigratedContext();
        var catalog = new EfMovieCatalog(context);

        // act
        var counts = await catalog.GetGenreCountsAsync(TestContext.Current.CancellationToken);

        // assert
        counts.TotalMovies.ShouldBe(0);
        counts.MoviesWithGenre.ShouldBeEmpty();
    }

    [Fact]
    public async Task GetGenreCountsAsync_PersistedGenresWithoutMovies_ReturnsZeroCountForEveryGenre()
    {
        // arrange
        await using var context = fixture.CreateMigratedContext();
        var drama = new GenreRecord { Name = "Drama" };
        var comedy = new GenreRecord { Name = "Comedy" };
        context.Genres.AddRange(drama, comedy);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var catalog = new EfMovieCatalog(context);

        // act
        var counts = await catalog.GetGenreCountsAsync(TestContext.Current.CancellationToken);

        // assert
        counts.TotalMovies.ShouldBe(0);
        counts.MoviesWithGenre.Count.ShouldBe(2);
        counts.MoviesWithGenre[drama.Name].ShouldBe(0);
        counts.MoviesWithGenre[comedy.Name].ShouldBe(0);
        counts.MoviesWithGenre["drama"].ShouldBe(0);
        counts.MoviesWithGenre["COMEDY"].ShouldBe(0);
    }

    [Fact]
    public async Task GetGenreCountsAsync_MoviesWithoutGenres_IncludesThemInTotal()
    {
        // arrange
        await using var context = fixture.CreateMigratedContext();
        var drama = new GenreRecord { Name = "Drama" };
        context.Genres.Add(drama);
        context.Movies.AddRange(
            MovieCatalogSeed.Create("No genre one", "counts-no-genre-1"),
            MovieCatalogSeed.Create("No genre two", "counts-no-genre-2"));
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var catalog = new EfMovieCatalog(context);

        // act
        var counts = await catalog.GetGenreCountsAsync(TestContext.Current.CancellationToken);

        // assert
        counts.TotalMovies.ShouldBe(2);
        counts.MoviesWithGenre[drama.Name].ShouldBe(0);
    }

    [Fact]
    public async Task GetGenreCountsAsync_SharedAndMultipleMemberships_CountsDistinctMoviesWithoutJoinMultiplication()
    {
        // arrange
        await using var context = fixture.CreateMigratedContext();
        var drama = new GenreRecord { Name = "Drama" };
        var comedy = new GenreRecord { Name = "Comedy" };
        var unused = new GenreRecord { Name = "Unused" };
        context.Genres.AddRange(drama, comedy, unused);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var shared = MovieCatalogSeed.Create("Shared", "counts-shared");
        shared.Genres.Add(drama);
        shared.Genres.Add(comedy);
        var dramaOnly = MovieCatalogSeed.Create("Drama only", "counts-drama-only");
        dramaOnly.Genres.Add(drama);
        context.Movies.AddRange(
            shared,
            dramaOnly,
            MovieCatalogSeed.Create("No genre one", "counts-no-genre-1"),
            MovieCatalogSeed.Create("No genre two", "counts-no-genre-2"));
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var catalog = new EfMovieCatalog(context);

        // act
        var counts = await catalog.GetGenreCountsAsync(TestContext.Current.CancellationToken);

        // assert
        counts.TotalMovies.ShouldBe(4);
        counts.MoviesWithGenre[drama.Name].ShouldBe(2);
        counts.MoviesWithGenre[comedy.Name].ShouldBe(1);
        counts.MoviesWithGenre[unused.Name].ShouldBe(0);
        counts.MoviesWithGenre["DRAMA"].ShouldBe(2);
        counts.MoviesWithGenre.Values.Sum().ShouldNotBe(counts.TotalMovies);
    }

    [Fact]
    public async Task GetGenreCountsAsync_SeededLibrary_ExecutesOneGroupedSqlCommand()
    {
        // arrange
        await using var seed = fixture.CreateMigratedContext();
        var drama = new GenreRecord { Name = "Drama" };
        var comedy = new GenreRecord { Name = "Comedy" };
        seed.Genres.AddRange(drama, comedy);
        var shared = MovieCatalogSeed.Create("Shared", "counts-single-command");
        shared.Genres.Add(drama);
        shared.Genres.Add(comedy);
        seed.Movies.AddRange(shared, MovieCatalogSeed.Create("No genre", "counts-single-command-no-genre"));
        await seed.SaveChangesAsync(TestContext.Current.CancellationToken);

        var connectionString = fixture.ConnectionString;
        connectionString.ShouldNotBeNullOrWhiteSpace();
        var interceptor = new CommandCaptureInterceptor();
        var options = new DbContextOptionsBuilder<LamuFlixDbContext>()
            .UseNpgsql(connectionString, o => o.UseVector())
            .AddInterceptors(interceptor)
            .Options;
        await using var context = new LamuFlixDbContext(options);
        interceptor.Commands.Clear();
        var catalog = new EfMovieCatalog(context);

        // act
        var counts = await catalog.GetGenreCountsAsync(TestContext.Current.CancellationToken);

        // assert
        interceptor.Commands.Count.ShouldBe(1);
        interceptor.Commands[0].ShouldContain("COUNT");
        interceptor.Commands[0].ShouldContain("GROUP BY");
        counts.TotalMovies.ShouldBe(2);
        counts.MoviesWithGenre[drama.Name].ShouldBe(1);
        counts.MoviesWithGenre[comedy.Name].ShouldBe(1);
    }

    [Fact]
    public async Task GetPeopleAsync_StoredActors_ReturnsActorRowsSortedNameThenId()
    {
        // arrange
        await using var context = fixture.CreateMigratedContext();
        var zoe = new ActorRecord { Name = "Zoe" };
        var ada = new ActorRecord { Name = "Ada" };
        var adaAgain = new ActorRecord { Name = "Ada" };
        var director = new DirectorRecord { Name = "Ann" };
        context.Actors.AddRange(zoe, ada, adaAgain);
        context.Directors.Add(director);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var catalog = new EfMovieCatalog(context);

        // act
        var facets = await catalog.GetPeopleAsync(TestContext.Current.CancellationToken);

        // assert
        facets.Select(facet => facet.Name).ShouldBe(["Ada", "Ada", "Zoe"]);
        facets.Select(facet => facet.Id).ShouldBe([ada.Id, adaAgain.Id, zoe.Id]);
        facets.Select(facet => facet.Id).Distinct().Count().ShouldBe(facets.Count);
    }

    [Fact]
    public async Task GetPeopleAsync_EmptyTable_ReturnsEmpty()
    {
        // arrange
        await using var context = fixture.CreateMigratedContext();
        var catalog = new EfMovieCatalog(context);

        // act
        var facets = await catalog.GetPeopleAsync(TestContext.Current.CancellationToken);

        // assert
        facets.ShouldBeEmpty();
    }

    [Fact]
    public async Task LookupPeopleAsync_Search_MatchesCaseAndAccentsAndOrdersByNameThenId()
    {
        // arrange
        await using var context = fixture.CreateMigratedContext();
        var lead = new ActorRecord { Name = "Timothée Chalamet" };
        var leadAgain = new ActorRecord { Name = "Timothée Chalamet" };
        var zoe = new ActorRecord { Name = "Zoe Saldaña" };
        context.Actors.AddRange(lead, leadAgain, zoe);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var catalog = new EfMovieCatalog(context);

        // act
        var accented = await catalog.LookupPeopleAsync(
            new PersonLookup.Search("timothée", 8),
            TestContext.Current.CancellationToken);
        var asciiCase = await catalog.LookupPeopleAsync(
            new PersonLookup.Search("ZOE", 8),
            TestContext.Current.CancellationToken);

        // assert
        accented.Select(facet => facet.Id).ShouldBe([lead.Id, leadAgain.Id]);
        accented.Select(facet => facet.Name).ShouldBe(["Timothée Chalamet", "Timothée Chalamet"]);
        asciiCase.Select(facet => facet.Id).ShouldBe([zoe.Id]);
    }

    [Fact]
    public async Task LookupPeopleAsync_Search_TreatsLikeWildcardsAndBackslashLiterally()
    {
        // arrange
        await using var context = fixture.CreateMigratedContext();
        var percent = new ActorRecord { Name = "100% Real" };
        var percentDecoy = new ActorRecord { Name = "100X Real" };
        var underscore = new ActorRecord { Name = "A_B" };
        var underscoreDecoy = new ActorRecord { Name = "AXB" };
        var backslash = new ActorRecord { Name = "Back\\Slash" };
        var backslashDecoy = new ActorRecord { Name = "BackXSlash" };
        context.Actors.AddRange(percent, percentDecoy, underscore, underscoreDecoy, backslash, backslashDecoy);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var catalog = new EfMovieCatalog(context);

        // act
        var percentMatch = await catalog.LookupPeopleAsync(
            new PersonLookup.Search("100%", 8),
            TestContext.Current.CancellationToken);
        var underscoreMatch = await catalog.LookupPeopleAsync(
            new PersonLookup.Search("_", 8),
            TestContext.Current.CancellationToken);
        var backslashMatch = await catalog.LookupPeopleAsync(
            new PersonLookup.Search("\\", 8),
            TestContext.Current.CancellationToken);

        // assert
        percentMatch.Select(facet => facet.Id).ShouldBe([percent.Id]);
        underscoreMatch.Select(facet => facet.Id).ShouldBe([underscore.Id]);
        backslashMatch.Select(facet => facet.Id).ShouldBe([backslash.Id]);
    }

    [Fact]
    public async Task LookupPeopleAsync_Search_AppliesLimitAfterNameThenIdOrdering()
    {
        // arrange
        await using var context = fixture.CreateMigratedContext();
        var ada = new ActorRecord { Name = "Ada" };
        var adaAgain = new ActorRecord { Name = "Ada" };
        var alan = new ActorRecord { Name = "Alan" };
        context.Actors.AddRange(ada, adaAgain, alan);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var catalog = new EfMovieCatalog(context);

        // act
        var limited = await catalog.LookupPeopleAsync(
            new PersonLookup.Search("a", 2),
            TestContext.Current.CancellationToken);
        var all = await catalog.LookupPeopleAsync(
            new PersonLookup.Search("a", 8),
            TestContext.Current.CancellationToken);

        // assert
        limited.Select(facet => facet.Id).ShouldBe([ada.Id, adaAgain.Id]);
        all.Select(facet => facet.Name).ShouldBe(["Ada", "Ada", "Alan"]);
    }

    [Fact]
    public async Task LookupPeopleAsync_ByIds_LeavesUnknownIdsOutAndOrdersByNameThenId()
    {
        // arrange
        await using var context = fixture.CreateMigratedContext();
        var zoe = new ActorRecord { Name = "Zoe" };
        var ada = new ActorRecord { Name = "Ada" };
        var adaAgain = new ActorRecord { Name = "Ada" };
        context.Actors.AddRange(zoe, ada, adaAgain);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var catalog = new EfMovieCatalog(context);

        // act
        var facets = await catalog.LookupPeopleAsync(
            new PersonLookup.ByIds([zoe.Id, 999999, adaAgain.Id, ada.Id]),
            TestContext.Current.CancellationToken);

        // assert
        facets.Select(facet => facet.Name).ShouldBe(["Ada", "Ada", "Zoe"]);
        facets.Select(facet => facet.Id).ShouldBe([ada.Id, adaAgain.Id, zoe.Id]);
    }

    [Fact]
    public async Task LookupPeopleAsync_MovieCast_MatchesNormalizedNamesAndIncludesFullCast()
    {
        // arrange
        await using var context = fixture.CreateMigratedContext();
        var lead = new ActorRecord { Name = "Timothée Chalamet" };
        var duplicate = new ActorRecord { Name = "Timothée Chalamet" };
        var padded = new ActorRecord { Name = "  timothée chalamet  " };
        var decomposed = new ActorRecord { Name = "Timothe\u0301e Chalamet" };
        var fullCastOnly = new ActorRecord { Name = "Full Cast Only" };
        var unrelated = new ActorRecord { Name = "Zoe" };
        context.Actors.AddRange(lead, duplicate, padded, decomposed, fullCastOnly, unrelated);
        var movie = MovieCatalogSeed.Create("Dune", "people-movie-cast");
        movie.Actors.Add(lead);
        movie.FullCast.Add(fullCastOnly);
        context.Movies.Add(movie);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var catalog = new EfMovieCatalog(context);

        // act
        var facets = await catalog.LookupPeopleAsync(
            new PersonLookup.MovieCast(movie.Id.ShouldNotBeNull().Value),
            TestContext.Current.CancellationToken);

        // assert
        facets.Select(facet => facet.Id).ShouldBe(
            [lead.Id, duplicate.Id, padded.Id, decomposed.Id, fullCastOnly.Id],
            ignoreOrder: true);
        facets.ShouldNotContain(facet => facet.Id == unrelated.Id);
    }

    [Fact]
    public async Task LookupPeopleAsync_MovieCast_IncludesNameOnlyInTmdbCastOrder()
    {
        // arrange
        await using var context = fixture.CreateMigratedContext();
        var orderOnly = new ActorRecord { Name = "Order Only" };
        var baseActor = new ActorRecord { Name = "Base Actor" };
        context.Actors.AddRange(orderOnly, baseActor);
        var movie = MovieCatalogSeed.Create("Dune", "people-movie-cast-order");
        movie.TmdbCastOrder = ["  order only  "];
        movie.Actors.Add(baseActor);
        context.Movies.Add(movie);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var catalog = new EfMovieCatalog(context);

        // act
        var facets = await catalog.LookupPeopleAsync(
            new PersonLookup.MovieCast(movie.Id.ShouldNotBeNull().Value),
            TestContext.Current.CancellationToken);

        // assert
        facets.Select(facet => facet.Id).ShouldBe([orderOnly.Id, baseActor.Id], ignoreOrder: true);
    }

    [Fact]
    public async Task LookupPeopleAsync_MovieCast_IncludesNameOnlyInMovieTmdbCastWhenCastOrderNull()
    {
        // arrange
        await using var context = fixture.CreateMigratedContext();
        var fullCastOnly = new ActorRecord { Name = "Full Cast Only" };
        var unrelated = new ActorRecord { Name = "Zoe" };
        context.Actors.AddRange(fullCastOnly, unrelated);
        var movie = MovieCatalogSeed.Create("Dune", "people-movie-cast-full");
        movie.TmdbCastOrder = null;
        movie.FullCast.Add(fullCastOnly);
        context.Movies.Add(movie);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var catalog = new EfMovieCatalog(context);

        // act
        var facets = await catalog.LookupPeopleAsync(
            new PersonLookup.MovieCast(movie.Id.ShouldNotBeNull().Value),
            TestContext.Current.CancellationToken);

        // assert
        facets.Select(facet => facet.Id).ShouldBe([fullCastOnly.Id]);
    }

    [Fact]
    public async Task LookupPeopleAsync_MovieCast_UnknownMovie_ReturnsEmpty()
    {
        // arrange
        await using var context = fixture.CreateMigratedContext();
        context.Actors.Add(new ActorRecord { Name = "Ada" });
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var catalog = new EfMovieCatalog(context);

        // act
        var facets = await catalog.LookupPeopleAsync(
            new PersonLookup.MovieCast(999999),
            TestContext.Current.CancellationToken);

        // assert
        facets.ShouldBeEmpty();
    }

    [Fact]
    public async Task LookupPeopleAsync_MovieCast_CastOrderNameVariants_MatchAllStoredVariants()
    {
        // arrange
        await using var context = fixture.CreateMigratedContext();
        var composed = new ActorRecord { Name = "Timothée Chalamet" };
        var upperPadded = new ActorRecord { Name = "  TIMOTHÉE CHALAMET  " };
        var decomposed = new ActorRecord { Name = "Timothe\u0301e Chalamet" };
        var unrelated = new ActorRecord { Name = "Zoe Saldaña" };
        context.Actors.AddRange(composed, upperPadded, decomposed, unrelated);
        var movie = MovieCatalogSeed.Create("Dune", "people-movie-cast-variants");
        movie.TmdbCastOrder = ["  timothe\u0301e chalamet "];
        context.Movies.Add(movie);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var catalog = new EfMovieCatalog(context);

        // act
        var facets = await catalog.LookupPeopleAsync(
            new PersonLookup.MovieCast(movie.Id.ShouldNotBeNull().Value),
            TestContext.Current.CancellationToken);

        // assert
        facets.Select(facet => facet.Id).ShouldBe(
            [composed.Id, upperPadded.Id, decomposed.Id],
            ignoreOrder: true);
        facets.ShouldNotContain(facet => facet.Id == unrelated.Id);
    }

    [Fact]
    public async Task LookupPeopleAsync_MovieCast_ExplainWithSeqScanOff_UsesNormalizedNameIndex()
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var seed = fixture.CreateMigratedContext();
        var lead = new ActorRecord { Name = "Plan Target" };
        var movie = MovieCatalogSeed.Create("Plan", "people-cast-plan");
        movie.Actors.Add(lead);
        seed.Movies.Add(movie);
        await seed.SaveChangesAsync(cancellationToken);
        await seed.Database.ExecuteSqlRawAsync(
            "INSERT INTO actors (name) SELECT 'Bulk actor ' || g FROM generate_series(1, 2000) AS g",
            cancellationToken);
        await seed.Database.ExecuteSqlRawAsync("ANALYZE actors", cancellationToken);
        var connectionString = fixture.ConnectionString;
        connectionString.ShouldNotBeNullOrWhiteSpace();
        var definition = await seed.Database.SqlQueryRaw<string>(
                "SELECT indexdef AS \"Value\" FROM pg_indexes WHERE schemaname = 'public' AND indexname = 'IX_actors_normalized_name'")
            .SingleAsync(cancellationToken);
        var immutableCount = await seed.Database.SqlQueryRaw<string>(
                """
                SELECT count(*)::text AS "Value" FROM pg_proc
                WHERE provolatile = 'i'
                AND ((proname = 'lower' AND oidvectortypes(proargtypes) = 'text')
                    OR (proname = 'btrim' AND oidvectortypes(proargtypes) = 'text')
                    OR (proname = 'normalize' AND oidvectortypes(proargtypes) = 'text, text'))
                """)
            .SingleAsync(cancellationToken);

        // act
        var (facets, plan) = await CaptureMovieCastPlanAsync(
            connectionString,
            movie.Id.ShouldNotBeNull().Value,
            disableSeqScan: true,
            cancellationToken);

        // assert
        facets.Select(facet => facet.Id).ShouldContain(lead.Id);
        definition.ShouldContain("USING hash");
        definition.ShouldContain("lower(btrim(normalize(name");
        immutableCount.ShouldBe("3");
        plan.ShouldContain("IX_actors_normalized_name");
        plan.ShouldNotContain("Seq Scan on actors");
    }

    [Fact]
    public async Task LookupPeopleAsync_MovieCast_AfterMigratingAFilledLibrary_UsesNormalizedNameIndex()
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var context = await fixture.CreateEmptyDatabaseContextAsync(cancellationToken);
        var migrator = context.Database.GetService<IMigrator>();
        await migrator.MigrateAsync("20261211191335_AddTmdbCastOrder", cancellationToken);
        await context.Database.ExecuteSqlRawAsync(
            "INSERT INTO actors (name) SELECT 'Actor ' || g FROM generate_series(1, 24000) AS g",
            cancellationToken);
        await context.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO movies (title, library_path, format, is_in_watchlist, status, enrichment_attempts, added_at, tmdb_cast_order)
            VALUES ('Filled library', 'C:/library/filled-library.mkv', 'mkv', false, 0, 0, now(),
                ARRAY(SELECT 'Actor ' || g FROM generate_series(1, 30) AS g))
            """,
            cancellationToken);
        var movieId = await context.Database.SqlQueryRaw<int>(
                "SELECT id AS \"Value\" FROM movies WHERE title = 'Filled library'")
            .SingleAsync(cancellationToken);
        await migrator.MigrateAsync(null, cancellationToken);

        // act
        var (facets, plan) = await CaptureMovieCastPlanAsync(
            fixture.FullConnectionString(context),
            movieId,
            disableSeqScan: false,
            cancellationToken);

        // assert
        facets.Count.ShouldBe(30);
        plan.ShouldContain("IX_actors_normalized_name");
    }

    [Fact]
    public async Task LookupPeopleAsync_MovieCast_LongRandomName_SavesAndMatches()
    {
        // arrange
        var random = new Random(20261227);
        var characters = new char[20000];
        for (var i = 0; i < characters.Length; i++)
        {
            characters[i] = (char)('a' + random.Next(26));
        }

        var longName = new string(characters);
        await using var context = fixture.CreateMigratedContext();
        var actor = new ActorRecord { Name = longName };
        context.Actors.Add(actor);
        var movie = MovieCatalogSeed.Create("Long cast", "people-movie-cast-long-name");
        movie.Actors.Add(actor);
        context.Movies.Add(movie);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var catalog = new EfMovieCatalog(context);

        // act
        var facets = await catalog.LookupPeopleAsync(
            new PersonLookup.MovieCast(movie.Id.ShouldNotBeNull().Value),
            TestContext.Current.CancellationToken);

        // assert
        facets.Select(facet => facet.Id).ShouldBe([actor.Id]);
        facets[0].Name.Length.ShouldBe(20000);
    }

    [Fact]
    public async Task LookupPeopleAsync_EachSelector_ExecutesOneSqlCommand()
    {
        // arrange
        await using var seed = fixture.CreateMigratedContext();
        var actor = new ActorRecord { Name = "Ada" };
        var movie = MovieCatalogSeed.Create("One", "people-single-command");
        movie.Actors.Add(actor);
        seed.Movies.Add(movie);
        await seed.SaveChangesAsync(TestContext.Current.CancellationToken);
        var connectionString = fixture.ConnectionString;
        connectionString.ShouldNotBeNullOrWhiteSpace();
        var interceptor = new CommandCaptureInterceptor();
        var options = new DbContextOptionsBuilder<LamuFlixDbContext>()
            .UseNpgsql(connectionString, optionsBuilder => optionsBuilder.UseVector())
            .AddInterceptors(interceptor)
            .Options;
        await using var context = new LamuFlixDbContext(options);
        var catalog = new EfMovieCatalog(context);

        // act
        interceptor.Commands.Clear();
        _ = await catalog.LookupPeopleAsync(
            new PersonLookup.Search("Ada", 8),
            TestContext.Current.CancellationToken);
        var searchCommands = interceptor.Commands.Count;
        interceptor.Commands.Clear();
        _ = await catalog.LookupPeopleAsync(
            new PersonLookup.ByIds([actor.Id]),
            TestContext.Current.CancellationToken);
        var idsCommands = interceptor.Commands.Count;
        interceptor.Commands.Clear();
        _ = await catalog.LookupPeopleAsync(
            new PersonLookup.MovieCast(movie.Id.ShouldNotBeNull().Value),
            TestContext.Current.CancellationToken);
        var movieCommands = interceptor.Commands.Count;

        // assert
        searchCommands.ShouldBe(1);
        idsCommands.ShouldBe(1);
        movieCommands.ShouldBe(1);
    }

    [Fact]
    public async Task GetFolderCollectionsAsync_CollectionFolders_ReturnsCountsOrderedByName()
    {
        // arrange
        await using var context = fixture.CreateMigratedContext();
        context.Movies.AddRange(
            MovieCatalogSeed.Create("Casino Royale", "007 James Bond Collection/Casino Royale (2006)"),
            MovieCatalogSeed.Create("Quantum of Solace", "007 James Bond Collection/Quantum of Solace (2008)"),
            MovieCatalogSeed.Create("Dune", "Dune Collection/Dune (2021)"),
            MovieCatalogSeed.Create("The Matrix", "matrix collection/The Matrix (1999)"),
            MovieCatalogSeed.Create("Loose in collection folder", "007 James Bond Collection"),
            MovieCatalogSeed.Create("Other folder movie", "Other Folder/Inside Movie (2021)"),
            MovieCatalogSeed.Create("Standalone", "Standalone (2020)"));
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var catalog = new EfMovieCatalog(context);

        // act
        var facets = await catalog.GetFolderCollectionsAsync(TestContext.Current.CancellationToken);

        // assert
        facets.ShouldBe(
        [
            new FolderCollectionFacet("007 James Bond Collection", 2),
            new FolderCollectionFacet("Dune Collection", 1),
            new FolderCollectionFacet("matrix collection", 1),
        ]);
    }

    [Fact]
    public async Task GetFolderCollectionsAsync_EmptyTable_ReturnsEmpty()
    {
        // arrange
        await using var context = fixture.CreateMigratedContext();
        var catalog = new EfMovieCatalog(context);

        // act
        var facets = await catalog.GetFolderCollectionsAsync(TestContext.Current.CancellationToken);

        // assert
        facets.ShouldBeEmpty();
    }

    [Fact]
    public async Task GetFolderCollectionsAsync_FolderLeftWithoutMovies_IsOmittedAfterPathChange()
    {
        // arrange
        await using var context = fixture.CreateMigratedContext();
        var moved = MovieCatalogSeed.Create("Moved", "Dune Collection/Dune (2021)");
        context.Movies.Add(moved);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        moved.LibraryPath = new LibraryPath("Dune (2021).mkv");
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var catalog = new EfMovieCatalog(context);

        // act
        var facets = await catalog.GetFolderCollectionsAsync(TestContext.Current.CancellationToken);

        // assert
        facets.ShouldBeEmpty();
    }

    [Fact]
    public async Task GetDirectorsAsync_DirectorWithoutMovies_IsExcluded()
    {
        // arrange
        await using var context = fixture.CreateMigratedContext();
        var linked = new DirectorRecord { Name = "Linked" };
        var orphan = new DirectorRecord { Name = "Orphan" };
        context.Directors.AddRange(linked, orphan);
        var movie = MovieCatalogSeed.Create("Directed", "directors-orphan");
        movie.Directors.Add(linked);
        context.Movies.Add(movie);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var catalog = new EfMovieCatalog(context);

        // act
        var facets = await catalog.GetDirectorsAsync(TestContext.Current.CancellationToken);

        // assert
        facets.Select(facet => facet.Name).ShouldBe(["Linked"]);
        facets.ShouldNotContain(facet => facet.Id == orphan.Id);
    }

    [Fact]
    public async Task GetDirectorsAsync_EmptyTable_ReturnsEmpty()
    {
        // arrange
        await using var context = fixture.CreateMigratedContext();
        var catalog = new EfMovieCatalog(context);

        // act
        var facets = await catalog.GetDirectorsAsync(TestContext.Current.CancellationToken);

        // assert
        facets.ShouldBeEmpty();
    }

    [Fact]
    public async Task GetDirectorsAsync_SharedMovie_CountsOncePerDirector()
    {
        // arrange
        await using var context = fixture.CreateMigratedContext();
        var ann = new DirectorRecord { Name = "Ann" };
        var bob = new DirectorRecord { Name = "Bob" };
        context.Directors.AddRange(ann, bob);
        var shared = MovieCatalogSeed.Create("Shared", "directors-shared");
        shared.Directors.Add(ann);
        shared.Directors.Add(bob);
        context.Movies.Add(shared);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var catalog = new EfMovieCatalog(context);

        // act
        var facets = await catalog.GetDirectorsAsync(TestContext.Current.CancellationToken);

        // assert
        facets.Single(facet => facet.Id == ann.Id).MovieCount.ShouldBe(1);
        facets.Single(facet => facet.Id == bob.Id).MovieCount.ShouldBe(1);
    }

    [Fact]
    public async Task GetDirectorsAsync_SameNameDirectors_ReturnsSeparateIdentitiesWithOwnCounts()
    {
        // arrange
        await using var context = fixture.CreateMigratedContext();
        var first = new DirectorRecord { Name = "Alex Doe" };
        var second = new DirectorRecord { Name = "Alex Doe" };
        context.Directors.AddRange(first, second);
        var firstMovie = MovieCatalogSeed.Create("First", "directors-same-name-1");
        firstMovie.Directors.Add(first);
        var secondMovie = MovieCatalogSeed.Create("Second", "directors-same-name-2");
        secondMovie.Directors.Add(second);
        var thirdMovie = MovieCatalogSeed.Create("Third", "directors-same-name-3");
        thirdMovie.Directors.Add(second);
        context.Movies.AddRange(firstMovie, secondMovie, thirdMovie);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var catalog = new EfMovieCatalog(context);

        // act
        var facets = await catalog.GetDirectorsAsync(TestContext.Current.CancellationToken);

        // assert
        facets.Count.ShouldBe(2);
        facets.Single(facet => facet.Id == first.Id).MovieCount.ShouldBe(1);
        facets.Single(facet => facet.Id == second.Id).MovieCount.ShouldBe(2);
    }

    [Fact]
    public async Task GetDirectorsAsync_StoredDirectors_ReturnsRowsSortedNameThenId()
    {
        // arrange
        await using var context = fixture.CreateMigratedContext();
        var zoe = new DirectorRecord { Name = "Zoe" };
        var ann = new DirectorRecord { Name = "Ann" };
        var annAgain = new DirectorRecord { Name = "Ann" };
        context.Directors.AddRange(zoe, ann, annAgain);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var zoeMovie = MovieCatalogSeed.Create("Zoe film", "directors-order-zoe");
        zoeMovie.Directors.Add(zoe);
        var annMovie = MovieCatalogSeed.Create("Ann film", "directors-order-ann");
        annMovie.Directors.Add(ann);
        var annAgainMovie = MovieCatalogSeed.Create("Ann again", "directors-order-ann-again");
        annAgainMovie.Directors.Add(annAgain);
        context.Movies.AddRange(zoeMovie, annMovie, annAgainMovie);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var catalog = new EfMovieCatalog(context);

        // act
        var facets = await catalog.GetDirectorsAsync(TestContext.Current.CancellationToken);

        // assert
        facets.Select(facet => facet.Name).ShouldBe(["Ann", "Ann", "Zoe"]);
        facets.Select(facet => facet.Id).ShouldBe([ann.Id, annAgain.Id, zoe.Id]);
    }

    [Fact]
    public async Task GetDirectorsAsync_WatchlistedAndPendingMovies_CountsFullLibrary()
    {
        // arrange
        await using var context = fixture.CreateMigratedContext();
        var ann = new DirectorRecord { Name = "Ann" };
        context.Directors.Add(ann);
        var watchlisted = MovieCatalogSeed.Create("Watchlisted", "directors-full-library-1");
        watchlisted.Directors.Add(ann);
        watchlisted.IsInWatchlist = true;
        var pending = MovieCatalogSeed.Create("Pending", "directors-full-library-2");
        pending.Directors.Add(ann);
        context.Movies.AddRange(watchlisted, pending);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var catalog = new EfMovieCatalog(context);

        // act
        var facets = await catalog.GetDirectorsAsync(TestContext.Current.CancellationToken);

        // assert
        facets.Single(facet => facet.Id == ann.Id).MovieCount.ShouldBe(2);
    }

    private static async Task<(IReadOnlyList<PersonFacet> Facets, string Plan)> CaptureMovieCastPlanAsync(
        string connectionString,
        int movieId,
        bool disableSeqScan,
        CancellationToken cancellationToken)
    {
        var interceptor = new CommandCaptureInterceptor();
        var options = new DbContextOptionsBuilder<LamuFlixDbContext>()
            .UseNpgsql(connectionString, optionsBuilder => optionsBuilder.UseVector())
            .AddInterceptors(interceptor)
            .Options;
        await using var context = new LamuFlixDbContext(options);
        var catalog = new EfMovieCatalog(context);
        var facets = await catalog.LookupPeopleAsync(
            new PersonLookup.MovieCast(movieId),
            cancellationToken);
        var sentSql = interceptor.Commands.Single();
        var sentParameters = interceptor.CapturedParameters.Single();
        var connection = context.Database.GetDbConnection();
        await connection.OpenAsync(cancellationToken);
        if (disableSeqScan)
        {
            await using var setCommand = connection.CreateCommand();
            setCommand.CommandText = "SET enable_seqscan = off";
            await setCommand.ExecuteNonQueryAsync(cancellationToken);
        }

        await using var explainCommand = connection.CreateCommand();
        explainCommand.CommandText = "EXPLAIN " + sentSql;
        foreach (var (name, value) in sentParameters)
        {
            var parameter = explainCommand.CreateParameter();
            parameter.ParameterName = name;
            parameter.Value = value;
            explainCommand.Parameters.Add(parameter);
        }

        var planLines = new List<string>();
        await using (var reader = await explainCommand.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                planLines.Add(reader.GetString(0));
            }
        }

        return (facets, string.Join(Environment.NewLine, planLines));
    }

    private sealed class CommandCaptureInterceptor : DbCommandInterceptor
    {
        internal List<string> Commands { get; } = [];

        internal List<List<(string Name, object? Value)>> CapturedParameters { get; } = [];

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Commands.Add(command.CommandText);
            CapturedParameters.Add(
            [
                .. command.Parameters.Cast<DbParameter>()
                    .Select(parameter => (parameter.ParameterName, parameter.Value))
            ]);
            return ValueTask.FromResult(result);
        }
    }
}
