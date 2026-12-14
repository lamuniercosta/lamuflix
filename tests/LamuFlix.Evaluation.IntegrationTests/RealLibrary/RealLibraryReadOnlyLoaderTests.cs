using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Data.Common;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Library;
using LamuFlix.Core.Options;
using LamuFlix.Core.Ports;
using LamuFlix.Evaluation.RealLibrary;
using LamuFlix.Infrastructure.Persistence;
using LamuFlix.Infrastructure.Persistence.Records;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Pgvector;
using Testcontainers.PostgreSql;
using LibrarySortDirection = LamuFlix.Core.Library.SortDirection;

namespace LamuFlix.Evaluation.IntegrationTests.RealLibrary;

public sealed class RealLibraryReadOnlyLoaderTests : IAsyncLifetime
{
    private const string Image =
        "pgvector/pgvector:0.8.7-pg17@sha256:ac08538c6f8b9904c33c8224c5e5706dbe760aca29db1d096972b4052c22a75d";

    private PostgreSqlContainer? container;

    public async ValueTask InitializeAsync()
    {
        container = new PostgreSqlBuilder(Image).Build();
        await container.StartAsync(TestContext.Current.CancellationToken);

        await using var db = OpenContext();
        await db.Database.MigrateAsync(TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        if (container is not null)
        {
            await container.DisposeAsync();
            container = null;
        }
    }

    [Fact]
    public async Task LoadAsync_reads_one_snapshot_without_tracking_or_writing()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        var watchedId = await SeedMovieAsync("Watched seed", isWatched: true, Review.Liked, ct);
        await SeedMovieAsync("Plain candidate", isWatched: false, Review.None, ct);
        await SeedLaunchAsync(watchedId, ct);

        var interceptor = new RecordingCommandInterceptor();

        // act
        await using var db = OpenContext(interceptor);
        var snapshot = await RealLibrarySnapshotLoader.LoadAsync(db, ct);

        // assert
        snapshot.Movies.Length.ShouldBe(2);
        db.ChangeTracker.Entries().ShouldBeEmpty();
        interceptor.WriteCommandCount.ShouldBe(0);
    }

    [Fact]
    public async Task LoadAsync_keeps_watched_review_and_launch_signals_for_the_profile()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        var likedId = await SeedMovieAsync("Liked seed", isWatched: true, Review.Liked, ct, "Drama");
        var launchOnlyId = await SeedMovieAsync("Launch only", isWatched: false, Review.None, ct, "Comedy");
        await SeedLaunchAsync(launchOnlyId, ct);

        // act
        await using var db = OpenContext();
        var snapshot = await RealLibrarySnapshotLoader.LoadAsync(db, ct);

        // assert
        var liked = snapshot.ProfileMovies.Single(movie => movie.MovieId == likedId);
        liked.IsWatched.ShouldBeTrue();
        liked.Review.ShouldBe(Review.Liked);
        liked.Genres.ShouldBe(["Drama"]);

        var launchOnly = snapshot.ProfileMovies.Single(movie => movie.MovieId == launchOnlyId);
        launchOnly.PlayedAt.Length.ShouldBe(1);
        launchOnly.IsWatched.ShouldBeFalse();
    }

    [Fact]
    public async Task LoadAsync_resolves_persisted_crowd_links_through_the_production_path()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        var firstId = await SeedMovieAsync("Crowd first", isWatched: false, Review.None, ct);
        var secondId = await SeedMovieAsync("Crowd second", isWatched: false, Review.None, ct);
        var thirdId = await SeedMovieAsync("Crowd third", isWatched: false, Review.None, ct);
        await SetTmdbIdAsync(firstId, 101, ct);
        await SetTmdbIdAsync(secondId, 202, ct);
        await SetTmdbIdAsync(thirdId, 303, ct);
        await SeedRecommendationAsync(firstId, 202, ct);
        await SeedRecommendationAsync(secondId, 202, ct);
        await SeedRecommendationAsync(secondId, 999, ct);

        // act
        await using var db = OpenContext();
        var snapshot = await RealLibrarySnapshotLoader.LoadAsync(db, ct);

        // assert
        snapshot.CrowdLinks.Count.ShouldBe(1);
        snapshot.CrowdLinks.IsLinked(firstId, secondId).ShouldBeTrue();
        snapshot.CrowdLinks.IsLinked(secondId, firstId).ShouldBeTrue();
        snapshot.CrowdLinks.IsLinked(secondId, secondId).ShouldBeFalse();
        snapshot.CrowdLinks.IsLinked(secondId, thirdId).ShouldBeFalse();
    }

    private LamuFlixDbContext OpenContext() => OpenContext(new NoopInterceptor());

    private LamuFlixDbContext OpenContext(DbCommandInterceptor interceptor)
    {
        var connectionString = container?.GetConnectionString()
            ?? throw new InvalidOperationException("The PostgreSQL container is not running.");

        return new LamuFlixDbContext(
            new DbContextOptionsBuilder<LamuFlixDbContext>()
                .UseNpgsql(connectionString, npgsql => npgsql.UseVector())
                .AddInterceptors(interceptor)
                .Options);
    }

    private async Task<MovieId> SeedMovieAsync(
        string title,
        bool isWatched,
        Review review,
        CancellationToken ct,
        params string[] genres)
    {
        await using var db = OpenContext();
        var record = new MovieRecord
        {
            Title = title,
            LibraryPath = new LibraryPath($"C:/library/{Guid.NewGuid():N}.mkv"),
            Format = new MediaFormat("mkv"),
            IsWatched = isWatched,
            Review = review,
            Status = EnrichmentStatus.Enriched,
            MetadataTitle = title,
        };

        foreach (var genre in genres)
        {
            record.Genres.Add(new GenreRecord { Name = genre });
        }

        db.Movies.Add(record);
        await db.SaveChangesAsync(ct);

        return record.Id ?? throw new InvalidOperationException("The database did not assign a movie id.");
    }

    private async Task SetTmdbIdAsync(MovieId movieId, int tmdbId, CancellationToken ct)
    {
        await using var db = OpenContext();
        var record = await db.Movies.SingleAsync(movie => movie.Id == movieId, ct);
        record.TmdbId = tmdbId;
        await db.SaveChangesAsync(ct);
    }

    private async Task SeedRecommendationAsync(MovieId sourceId, int recommendedTmdbId, CancellationToken ct)
    {
        await using var db = OpenContext();
        db.Set<MovieRecommendationRecord>().Add(new MovieRecommendationRecord
        {
            SourceMovieId = sourceId,
            RecommendedTmdbId = recommendedTmdbId,
        });
        await db.SaveChangesAsync(ct);
    }

    private async Task SeedLaunchAsync(MovieId movieId, CancellationToken ct)
    {
        await using var db = OpenContext();
        db.PlaybackEvents.Add(new PlaybackEventRecord
        {
            MovieId = movieId,
            PlayedAt = new DateTimeOffset(2026, 9, 1, 20, 0, 0, TimeSpan.Zero),
        });
        await db.SaveChangesAsync(ct);
    }

    private sealed class NoopInterceptor : DbCommandInterceptor;

    private sealed class RecordingCommandInterceptor : DbCommandInterceptor
    {
        private int writeCommandCount;

        public int WriteCommandCount => writeCommandCount;

        public void Reset() => writeCommandCount = 0;

        public override InterceptionResult<DbDataReader> ReaderExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result)
        {
            CountIfWrite(command);
            return result;
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            CountIfWrite(command);
            return ValueTask.FromResult(result);
        }

        public override InterceptionResult<int> NonQueryExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result)
        {
            writeCommandCount++;
            return result;
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            writeCommandCount++;
            return ValueTask.FromResult(result);
        }

        private void CountIfWrite(DbCommand command)
        {
            var text = command.CommandText.AsSpan().TrimStart();
            if (!text.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase)
                && !text.StartsWith("WITH", StringComparison.OrdinalIgnoreCase))
            {
                writeCommandCount++;
            }
        }
    }
}
