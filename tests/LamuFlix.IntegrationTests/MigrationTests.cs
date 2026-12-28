using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Infrastructure.Persistence;
using LamuFlix.Infrastructure.Persistence.Records;
using LamuFlix.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Shouldly;
using Xunit;

namespace LamuFlix.IntegrationTests;

public sealed class MigrationTests(PostgresFixture fixture) : IClassFixture<PostgresFixture>
{
    private static readonly string[] ApplicationTables =
    [
        "movies",
        "actors",
        "directors",
        "genres",
        "writers",
        "movie_actors",
        "movie_directors",
        "movie_genres",
        "movie_writers",
        "playback_events",
        "movie_features",
        "outbox_messages",
        "collections",
        "keywords",
        "movie_keywords",
        "movie_tmdb_cast",
        "omdb_daily_usage",
        "movie_recommendations",
        "outside_library_candidate_evidence",
        "subtitle_downloads",
        "outside_library_choices",
        "marked_title_recommendations"
    ];

    private const string LatestMigrationSuffix = "_AddActorNormalizedNameIndex";

    private static readonly string[] NullableMoviesColumns =
    [
        "metadata_title",
        "runtime_minutes",
        "release_year",
        "imdb_rating",
        "imdb_id",
        "rotten_tomatoes_rating",
        "meta_score",
        "plot",
        "poster_url",
        "enriched_at",
        "enrichment_failure_category",
        "last_attempt_at",
        "parsed_release_year",
        "manual_imdb_id",
        "collection_id",
        "enrichment_deferred_until",
        "trailer_key",
        "library_path_key",
        "tmdb_id",
        "tmdb_cast_order"
    ];

    private static readonly Regex SnakeCase = new(
        "^[a-z][a-z0-9]*(_[a-z0-9]+)*$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    // Legacy rows are inserted with SQL that names only the columns the older schema has, because EF's
    // INSERT for the current model also writes parsed_release_year, which does not exist before that migration.
    private static Task InsertLegacyMovieAsync(
        DbContext context,
        string title,
        string libraryPath,
        CancellationToken cancellationToken)
    {
        return context.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO movies (title, library_path, format, is_in_watchlist, status, enrichment_attempts) VALUES ({title}, {libraryPath}, 'mkv', false, {(int)EnrichmentStatus.Pending}, 0)",
            cancellationToken);
    }

    [Fact]
    public async Task MigrateAsync_AddTmdbCastOrder_PreservesExistingMoviesAndLeavesOrderUnknown()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        await using var context = await fixture.CreateEmptyDatabaseContextAsync(ct);
        var migrator = context.Database.GetService<IMigrator>();
        await migrator.MigrateAsync("20261207020403_AddMarkedTitleRecommendations", ct);
        await InsertLibraryMovieAsync(context, "Existing movie", "C:/library/existing.mkv", ct);

        // act
        await migrator.MigrateAsync(null, ct);

        // assert
        var movie = await context.Movies.AsNoTracking()
            .Select(record => new { record.Title, record.TmdbCastOrder })
            .SingleAsync(ct);
        movie.Title.ShouldBe("Existing movie");
        movie.TmdbCastOrder.ShouldBeNull();
        (await new PostgresCatalog(context).ListColumnDetailsAsync("movies", ct))
            .ShouldContain(("tmdb_cast_order", "ARRAY", true, false));
        await migrator.MigrateAsync("20261207020403_AddMarkedTitleRecommendations", ct);
        (await new PostgresCatalog(context).ListColumnsAsync("movies", ct)).ShouldNotContain("tmdb_cast_order");
        (await ReadLegacyMovieCountAsync(context, ct)).ShouldBe(1);
    }

    [Fact]
    public async Task MigrateAsync_EmptyDatabase_AppliesMigrationsEnablesVectorAndHasNoPendingModelChanges()
    {
        await using var context = await fixture.CreateEmptyDatabaseContextAsync(TestContext.Current.CancellationToken);

        await context.Database.MigrateAsync(TestContext.Current.CancellationToken);

        var cancellationToken = TestContext.Current.CancellationToken;
        var migrations = context.Database.GetMigrations().ToArray();
        migrations.Length.ShouldBe(26);
        migrations[0].ShouldEndWith("_Initial");
        migrations[1].ShouldEndWith("_AddMovieWriters");
        migrations[2].ShouldEndWith("_EnableVector");
        migrations[3].ShouldEndWith("_AddPlaybackEvents");
        migrations[4].ShouldEndWith("_AddMovieFeedbackMarks");
        migrations[5].ShouldEndWith("_AddParsedReleaseYear");
        migrations[6].ShouldEndWith("_AddManualImdbId");
        migrations[7].ShouldEndWith("_AddMovieFeatures");
        migrations[8].ShouldEndWith("_AddEnrichmentOutbox");
        migrations[9].ShouldEndWith("_AddMovieCollections");
        migrations[10].ShouldEndWith("_AddOmdbDailyUsage");
        migrations[11].ShouldEndWith("_AddTmdbRecommendationSignals");
        migrations[12].ShouldEndWith("_AddEnrichmentDeferredUntil");
        migrations[13].ShouldEndWith("_AddMovieTrailerKey");
        migrations[14].ShouldEndWith("_AddExplicitMovieReviews");
        migrations[15].ShouldEndWith("_AddLibraryPathKey");
        migrations[16].ShouldEndWith("_AddMovieAddedAt");
        migrations[17].ShouldEndWith("_AddManualImdbIdUniqueIndex");
        migrations[18].ShouldEndWith("_AddCrowdRecommendations");
        migrations[19].ShouldEndWith("_AddTmdbRecommendationMetadata");
        migrations[20].ShouldEndWith("_AddOutsideLibraryCandidateEvidence");
        migrations[21].ShouldEndWith("_AddSubtitleDownloads");
        migrations[22].ShouldEndWith("_AddOutsideLibraryChoices");
        migrations[23].ShouldEndWith("_AddMarkedTitleRecommendations");
        migrations[24].ShouldEndWith("_AddTmdbCastOrder");
        migrations[25].ShouldEndWith(LatestMigrationSuffix);
        var applied = await context.Database.GetAppliedMigrationsAsync(cancellationToken);
        applied.ShouldBe(migrations);
        context.Database.HasPendingModelChanges().ShouldBeFalse();
        (await new PostgresCatalog(context).ListPostgresExtensionsAsync(cancellationToken)).ShouldContain("vector");
    }

    [Fact]
    public async Task MigrateAsync_FromAddMovieWritersWithExistingRows_UpgradesToLatestAndKeepsRowsAndCatalog()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var context = await fixture.CreateEmptyDatabaseContextAsync(cancellationToken);
        var catalog = new PostgresCatalog(context);
        var migrator = context.Database.GetService<IMigrator>();
        await migrator.MigrateAsync("20261016195556_AddMovieWriters", cancellationToken);
        var seeded = new[]
        {
            new LegacyMovie("Upgrade Survivor", "C:/library/upgrade-survivor.mkv", "mkv", 0),
            new LegacyMovie("Upgrade Second", "C:/library/upgrade-second.mp4", "mp4", 1),
            new LegacyMovie("Upgrade Third", "C:/library/upgrade-third.avi", "avi", 2),
        };
        foreach (var movie in seeded)
        {
            await InsertLegacyMovieAsync(context, movie, cancellationToken);
        }

        var priorCount = await ReadLegacyMovieCountAsync(context, cancellationToken);
        var priorTitles = await ReadLegacyMovieTitlesAsync(context, cancellationToken);
        priorCount.ShouldBeGreaterThan(0);
        priorTitles.ShouldBe(seeded.Select(movie => movie.Title), ignoreOrder: true);

        await migrator.MigrateAsync(null, cancellationToken);

        var applied = (await context.Database.GetAppliedMigrationsAsync(cancellationToken)).ToArray();
        applied.ShouldBe(context.Database.GetMigrations());
        applied[^1].ShouldEndWith(LatestMigrationSuffix);
        var rows = await catalog.ListLegacyMoviesAsync(cancellationToken);
        rows.Count.ShouldBe(priorCount);
        foreach (var movie in seeded)
        {
            var row = rows.Single(item => item.Title == movie.Title);
            row.LibraryPath.ShouldBe(movie.LibraryPath);
            row.Format.ShouldBe(movie.Format);
            row.Status.ShouldBe(movie.Status);
        }

        (await catalog.ListMovieFeedbackByTitleAsync(cancellationToken)).ShouldBe(
            seeded.ToDictionary(movie => movie.Title, _ => (false, 0), StringComparer.Ordinal));

        await AssertFeedbackColumnsAsync(catalog, cancellationToken);
        await AssertPublicTablesAsync(catalog, cancellationToken);
        (await catalog.ListPostgresExtensionsAsync(cancellationToken)).ShouldContain("vector");
        context.Database.HasPendingModelChanges().ShouldBeFalse();
    }

    [Fact]
    public async Task MigrateAsync_AddMovieFeedbackMarksRolledBack_DropsOnlyTheTwoColumnsAndKeepsRows()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var context = await fixture.CreateEmptyDatabaseContextAsync(cancellationToken);
        var catalog = new PostgresCatalog(context);
        var migrator = context.Database.GetService<IMigrator>();
        await migrator.MigrateAsync(null, cancellationToken);
        await AssertFeedbackColumnsAsync(catalog, cancellationToken);
        var latestColumns = await catalog.ListColumnsAsync("movies", cancellationToken);
        var seeded = new[]
        {
            new MovieRecord
            {
                Title = "Down Survivor",
                LibraryPath = new LibraryPath("C:/library/down-survivor.mkv"),
                Format = new MediaFormat("mkv"),
                Status = EnrichmentStatus.Pending,
                IsWatched = true,
                Review = Review.Disliked,
                IsInWatchlist = true,
            },
            new MovieRecord
            {
                Title = "Down Second",
                LibraryPath = new LibraryPath("C:/library/down-second.mp4"),
                Format = new MediaFormat("mp4"),
                Status = EnrichmentStatus.Enriched,
            },
        };
        context.Movies.AddRange(seeded);
        await context.SaveChangesAsync(cancellationToken);
        var expected = seeded
            .Select(movie => new LegacyMovie(movie.Title, movie.LibraryPath.Value, movie.Format.Extension, movie.Status.Value))
            .OrderBy(movie => movie.Title, StringComparer.Ordinal)
            .ToArray();

        await migrator.MigrateAsync("20261016195556_AddMovieWriters", cancellationToken);

        var applied = (await context.Database.GetAppliedMigrationsAsync(cancellationToken)).ToArray();
        applied.Length.ShouldBe(2);
        applied[0].ShouldEndWith("_Initial");
        applied[1].ShouldEndWith("_AddMovieWriters");
        var priorColumns = await catalog.ListColumnsAsync("movies", cancellationToken);
        priorColumns.ShouldBe(
            latestColumns.Where(column => column is not "is_watched" and not "is_not_interested" and not "parsed_release_year" and not "manual_imdb_id" and not "collection_id" and not "enrichment_deferred_until" and not "trailer_key" and not "review" and not "library_path_key" and not "added_at" and not "tmdb_id" and not "tmdb_cast_order"),
            ignoreOrder: true);
        priorColumns.ShouldNotContain("is_watched");
        priorColumns.ShouldNotContain("is_not_interested");
        priorColumns.ShouldNotContain("parsed_release_year");
        priorColumns.ShouldNotContain("manual_imdb_id");
        var rows = await catalog.ListLegacyMoviesAsync(cancellationToken);
        rows.ShouldBe(expected, ignoreOrder: true);
        context.Database.HasPendingModelChanges().ShouldBeFalse();
    }

    [Fact]
    public async Task MigrateAsync_AddExplicitMovieReviews_BackfillsDislikedThenDropsLegacyColumn()
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var context = await fixture.CreateEmptyDatabaseContextAsync(cancellationToken);
        var catalog = new PostgresCatalog(context);
        var migrator = context.Database.GetService<IMigrator>();
        await migrator.MigrateAsync("20261102185106_AddEnrichmentDeferredUntil", cancellationToken);
        await context.Database.ExecuteSqlRawAsync(
            "INSERT INTO movies (title, library_path, format, status, enrichment_attempts, is_in_watchlist, is_watched, is_not_interested) VALUES ('Legacy disliked', 'C:/library/legacy-disliked.mkv', 'mkv', 1, 0, false, false, true)",
            cancellationToken);
        await context.Database.ExecuteSqlRawAsync(
            "INSERT INTO movies (title, library_path, format, status, enrichment_attempts, is_in_watchlist, is_watched, is_not_interested) VALUES ('Legacy neutral', 'C:/library/legacy-neutral.mkv', 'mkv', 1, 0, false, true, false)",
            cancellationToken);

        // act
        await migrator.MigrateAsync(null, cancellationToken);

        // assert
        var reviews = await catalog.ListMovieReviewsByTitleAsync(cancellationToken);
        reviews["Legacy disliked"].ShouldBe(2);
        reviews["Legacy neutral"].ShouldBe(0);
        (await catalog.ListColumnsAsync("movies", cancellationToken)).ShouldNotContain("is_not_interested");
        (await catalog.ListColumnsAsync("movies", cancellationToken)).ShouldContain("review");
        context.Database.HasPendingModelChanges().ShouldBeFalse();
    }

    [Fact]
    public async Task MigrateAsync_AddExplicitMovieReviewsRolledBack_IsLossyForLikedReview()
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var context = await fixture.CreateEmptyDatabaseContextAsync(cancellationToken);
        var catalog = new PostgresCatalog(context);
        var migrator = context.Database.GetService<IMigrator>();
        await migrator.MigrateAsync(null, cancellationToken);
        context.Movies.AddRange(
            new MovieRecord
            {
                Title = "Review disliked",
                LibraryPath = new LibraryPath("C:/library/review-disliked.mkv"),
                Format = new MediaFormat("mkv"),
                Status = EnrichmentStatus.Enriched,
                Review = Review.Disliked,
            },
            new MovieRecord
            {
                Title = "Review liked",
                LibraryPath = new LibraryPath("C:/library/review-liked.mkv"),
                Format = new MediaFormat("mkv"),
                Status = EnrichmentStatus.Enriched,
                Review = Review.Liked,
            },
            new MovieRecord
            {
                Title = "Review none",
                LibraryPath = new LibraryPath("C:/library/review-none.mkv"),
                Format = new MediaFormat("mkv"),
                Status = EnrichmentStatus.Enriched,
            });
        await context.SaveChangesAsync(cancellationToken);

        // act
        await migrator.MigrateAsync("20261102185106_AddEnrichmentDeferredUntil", cancellationToken);

        // assert
        var flags = await catalog.ListLegacyNotInterestedByTitleAsync(cancellationToken);
        flags["Review disliked"].ShouldBeTrue();
        flags["Review liked"].ShouldBeFalse();
        flags["Review none"].ShouldBeFalse();
        (await catalog.ListColumnsAsync("movies", cancellationToken)).ShouldNotContain("review");
        (await catalog.ListColumnsAsync("movies", cancellationToken)).ShouldContain("is_not_interested");
    }

    [Fact]
    public async Task MigrateAsync_EnableVectorRolledBack_ReturnsToAddMovieWritersAndReapplies()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var context = await fixture.CreateEmptyDatabaseContextAsync(cancellationToken);
        var migrator = context.Database.GetService<IMigrator>();
        await migrator.MigrateAsync(null, cancellationToken);

        await migrator.MigrateAsync("20261016195556_AddMovieWriters", cancellationToken);

        var rolledBack = (await context.Database.GetAppliedMigrationsAsync(cancellationToken)).ToArray();
        rolledBack.Length.ShouldBe(2);
        rolledBack[0].ShouldEndWith("_Initial");
        rolledBack[1].ShouldEndWith("_AddMovieWriters");

        await migrator.MigrateAsync(null, cancellationToken);

        (await context.Database.GetAppliedMigrationsAsync(cancellationToken)).Last()
            .ShouldEndWith(LatestMigrationSuffix);
    }

    [Fact]
    public async Task MigrateAsync_FromInitialWithExistingMovie_AddsWriterTablesWithoutFabricatingWriters()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var context = await fixture.CreateEmptyDatabaseContextAsync(cancellationToken);
        var migrator = context.Database.GetService<IMigrator>();
        await migrator.MigrateAsync("20260930153520_Initial", cancellationToken);
        await InsertLegacyMovieAsync(context, "Legacy", "C:/library/legacy.mkv", cancellationToken);

        await migrator.MigrateAsync(null, cancellationToken);

        (await context.Movies.CountAsync(cancellationToken)).ShouldBe(1);
        (await context.Writers.CountAsync(cancellationToken)).ShouldBe(0);
        context.Database.HasPendingModelChanges().ShouldBeFalse();
    }

    [Fact]
    public async Task MigrateAsync_SecondMigrationRolledBack_DropsWriterTablesAndKeepsExistingData()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var context = await fixture.CreateEmptyDatabaseContextAsync(cancellationToken);
        var migrator = context.Database.GetService<IMigrator>();
        await migrator.MigrateAsync(null, cancellationToken);

        var movie = new MovieRecord
        {
            Title = "Survivor",
            LibraryPath = new LibraryPath("C:/library/survivor.mkv"),
            Format = new MediaFormat("mkv"),
            Status = EnrichmentStatus.Pending
        };
        movie.Writers.Add(new WriterRecord { Name = "Rollback Writer" });
        context.Movies.Add(movie);
        await context.SaveChangesAsync(cancellationToken);

        await migrator.MigrateAsync("20260930153520_Initial", cancellationToken);

        var publicTables = await new PostgresCatalog(context).ListPublicTablesAsync(cancellationToken);
        publicTables.ShouldContain("movies");
        publicTables.ShouldNotContain("writers");
        publicTables.ShouldNotContain("movie_writers");
        (await context.Movies.CountAsync(cancellationToken)).ShouldBe(1);
    }

    [Fact]
    public async Task MigrateAsync_AddPlaybackEventsUpgradeDowngradeReapply_PreservesMoviesAndDropsEvents()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var context = await fixture.CreateEmptyDatabaseContextAsync(cancellationToken);
        var migrator = context.Database.GetService<IMigrator>();
        await migrator.MigrateAsync("20261016195556_AddMovieWriters", cancellationToken);
        await InsertLegacyMovieAsync(
            context,
            new LegacyMovie("Upgrade Survivor", "C:/library/upgrade-survivor.mkv", "mkv", 0),
            cancellationToken);

        await migrator.MigrateAsync(null, cancellationToken);
        context.ChangeTracker.Clear();

        var movieId = await ReadOnlyMovieIdAsync(context, cancellationToken);
        movieId.ShouldNotBeNull();

        var catalog = new PostgresCatalog(context);
        (await catalog.ListPublicTablesAsync(cancellationToken)).ShouldContain("playback_events");
        (await context.Movies.CountAsync(cancellationToken)).ShouldBe(1);
        await AssertPlaybackEventsColumnsAsync(catalog, cancellationToken);
        await AssertPlaybackEventsForeignKeyAsync(catalog, cancellationToken);
        await AssertPlaybackEventsIndexAsync(catalog, cancellationToken);
        context.PlaybackEvents.Add(new PlaybackEventRecord
        {
            MovieId = movieId,
            PlayedAt = new DateTimeOffset(2026, 10, 18, 0, 0, 0, TimeSpan.Zero)
        });
        await context.SaveChangesAsync(cancellationToken);

        await migrator.MigrateAsync("20261016195556_AddMovieWriters", cancellationToken);
        context.ChangeTracker.Clear();

        (await catalog.ListPublicTablesAsync(cancellationToken)).ShouldNotContain("playback_events");
        (await ReadLegacyMovieCountAsync(context, cancellationToken)).ShouldBe(1);

        await migrator.MigrateAsync(null, cancellationToken);
        context.ChangeTracker.Clear();

        (await catalog.ListPublicTablesAsync(cancellationToken)).ShouldContain("playback_events");
        (await context.Movies.CountAsync(cancellationToken)).ShouldBe(1);
        (await context.PlaybackEvents.CountAsync(cancellationToken)).ShouldBe(0);
        context.Database.HasPendingModelChanges().ShouldBeFalse();
    }

    [Fact]
    public async Task MigrateAsync_AddMovieFeaturesUpgradeDowngradeReapply_KeepsMoviesAndVectorExtension()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var context = await fixture.CreateEmptyDatabaseContextAsync(cancellationToken);
        var catalog = new PostgresCatalog(context);
        var migrator = context.Database.GetService<IMigrator>();
        await migrator.MigrateAsync("20261019002819_AddManualImdbId", cancellationToken);
        await InsertLegacyMovieAsync(
            context,
            new LegacyMovie("Features Survivor", "C:/library/features-survivor.mkv", "mkv", 0),
            cancellationToken);

        await migrator.MigrateAsync(null, cancellationToken);
        context.ChangeTracker.Clear();

        (await catalog.ListPublicTablesAsync(cancellationToken)).ShouldContain("movie_features");
        (await catalog.ListPostgresExtensionsAsync(cancellationToken)).ShouldContain("vector");
        await AssertMovieFeaturesColumnsAsync(catalog, cancellationToken);
        await AssertMovieFeaturesConstraintsAsync(catalog, cancellationToken);
        await AssertMovieFeaturesIndexAsync(catalog, cancellationToken);
        (await ReadLegacyMovieCountAsync(context, cancellationToken)).ShouldBe(1);
        context.Database.HasPendingModelChanges().ShouldBeFalse();

        await migrator.MigrateAsync("20261019002819_AddManualImdbId", cancellationToken);
        context.ChangeTracker.Clear();

        (await catalog.ListPublicTablesAsync(cancellationToken)).ShouldNotContain("movie_features");
        (await catalog.ListPostgresExtensionsAsync(cancellationToken)).ShouldContain("vector");
        (await ReadLegacyMovieCountAsync(context, cancellationToken)).ShouldBe(1);
        (await catalog.ListTableIndexesAsync("movie_features", cancellationToken)).ShouldBeEmpty();

        await migrator.MigrateAsync(null, cancellationToken);
        context.ChangeTracker.Clear();

        (await catalog.ListPublicTablesAsync(cancellationToken)).ShouldContain("movie_features");
        (await catalog.ListPostgresExtensionsAsync(cancellationToken)).ShouldContain("vector");
        await AssertMovieFeaturesColumnsAsync(catalog, cancellationToken);
        await AssertMovieFeaturesConstraintsAsync(catalog, cancellationToken);
        await AssertMovieFeaturesIndexAsync(catalog, cancellationToken);
        (await ReadLegacyMovieCountAsync(context, cancellationToken)).ShouldBe(1);
        context.Database.HasPendingModelChanges().ShouldBeFalse();
    }

    [Fact]
    public async Task MigrateAsync_AddEnrichmentOutboxUpgradeDowngradeReapply_AddsOnlyTheFourColumnOutboxAndPendingIndex()
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var context = await fixture.CreateEmptyDatabaseContextAsync(cancellationToken);
        var catalog = new PostgresCatalog(context);
        var migrator = context.Database.GetService<IMigrator>();
        await migrator.MigrateAsync("20261022101541_AddMovieFeatures", cancellationToken);
        await InsertLegacyMovieAsync(
            context,
            new LegacyMovie("Outbox Survivor", "C:/library/outbox-survivor.mkv", "mkv", 0),
            cancellationToken);
        (await catalog.ListPublicTablesAsync(cancellationToken)).ShouldNotContain("outbox_messages");

        // act
        await migrator.MigrateAsync(null, cancellationToken);
        context.ChangeTracker.Clear();

        // assert
        (await catalog.ListPublicTablesAsync(cancellationToken)).ShouldContain("outbox_messages");
        await AssertOutboxColumnsAsync(catalog, cancellationToken);
        await AssertOutboxPendingIndexAsync(catalog, cancellationToken);
        (await catalog.ListPublicTablesAsync(cancellationToken))
            .Except(["__EFMigrationsHistory"])
            .ShouldBe(ApplicationTables, ignoreOrder: true);
        (await ReadLegacyMovieCountAsync(context, cancellationToken)).ShouldBe(1);
        context.Database.HasPendingModelChanges().ShouldBeFalse();

        await migrator.MigrateAsync("20261022101541_AddMovieFeatures", cancellationToken);
        context.ChangeTracker.Clear();

        (await catalog.ListPublicTablesAsync(cancellationToken)).ShouldNotContain("outbox_messages");
        (await ReadLegacyMovieCountAsync(context, cancellationToken)).ShouldBe(1);
        (await catalog.ListTableIndexesAsync("outbox_messages", cancellationToken)).ShouldBeEmpty();

        await migrator.MigrateAsync(null, cancellationToken);
        context.ChangeTracker.Clear();

        (await catalog.ListPublicTablesAsync(cancellationToken)).ShouldContain("outbox_messages");
        (await context.OutboxMessages.CountAsync(cancellationToken)).ShouldBe(0);
        (await ReadLegacyMovieCountAsync(context, cancellationToken)).ShouldBe(1);
        context.Database.HasPendingModelChanges().ShouldBeFalse();
    }

    [Fact]
    public async Task MigrateAsync_AddTmdbRecommendationSignals_AddsKeywordAndProvenanceTablesWithNaturalKeywordKey()
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var context = await fixture.CreateEmptyDatabaseContextAsync(cancellationToken);
        var catalog = new PostgresCatalog(context);
        var migrator = context.Database.GetService<IMigrator>();
        await migrator.MigrateAsync("20261030001510_AddOmdbDailyUsage", cancellationToken);

        // act
        await migrator.MigrateAsync(null, cancellationToken);

        // assert
        (await catalog.ListPublicTablesAsync(cancellationToken)).ShouldContain("keywords");
        (await catalog.ListPublicTablesAsync(cancellationToken)).ShouldContain("movie_keywords");
        (await catalog.ListPublicTablesAsync(cancellationToken)).ShouldContain("movie_tmdb_cast");
        (await catalog.ListPublicTablesAsync(cancellationToken)).ShouldNotContain("tmdb_actors");
        (await catalog.ListColumnDetailsAsync("keywords", cancellationToken)).ShouldBe(
        [
            ("id", "integer", false, false),
            ("name", "text", false, false)
        ],
            ignoreOrder: true);
        (await catalog.ListPrimaryKeyColumnsAsync("keywords", cancellationToken)).ShouldBe(["id"]);
        (await catalog.ListPrimaryKeyColumnsAsync("movie_keywords", cancellationToken))
            .ShouldBe(["keyword_id", "movie_id"], ignoreOrder: true);
        (await catalog.ListPrimaryKeyColumnsAsync("movie_tmdb_cast", cancellationToken))
            .ShouldBe(["actor_id", "movie_id"], ignoreOrder: true);
        (await catalog.ListForeignKeysAsync("movie_keywords", cancellationToken))
            .ShouldContain(("keyword_id", "keywords", "id", "CASCADE"));
        (await catalog.ListForeignKeysAsync("movie_keywords", cancellationToken))
            .ShouldContain(("movie_id", "movies", "id", "CASCADE"));
        (await catalog.ListForeignKeysAsync("movie_tmdb_cast", cancellationToken))
            .ShouldContain(("actor_id", "actors", "id", "CASCADE"));
        (await catalog.ListForeignKeysAsync("movie_tmdb_cast", cancellationToken))
            .ShouldContain(("movie_id", "movies", "id", "CASCADE"));
        context.Database.HasPendingModelChanges().ShouldBeFalse();
    }

    [Fact]
    public async Task MigrateAsync_AddCrowdRecommendations_AppliesToPopulatedLibraryAndKeepsSourceOwnedPairs()
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var context = await fixture.CreateEmptyDatabaseContextAsync(cancellationToken);
        var catalog = new PostgresCatalog(context);
        var migrator = context.Database.GetService<IMigrator>();
        await migrator.MigrateAsync("20261114155940_AddManualImdbIdUniqueIndex", cancellationToken);
        await InsertLibraryMovieAsync(context, "Crowd Source", "C:/library/crowd-source.mkv", cancellationToken);
        await InsertLibraryMovieAsync(context, "Crowd Target", "C:/library/crowd-target.mkv", cancellationToken);
        await InsertLibraryMovieAsync(context, "Crowd Other", "C:/library/crowd-other.mkv", cancellationToken);
        (await catalog.ListPublicTablesAsync(cancellationToken)).ShouldNotContain("movie_recommendations");
        (await catalog.ListColumnsAsync("movies", cancellationToken)).ShouldNotContain("tmdb_id");

        // act
        await migrator.MigrateAsync(null, cancellationToken);
        context.ChangeTracker.Clear();

        // assert
        (await context.Database.GetAppliedMigrationsAsync(cancellationToken)).Last()
            .ShouldEndWith(LatestMigrationSuffix);
        await AssertCrowdRecommendationSchemaAsync(catalog, cancellationToken);
        (await ReadLegacyMovieCountAsync(context, cancellationToken)).ShouldBe(3);

        var source = await ReadMovieIdAsync(context, "Crowd Source", cancellationToken);
        var other = await ReadMovieIdAsync(context, "Crowd Other", cancellationToken);
        await InsertRecommendationAsync(context, source, 603, cancellationToken);
        await InsertRecommendationAsync(context, source, 9999, cancellationToken);
        await InsertRecommendationAsync(context, other, 603, cancellationToken);
        (await ReadRecommendationCountAsync(context, cancellationToken)).ShouldBe(3);
        (await ReadRecommendedTmdbIdsAsync(context, source, cancellationToken)).ShouldBe([603, 9999]);
        var duplicate = await Should.ThrowAsync<PostgresException>(
            () => InsertRecommendationAsync(context, source, 603, cancellationToken));
        duplicate.SqlState.ShouldBe("23505");

        await context.Database.ExecuteSqlInterpolatedAsync(
            $"DELETE FROM movies WHERE id = {source}",
            cancellationToken);

        (await ReadRecommendationCountAsync(context, cancellationToken)).ShouldBe(1);
        (await ReadRecommendedTmdbIdsAsync(context, other, cancellationToken)).ShouldBe([603]);

        await migrator.MigrateAsync("20261114155940_AddManualImdbIdUniqueIndex", cancellationToken);
        context.ChangeTracker.Clear();

        (await catalog.ListPublicTablesAsync(cancellationToken)).ShouldNotContain("movie_recommendations");
        (await catalog.ListColumnsAsync("movies", cancellationToken)).ShouldNotContain("tmdb_id");
        (await ReadLegacyMovieCountAsync(context, cancellationToken)).ShouldBe(2);

        await migrator.MigrateAsync(null, cancellationToken);
        context.ChangeTracker.Clear();

        await AssertCrowdRecommendationSchemaAsync(catalog, cancellationToken);
        (await ReadRecommendationCountAsync(context, cancellationToken)).ShouldBe(0);
        (await ReadLegacyMovieCountAsync(context, cancellationToken)).ShouldBe(2);
        context.Database.HasPendingModelChanges().ShouldBeFalse();
    }

    [Fact]
    public async Task MigrateAsync_AddTmdbRecommendationMetadata_UpgradesIdOnlyRowsWithoutLosingKeysOrCascade()
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var context = await fixture.CreateEmptyDatabaseContextAsync(cancellationToken);
        var catalog = new PostgresCatalog(context);
        var migrator = context.Database.GetService<IMigrator>();
        await migrator.MigrateAsync("20261122171551_AddCrowdRecommendations", cancellationToken);
        await InsertLibraryMovieAsync(context, "Metadata Source", "C:/library/metadata-source.mkv", cancellationToken);
        await InsertLibraryMovieAsync(context, "Metadata Other", "C:/library/metadata-other.mkv", cancellationToken);
        var source = await ReadMovieIdAsync(context, "Metadata Source", cancellationToken);
        var other = await ReadMovieIdAsync(context, "Metadata Other", cancellationToken);
        await InsertRecommendationAsync(context, source, 603, cancellationToken);
        await InsertRecommendationAsync(context, source, 9999, cancellationToken);
        await InsertRecommendationAsync(context, other, 603, cancellationToken);

        // act
        await migrator.MigrateAsync(null, cancellationToken);
        context.ChangeTracker.Clear();

        // assert
        (await context.Database.GetAppliedMigrationsAsync(cancellationToken)).Last()
            .ShouldEndWith(LatestMigrationSuffix);
        var recommendationColumns = await catalog.ListColumnDetailsAsync("movie_recommendations", cancellationToken);
        recommendationColumns.ShouldContain(("title", "text", true, false));
        recommendationColumns.ShouldContain(("release_year", "integer", true, false));
        recommendationColumns.ShouldContain(("poster_path", "text", true, false));
        (await ReadRecommendationCountAsync(context, cancellationToken)).ShouldBe(3);
        (await context.Database.SqlQueryRaw<int>(
            "SELECT COUNT(*)::int AS \"Value\" FROM movie_recommendations WHERE title IS NULL AND release_year IS NULL AND poster_path IS NULL").SingleAsync(cancellationToken))
            .ShouldBe(3);
        (await ReadRecommendedTmdbIdsAsync(context, source, cancellationToken)).ShouldBe([603, 9999]);
        (await catalog.ListPrimaryKeyColumnsAsync("movie_recommendations", cancellationToken))
            .ShouldBe(["source_movie_id", "recommended_tmdb_id"]);
        (await catalog.ListForeignKeysAsync("movie_recommendations", cancellationToken))
            .ShouldContain(("source_movie_id", "movies", "id", "CASCADE"));
        (await catalog.ListTableIndexesAsync("movie_recommendations", cancellationToken))
            .ShouldContain(def =>
                def.Contains("recommended_tmdb_id", StringComparison.Ordinal)
                && !def.Contains("UNIQUE", StringComparison.Ordinal));
        var hydratedTitle = "Hydrated";
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO movie_recommendations (source_movie_id, recommended_tmdb_id, title) VALUES ({source}, 7001, {hydratedTitle})",
            cancellationToken);
        context.ChangeTracker.Clear();
        (await context.Database.SqlQueryRaw<string>(
            "SELECT title AS \"Value\" FROM movie_recommendations WHERE recommended_tmdb_id = 7001").SingleAsync(cancellationToken))
            .ShouldBe("Hydrated");
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"DELETE FROM movies WHERE id = {source}",
            cancellationToken);
        (await ReadRecommendedTmdbIdsAsync(context, other, cancellationToken)).ShouldBe([603]);
        context.Database.HasPendingModelChanges().ShouldBeFalse();
    }

    [Fact]
    public async Task MigrateAsync_EmptyDatabase_MatchesPostgresCatalogContract()
    {
        await using var context = await fixture.CreateEmptyDatabaseContextAsync(TestContext.Current.CancellationToken);
        await context.Database.MigrateAsync(TestContext.Current.CancellationToken);
        var catalog = new PostgresCatalog(context);
        var cancellationToken = TestContext.Current.CancellationToken;

        await AssertPublicTablesAsync(catalog, cancellationToken);
        await AssertColumnsAreSnakeCaseAsync(catalog, cancellationToken);
        await AssertMoviesNullabilityAsync(catalog, cancellationToken);
        await AssertJoinPrimaryKeysAsync(catalog, cancellationToken);
        await AssertMovieIndexDefinitionsAsync(catalog, cancellationToken);
    }

    [Fact]
    public async Task ActivateLibraryPathKey_AdditiveMigrateThenGate_RetainsExactIndexAndActivatesColumnCollationC()
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var context = await fixture.CreateEmptyDatabaseContextAsync(cancellationToken);
        await context.Database.MigrateAsync(cancellationToken);
        var catalog = new PostgresCatalog(context);
        (await catalog.ListMovieIndexesAsync(cancellationToken))
            .ShouldContain(def => IsLibraryPathIndex(def) && def.Contains("(library_path)", StringComparison.Ordinal));
        (await catalog.ListTableIndexesAsync("movies", cancellationToken))
            .ShouldNotContain(def => def.Contains("IX_movies_library_path_key", StringComparison.Ordinal));

        // act
        await PostgresFixture.ActivateLibraryPathKeyAsync(context, cancellationToken);

        // assert
        var indexes = await catalog.ListMovieIndexesAsync(cancellationToken);
        AssertLibraryPathIndex(indexes);
        AssertLibraryPathKeyIndex(indexes);
        indexes.Count(def => def.Contains("(library_path)", StringComparison.Ordinal)
            && def.Contains("UNIQUE", StringComparison.Ordinal)).ShouldBe(1);
        (await catalog.ListMoviesNullabilityAsync(cancellationToken))["library_path_key"].ShouldBeFalse();
        (await catalog.ListMovieColumnCollationAsync("library_path_key", cancellationToken)).ShouldBe("C");
        context.Database.HasPendingModelChanges().ShouldBeFalse();
    }

    private static Task InsertLegacyMovieAsync(
        LamuFlixDbContext context,
        LegacyMovie movie,
        CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlRawAsync(
            "INSERT INTO movies (title, library_path, format, status, enrichment_attempts, is_in_watchlist) VALUES ({0}, {1}, {2}, {3}, {4}, {5})",
            [movie.Title, movie.LibraryPath, movie.Format, movie.Status, 0, false],
            cancellationToken);

    private static Task<int> ReadLegacyMovieCountAsync(
        LamuFlixDbContext context,
        CancellationToken cancellationToken) =>
        context.Database
            .SqlQueryRaw<int>("SELECT COUNT(*)::int AS \"Value\" FROM movies")
            .SingleAsync(cancellationToken);

    private static Task<List<string>> ReadLegacyMovieTitlesAsync(
        LamuFlixDbContext context,
        CancellationToken cancellationToken) =>
        context.Database
            .SqlQueryRaw<string>("SELECT title AS \"Value\" FROM movies ORDER BY title")
            .ToListAsync(cancellationToken);

    private static async Task<MovieId?> ReadOnlyMovieIdAsync(
        LamuFlixDbContext context,
        CancellationToken cancellationToken)
    {
        var ids = await context.Database
            .SqlQueryRaw<int>("SELECT id AS \"Value\" FROM movies ORDER BY id")
            .ToListAsync(cancellationToken);
        return ids.Count == 1 ? new MovieId(ids[0]) : null;
    }

    private static Task<int> InsertLibraryMovieAsync(
        LamuFlixDbContext context,
        string title,
        string libraryPath,
        CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlRawAsync(
            "INSERT INTO movies (title, library_path, format, is_in_watchlist, status, enrichment_attempts, added_at) VALUES ({0}, {1}, 'mkv', false, {2}, 0, now())",
            [title, libraryPath, (int)EnrichmentStatus.Pending],
            cancellationToken);

    private static Task<int> ReadMovieIdAsync(
        LamuFlixDbContext context,
        string title,
        CancellationToken cancellationToken) =>
        context.Database
            .SqlQueryRaw<int>("SELECT id AS \"Value\" FROM movies WHERE title = {0}", title)
            .SingleAsync(cancellationToken);

    private static Task<int> InsertRecommendationAsync(
        LamuFlixDbContext context,
        int sourceMovieId,
        int recommendedTmdbId,
        CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlRawAsync(
            "INSERT INTO movie_recommendations (source_movie_id, recommended_tmdb_id) VALUES ({0}, {1})",
            [sourceMovieId, recommendedTmdbId],
            cancellationToken);

    private static Task<int> ReadRecommendationCountAsync(
        LamuFlixDbContext context,
        CancellationToken cancellationToken) =>
        context.Database
            .SqlQueryRaw<int>("SELECT COUNT(*)::int AS \"Value\" FROM movie_recommendations")
            .SingleAsync(cancellationToken);

    private static Task<List<int>> ReadRecommendedTmdbIdsAsync(
        LamuFlixDbContext context,
        int sourceMovieId,
        CancellationToken cancellationToken) =>
        context.Database
            .SqlQueryRaw<int>(
                "SELECT recommended_tmdb_id AS \"Value\" FROM movie_recommendations WHERE source_movie_id = {0} ORDER BY recommended_tmdb_id",
                sourceMovieId)
            .ToListAsync(cancellationToken);

    private static async Task AssertCrowdRecommendationSchemaAsync(
        PostgresCatalog catalog,
        CancellationToken cancellationToken)
    {
        (await catalog.ListColumnDetailsAsync("movies", cancellationToken))
            .ShouldContain(("tmdb_id", "integer", true, false));
        (await catalog.ListColumnDetailsAsync("movie_recommendations", cancellationToken)).ShouldBe(
        [
            ("source_movie_id", "integer", false, false),
            ("recommended_tmdb_id", "integer", false, false),
            ("title", "text", true, false),
            ("release_year", "integer", true, false),
            ("poster_path", "text", true, false)
        ],
            ignoreOrder: true);
        (await catalog.ListPrimaryKeyColumnsAsync("movie_recommendations", cancellationToken))
            .ShouldBe(["source_movie_id", "recommended_tmdb_id"]);
        (await catalog.ListForeignKeysAsync("movie_recommendations", cancellationToken))
            .ShouldContain(("source_movie_id", "movies", "id", "CASCADE"));
        (await catalog.ListTableIndexesAsync("movie_recommendations", cancellationToken))
            .ShouldContain(def =>
                def.Contains("recommended_tmdb_id", StringComparison.Ordinal)
                && !def.Contains("UNIQUE", StringComparison.Ordinal));
    }

    private static async Task AssertFeedbackColumnsAsync(
        PostgresCatalog catalog,
        CancellationToken cancellationToken)
    {
        var columns = await catalog.ListMovieFeedbackColumnsAsync(cancellationToken);
        columns.Count.ShouldBe(1);
        columns.Select(column => column.Name).ShouldBe(["is_watched"], ignoreOrder: true);
        var watched = columns.Single();
        watched.IsNullable.ShouldBeFalse("Column movies.is_watched must be NOT NULL.");
        watched.DefaultValue.ShouldBe("false", "Column movies.is_watched must default to false.");
    }

    private sealed record LegacyMovie(string Title, string LibraryPath, string Format, int Status);

    private static async Task AssertPublicTablesAsync(PostgresCatalog catalog, CancellationToken cancellationToken)
    {
        var publicTables = await catalog.ListPublicTablesAsync(cancellationToken);
        publicTables.ShouldContain("__EFMigrationsHistory");
        publicTables.Except(["__EFMigrationsHistory"]).ShouldBe(ApplicationTables, ignoreOrder: true);
    }

    private static async Task AssertColumnsAreSnakeCaseAsync(PostgresCatalog catalog, CancellationToken cancellationToken)
    {
        foreach (var table in ApplicationTables)
        {
            await AssertTableColumnsAreSnakeCaseAsync(catalog, table, cancellationToken);
        }
    }

    private static async Task AssertTableColumnsAreSnakeCaseAsync(PostgresCatalog catalog, string table, CancellationToken cancellationToken)
    {
        var columns = await catalog.ListColumnsAsync(table, cancellationToken);
        columns.ShouldNotBeEmpty();
        foreach (var column in columns)
        {
            SnakeCase.IsMatch(column).ShouldBeTrue($"Column {table}.{column} must be snake_case.");
        }
    }

    private static async Task AssertMoviesNullabilityAsync(PostgresCatalog catalog, CancellationToken cancellationToken)
    {
        var nullability = await catalog.ListMoviesNullabilityAsync(cancellationToken);
        foreach (var column in NullableMoviesColumns)
        {
            nullability[column].ShouldBeTrue($"Column movies.{column} must be nullable.");
        }

        foreach (var (column, isNullable) in nullability)
        {
            AssertRequiredMoviesColumn(column, isNullable);
        }
    }

    private static void AssertRequiredMoviesColumn(string column, bool isNullable)
    {
        if (NullableMoviesColumns.Contains(column, StringComparer.Ordinal))
        {
            return;
        }

        isNullable.ShouldBeFalse($"Column movies.{column} must be NOT NULL.");
    }

    private static async Task AssertJoinPrimaryKeysAsync(PostgresCatalog catalog, CancellationToken cancellationToken)
    {
        (await catalog.ListPrimaryKeyColumnsAsync("movie_actors", cancellationToken))
            .ShouldBe(["actor_id", "movie_id"], ignoreOrder: true);
        (await catalog.ListPrimaryKeyColumnsAsync("movie_directors", cancellationToken))
            .ShouldBe(["director_id", "movie_id"], ignoreOrder: true);
        (await catalog.ListPrimaryKeyColumnsAsync("movie_genres", cancellationToken))
            .ShouldBe(["genre_id", "movie_id"], ignoreOrder: true);
        (await catalog.ListPrimaryKeyColumnsAsync("movie_writers", cancellationToken))
            .ShouldBe(["writer_id", "movie_id"], ignoreOrder: true);
        (await catalog.ListPrimaryKeyColumnsAsync("movie_keywords", cancellationToken))
            .ShouldBe(["keyword_id", "movie_id"], ignoreOrder: true);
        (await catalog.ListPrimaryKeyColumnsAsync("movie_tmdb_cast", cancellationToken))
            .ShouldBe(["actor_id", "movie_id"], ignoreOrder: true);
    }

    private static async Task AssertMovieIndexDefinitionsAsync(PostgresCatalog catalog, CancellationToken cancellationToken)
    {
        var indexes = await catalog.ListMovieIndexesAsync(cancellationToken);
        AssertTitleIndex(indexes);
        AssertReleaseYearIndex(indexes);
        AssertStatusIndex(indexes);
        AssertLibraryPathIndex(indexes);
        AssertImdbIdIndex(indexes);
        AssertManualImdbIdIndex(indexes);
    }

    private static void AssertTitleIndex(List<string> indexes) =>
        indexes.ShouldContain(def => IsTitleIndex(def));

    private static bool IsTitleIndex(string def) =>
        def.Contains("title", StringComparison.Ordinal)
        && !def.Contains("UNIQUE", StringComparison.Ordinal);

    private static void AssertReleaseYearIndex(List<string> indexes) =>
        indexes.ShouldContain(def => def.Contains("release_year", StringComparison.Ordinal));

    private static void AssertStatusIndex(List<string> indexes) =>
        indexes.ShouldContain(def => IsStatusIndex(def));

    private static bool IsStatusIndex(string def) =>
        def.Contains("status", StringComparison.Ordinal)
        && !def.Contains("imdb", StringComparison.Ordinal);

    private static void AssertLibraryPathIndex(List<string> indexes) =>
        indexes.ShouldContain(def => IsLibraryPathIndex(def));

    private static void AssertLibraryPathKeyIndex(List<string> indexes) =>
        indexes.ShouldContain(def =>
            def.Contains("IX_movies_library_path_key", StringComparison.Ordinal)
            && def.Contains("UNIQUE", StringComparison.Ordinal)
            && def.Contains("(library_path_key)", StringComparison.Ordinal));

    private static bool IsLibraryPathIndex(string def) =>
        def.Contains("library_path", StringComparison.Ordinal)
        && def.Contains("UNIQUE", StringComparison.Ordinal);

    private static void AssertImdbIdIndex(List<string> indexes) =>
        indexes.ShouldContain(def => IsImdbIdIndex(def));

    private static void AssertManualImdbIdIndex(List<string> indexes) =>
        indexes.ShouldContain(def =>
            def.Contains("IX_movies_manual_imdb_id", StringComparison.Ordinal)
            && def.Contains("UNIQUE", StringComparison.Ordinal)
            && def.Contains("(manual_imdb_id)", StringComparison.Ordinal)
            && def.Contains("manual_imdb_id IS NOT NULL", StringComparison.Ordinal));

    private static async Task AssertPlaybackEventsColumnsAsync(PostgresCatalog catalog, CancellationToken cancellationToken)
    {
        var columns = await catalog.ListColumnDetailsAsync("playback_events", cancellationToken);
        columns.ShouldContain(("id", "integer", false, true));
        columns.ShouldContain(("movie_id", "integer", false, false));
        columns.ShouldContain(("played_at", "timestamp with time zone", false, false));
        columns.Count.ShouldBe(3);
    }

    private static async Task AssertPlaybackEventsForeignKeyAsync(PostgresCatalog catalog, CancellationToken cancellationToken)
    {
        var foreignKeys = await catalog.ListForeignKeysAsync("playback_events", cancellationToken);
        foreignKeys.ShouldContain(("movie_id", "movies", "id", "CASCADE"));
    }

    private static async Task AssertPlaybackEventsIndexAsync(PostgresCatalog catalog, CancellationToken cancellationToken)
    {
        var indexes = await catalog.ListTableIndexesAsync("playback_events", cancellationToken);
        indexes.ShouldContain(def =>
            def.Contains("movie_id", StringComparison.Ordinal)
            && !def.Contains("UNIQUE", StringComparison.Ordinal));
    }

    private static bool IsImdbIdIndex(string def) =>
        def.Contains("imdb_id", StringComparison.Ordinal)
        && def.Contains("UNIQUE", StringComparison.Ordinal)
        && def.Contains("IS NOT NULL", StringComparison.Ordinal);

    private static async Task AssertMovieFeaturesColumnsAsync(PostgresCatalog catalog, CancellationToken cancellationToken)
    {
        var columns = await catalog.ListColumnFormatTypesAsync("movie_features", cancellationToken);
        columns.ShouldBe(
        [
            ("movie_id", "integer"),
            ("vector", "vector(384)"),
            ("computed_at", "timestamp with time zone")
        ]);
        var details = await catalog.ListColumnDetailsAsync("movie_features", cancellationToken);
        details.Count.ShouldBe(3);
        foreach (var column in details)
        {
            column.IsNullable.ShouldBeFalse($"Column movie_features.{column.Column} must be NOT NULL.");
        }
    }

    private static async Task AssertMovieFeaturesConstraintsAsync(PostgresCatalog catalog, CancellationToken cancellationToken)
    {
        (await catalog.ListPrimaryKeyColumnsAsync("movie_features", cancellationToken))
            .ShouldBe(["movie_id"], ignoreOrder: true);
        (await catalog.ListForeignKeysAsync("movie_features", cancellationToken))
            .ShouldContain(("movie_id", "movies", "id", "CASCADE"));
    }

    private static async Task AssertOutboxColumnsAsync(PostgresCatalog catalog, CancellationToken cancellationToken)
    {
        var columns = await catalog.ListColumnFormatTypesAsync("outbox_messages", cancellationToken);
        columns.ShouldBe(
        [
            ("id", "bigint"),
            ("payload", "bytea"),
            ("created_at", "timestamp with time zone"),
            ("processed_at", "timestamp with time zone")
        ]);
        var details = await catalog.ListColumnDetailsAsync("outbox_messages", cancellationToken);
        details.Count.ShouldBe(4);
        details.ShouldContain(("id", "bigint", false, true));
        details.ShouldContain(("payload", "bytea", false, false));
        details.ShouldContain(("created_at", "timestamp with time zone", false, false));
        details.ShouldContain(("processed_at", "timestamp with time zone", true, false));
        (await catalog.ListPrimaryKeyColumnsAsync("outbox_messages", cancellationToken))
            .ShouldBe(["id"]);
    }

    private static async Task AssertOutboxPendingIndexAsync(PostgresCatalog catalog, CancellationToken cancellationToken)
    {
        var indexes = await catalog.ListTableIndexesAsync("outbox_messages", cancellationToken);
        indexes.ShouldContain(def =>
            def.Contains("created_at", StringComparison.Ordinal)
            && def.Contains("processed_at IS NULL", StringComparison.Ordinal)
            && def.Contains("WHERE", StringComparison.Ordinal)
            && !def.Contains("UNIQUE", StringComparison.Ordinal));
    }

    private static async Task AssertMovieFeaturesIndexAsync(PostgresCatalog catalog, CancellationToken cancellationToken)
    {
        var indexes = await catalog.ListTableIndexesAsync("movie_features", cancellationToken);
        indexes.ShouldContain(def =>
            def.Contains("IX_movie_features_vector", StringComparison.Ordinal)
            && def.Contains("USING hnsw", StringComparison.Ordinal)
            && def.Contains("vector_cosine_ops", StringComparison.Ordinal));
        indexes.Count(def => def.Contains("IX_movie_features_vector", StringComparison.Ordinal)).ShouldBe(1);
    }

    private sealed class PostgresCatalog(LamuFlixDbContext context)
    {
        public Task<List<string>> ListPublicTablesAsync(CancellationToken cancellationToken) =>
            QueryStringsAsync(
                """
                SELECT table_name
                FROM information_schema.tables
                WHERE table_schema = 'public' AND table_type = 'BASE TABLE'
                """,
                cancellationToken);

        public Task<List<string>> ListPostgresExtensionsAsync(CancellationToken cancellationToken) =>
            QueryStringsAsync("SELECT extname FROM pg_extension", cancellationToken);

        public Task<List<string>> ListColumnsAsync(string table, CancellationToken cancellationToken) =>
            QueryStringsAsync(
                $"""
                SELECT column_name
                FROM information_schema.columns
                WHERE table_schema = 'public' AND table_name = '{table}'
                """,
                cancellationToken);

        public async Task<Dictionary<string, bool>> ListMoviesNullabilityAsync(CancellationToken cancellationToken)
        {
            var rows = await QueryPairsAsync(
                """
                SELECT column_name, is_nullable
                FROM information_schema.columns
                WHERE table_schema = 'public' AND table_name = 'movies'
                """,
                cancellationToken);
            return rows.ToDictionary(
                row => row.Left,
                row => row.Right == "YES",
                StringComparer.Ordinal);
        }

        public async Task<List<(string Name, bool IsNullable, string? DefaultValue)>> ListMovieFeedbackColumnsAsync(
            CancellationToken cancellationToken)
        {
            var values = new List<(string Name, bool IsNullable, string? DefaultValue)>();
            await using var command = await CreateCommandAsync(
                """
                SELECT column_name, is_nullable, column_default
                FROM information_schema.columns
                WHERE table_schema = 'public'
                  AND table_name = 'movies'
                  AND column_name IN ('is_watched', 'is_not_interested')
                """,
                cancellationToken);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                values.Add((
                    reader.GetString(0),
                    reader.GetString(1) == "YES",
                    reader.IsDBNull(2) ? null : reader.GetString(2)));
            }

            return values;
        }

        public async Task<Dictionary<string, (bool IsWatched, int Review)>> ListMovieFeedbackByTitleAsync(
            CancellationToken cancellationToken)
        {
            var values = new Dictionary<string, (bool IsWatched, int Review)>(StringComparer.Ordinal);
            await using var command = await CreateCommandAsync(
                "SELECT title, is_watched, review FROM movies",
                cancellationToken);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                values[reader.GetString(0)] = (reader.GetBoolean(1), reader.GetInt32(2));
            }

            return values;
        }

        public async Task<Dictionary<string, int>> ListMovieReviewsByTitleAsync(CancellationToken cancellationToken)
        {
            var values = new Dictionary<string, int>(StringComparer.Ordinal);
            await using var command = await CreateCommandAsync(
                "SELECT title, review FROM movies",
                cancellationToken);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                values[reader.GetString(0)] = reader.GetInt32(1);
            }

            return values;
        }

        public async Task<Dictionary<string, bool>> ListLegacyNotInterestedByTitleAsync(CancellationToken cancellationToken)
        {
            var values = new Dictionary<string, bool>(StringComparer.Ordinal);
            await using var command = await CreateCommandAsync(
                "SELECT title, is_not_interested FROM movies",
                cancellationToken);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                values[reader.GetString(0)] = reader.GetBoolean(1);
            }

            return values;
        }

        public async Task<List<LegacyMovie>> ListLegacyMoviesAsync(CancellationToken cancellationToken)
        {
            var values = new List<LegacyMovie>();
            await using var command = await CreateCommandAsync(
                """
                SELECT title, library_path, format, status
                FROM movies
                ORDER BY title
                """,
                cancellationToken);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                values.Add(new LegacyMovie(
                    reader.GetString(0),
                    reader.GetString(1),
                    reader.GetString(2),
                    reader.GetInt32(3)));
            }

            return values;
        }

        public Task<List<string>> ListPrimaryKeyColumnsAsync(string table, CancellationToken cancellationToken) =>
            QueryStringsAsync(
                $"""
                SELECT kcu.column_name
                FROM information_schema.table_constraints AS tc
                JOIN information_schema.key_column_usage AS kcu
                  ON tc.constraint_name = kcu.constraint_name
                 AND tc.table_schema = kcu.table_schema
                WHERE tc.constraint_type = 'PRIMARY KEY'
                  AND tc.table_schema = 'public'
                  AND tc.table_name = '{table}'
                ORDER BY kcu.ordinal_position
                """,
                cancellationToken);

        public Task<List<string>> ListMovieIndexesAsync(CancellationToken cancellationToken) =>
            ListTableIndexesAsync("movies", cancellationToken);

        public async Task<string> ListMovieColumnCollationAsync(
            string column,
            CancellationToken cancellationToken) =>
            (await QueryStringsAsync(
                $"""
                SELECT COALESCE((SELECT coll.collname FROM pg_collation AS coll
                                 WHERE coll.oid = attribute.attcollation), '')
                FROM pg_attribute AS attribute
                JOIN pg_class AS relation ON relation.oid = attribute.attrelid
                JOIN pg_namespace AS space ON space.oid = relation.relnamespace
                WHERE space.nspname = 'public' AND relation.relname = 'movies'
                  AND attribute.attname = '{column}' AND attribute.attnum > 0
                  AND NOT attribute.attisdropped
                """,
                cancellationToken)).Single();

        public Task<List<string>> ListTableIndexesAsync(string table, CancellationToken cancellationToken) =>
            QueryStringsAsync(
                $"""
                SELECT indexdef
                FROM pg_indexes
                WHERE schemaname = 'public' AND tablename = '{table}'
                """,
                cancellationToken);

        public async Task<List<(string Column, string DataType, bool IsNullable, bool IsIdentity)>>
            ListColumnDetailsAsync(string table, CancellationToken cancellationToken)
        {
            var values = new List<(string Column, string DataType, bool IsNullable, bool IsIdentity)>();
            await using var command = await CreateCommandAsync(
                $"""
                SELECT column_name, data_type, is_nullable, is_identity
                FROM information_schema.columns
                WHERE table_schema = 'public' AND table_name = '{table}'
                """,
                cancellationToken);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                values.Add((
                    reader.GetString(0),
                    reader.GetString(1),
                    string.Equals(reader.GetString(2), "YES", StringComparison.Ordinal),
                    string.Equals(reader.GetString(3), "YES", StringComparison.Ordinal)));
            }

            return values;
        }

        public async Task<List<(string Column, string FormatType)>> ListColumnFormatTypesAsync(
            string table,
            CancellationToken cancellationToken)
        {
            var values = new List<(string Column, string FormatType)>();
            await using var command = await CreateCommandAsync(
                $"""
                SELECT attribute.attname, format_type(attribute.atttypid, attribute.atttypmod)
                FROM pg_attribute AS attribute
                JOIN pg_class AS relation ON relation.oid = attribute.attrelid
                JOIN pg_namespace AS space ON space.oid = relation.relnamespace
                WHERE space.nspname = 'public'
                  AND relation.relname = '{table}'
                  AND attribute.attnum > 0
                  AND NOT attribute.attisdropped
                ORDER BY attribute.attnum
                """,
                cancellationToken);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                values.Add((reader.GetString(0), reader.GetString(1)));
            }

            return values;
        }

        public async Task<List<(string Column, string ReferencedTable, string ReferencedColumn, string DeleteRule)>>
            ListForeignKeysAsync(string table, CancellationToken cancellationToken)
        {
            var values = new List<(string Column, string ReferencedTable, string ReferencedColumn, string DeleteRule)>();
            await using var command = await CreateCommandAsync(
                $"""
                SELECT kcu.column_name, ccu.table_name, ccu.column_name, rc.delete_rule
                FROM information_schema.referential_constraints AS rc
                JOIN information_schema.key_column_usage AS kcu
                  ON rc.constraint_name = kcu.constraint_name
                 AND rc.constraint_schema = kcu.constraint_schema
                JOIN information_schema.constraint_column_usage AS ccu
                  ON rc.unique_constraint_name = ccu.constraint_name
                 AND rc.unique_constraint_schema = ccu.constraint_schema
                WHERE kcu.table_schema = 'public' AND kcu.table_name = '{table}'
                ORDER BY kcu.ordinal_position
                """,
                cancellationToken);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                values.Add((
                    reader.GetString(0),
                    reader.GetString(1),
                    reader.GetString(2),
                    reader.GetString(3)));
            }

            return values;
        }

        private async Task<List<string>> QueryStringsAsync(string sql, CancellationToken cancellationToken)
        {
            var values = new List<string>();
            await using var command = await CreateCommandAsync(sql, cancellationToken);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                values.Add(reader.GetString(0));
            }

            return values;
        }

        private async Task<List<(string Left, string Right)>> QueryPairsAsync(
            string sql,
            CancellationToken cancellationToken)
        {
            var values = new List<(string Left, string Right)>();
            await using var command = await CreateCommandAsync(sql, cancellationToken);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                values.Add((reader.GetString(0), reader.GetString(1)));
            }

            return values;
        }

        private async Task<DbCommand> CreateCommandAsync(string sql, CancellationToken cancellationToken)
        {
            var connection = context.Database.GetDbConnection();
            if (connection.State != ConnectionState.Open)
            {
                await connection.OpenAsync(cancellationToken);
            }

            var command = connection.CreateCommand();
            command.CommandText = sql;
            return command;
        }
    }
}
