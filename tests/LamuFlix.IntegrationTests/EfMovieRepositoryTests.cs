using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Enrichment;
using LamuFlix.Core.Options;
using LamuFlix.Core.Ports;
using LamuFlix.Infrastructure.Persistence;
using LamuFlix.Infrastructure.Persistence.Records;
using LamuFlix.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;
using Shouldly;
using Xunit;

namespace LamuFlix.IntegrationTests;

public sealed class EfMovieRepositoryTests(PostgresFixture fixture) : IAsyncLifetime, IClassFixture<PostgresFixture>
{
    private static readonly DateTimeOffset Now = new(2026, 9, 30, 12, 0, 0, TimeSpan.Zero);

    private static readonly string[] AssociationTables =
    [
        "movie_actors",
        "movie_directors",
        "movie_genres",
        "movie_writers",
        "movie_keywords",
        "movie_tmdb_cast",
    ];

    public async ValueTask InitializeAsync() => await fixture.ResetAsync(TestContext.Current.CancellationToken);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task AddAndGet_RoundTripAggregateAndReturnIdentityMappedInstance()
    {
        TestContext.Current.TestOutputHelper?.WriteLine($"[postgres-container-id] {fixture.Container.Id}");
        await using var db = fixture.CreateMigratedContext();
        var repository = Repository(db);
        var id = await repository.NextIdentityAsync(TestContext.Current.CancellationToken);
        var metadata = new MovieMetadata(
            "Metadata title", "Synopsis", new ReleaseYear(2024, Now), new Runtime(121),
            new ImdbRating(8.1m), new ImdbId("tt1234567"));
        var movie = Movie.Rehydrate(
            id, "Library title", new LibraryPath("C:/library/movie.mkv"), new MediaFormat("mkv"),
            true, metadata, EnrichmentStatus.Failed, Now.AddDays(-1), 2,
            EnrichmentFailureCategory.RateLimited, Now.AddHours(-1));

        await repository.AddAsync(movie, TestContext.Current.CancellationToken);
        await repository.SaveChangesAsync(TestContext.Current.CancellationToken);

        (await repository.GetAsync(id, TestContext.Current.CancellationToken)).ShouldBeSameAs(movie);
        await using var read = OpenSibling(db);
        var loaded = await Repository(read).GetAsync(id, TestContext.Current.CancellationToken);
        loaded.ShouldNotBeNull();
        loaded.Id.ShouldBe(id);
        loaded.Title.ShouldBe(movie.Title);
        loaded.Path.ShouldBe(movie.Path);
        loaded.Format.ShouldBe(movie.Format);
        loaded.IsInWatchlist.ShouldBeTrue();
        loaded.Metadata.ShouldBe(metadata);
        loaded.Status.ShouldBe(EnrichmentStatus.Failed);
        loaded.EnrichedAt.ShouldBe(Now.AddDays(-1));
        loaded.EnrichmentAttempts.ShouldBe(2);
        loaded.LastFailureCategory.ShouldBe(EnrichmentFailureCategory.RateLimited);
        loaded.LastAttemptAt.ShouldBe(Now.AddHours(-1));
    }

    [Fact]
    public async Task GetAsync_DenseAssociations_LoadsEveryCollectionWithoutFanningThemIntoOneJoin()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        await using var seed = fixture.CreateMigratedContext();
        seed.Collections.Add(new CollectionRecord { Id = 900, Name = "Franchise 900" });
        var record = new MovieRecord
        {
            Id = new MovieId(1),
            Title = "Dense",
            LibraryPath = new LibraryPath("C:/library/dense.mkv"),
            Format = new MediaFormat("mkv"),
            Status = EnrichmentStatus.Enriched,
            MetadataTitle = "Dense",
            CollectionId = 900
        };
        record.Directors.Add(new DirectorRecord { Name = "Director One" });
        record.Directors.Add(new DirectorRecord { Name = "Director Two" });
        record.Actors.Add(new ActorRecord { Name = "Actor One" });
        record.Actors.Add(new ActorRecord { Name = "Actor Two" });
        record.Actors.Add(new ActorRecord { Name = "Actor Three" });
        record.Genres.Add(new GenreRecord { Name = "Drama" });
        record.Genres.Add(new GenreRecord { Name = "War" });
        record.Genres.Add(new GenreRecord { Name = "History" });
        record.Writers.Add(new WriterRecord { Name = "Writer One" });
        record.Writers.Add(new WriterRecord { Name = "Writer Two" });
        record.Keywords.Add(new KeywordRecord { Id = 101, Name = "Heist" });
        record.Keywords.Add(new KeywordRecord { Id = 102, Name = "Noir" });
        record.Keywords.Add(new KeywordRecord { Id = 103, Name = "Caper" });
        record.Keywords.Add(new KeywordRecord { Id = 104, Name = "Betrayal" });
        record.FullCast.Add(new ActorRecord { Name = "Actor One" });
        record.FullCast.Add(new ActorRecord { Name = "Actor Two" });
        record.FullCast.Add(new ActorRecord { Name = "Actor Three" });
        record.FullCast.Add(new ActorRecord { Name = "Actor Four" });
        record.FullCast.Add(new ActorRecord { Name = "Actor Five" });
        seed.Movies.Add(record);
        await seed.SaveChangesAsync(ct);
        var interceptor = new ReaderCommandCaptureInterceptor();
        await using var db = OpenInstrumentedContext(fixture.ConnectionString, interceptor);

        // act
        var movie = await Repository(db).GetAsync(new MovieId(1), ct);

        // assert
        movie.ShouldNotBeNull();
        var metadata = movie.Metadata.ShouldNotBeNull();
        metadata.CollectionName.ShouldBe("Franchise 900");
        metadata.Directors.ShouldBe(["Director One", "Director Two"], ignoreOrder: true);
        metadata.Actors.ShouldBe(["Actor One", "Actor Two", "Actor Three"], ignoreOrder: true);
        metadata.Genres.ShouldBe(["Drama", "War", "History"], ignoreOrder: true);
        metadata.Writers.ShouldBe(["Writer One", "Writer Two"], ignoreOrder: true);
        var signals = metadata.Signals.ShouldNotBeNull();
        signals.Keywords.Select(keyword => keyword.Name).ShouldBe(["Caper", "Betrayal", "Heist", "Noir"], ignoreOrder: true);
        signals.FullCast.Order(StringComparer.Ordinal).ShouldBe(
            ["Actor Five", "Actor Four", "Actor One", "Actor Three", "Actor Two"]);
        interceptor.Commands.ShouldNotBeEmpty();
        interceptor.Commands.Max(AssociationJoins).ShouldBeLessThanOrEqualTo(1);
    }

    [Fact]
    public async Task GetAsync_AbsentId_ReturnsNull()
    {
        await using var db = fixture.CreateMigratedContext();
        var repository = Repository(db);
        var id = await repository.NextIdentityAsync(TestContext.Current.CancellationToken);
        (await repository.GetAsync(id, TestContext.Current.CancellationToken)).ShouldBeNull();
    }

    [Fact]
    public async Task AddAsync_NewMovie_StampsAddedAtFromTheClock()
    {
        // arrange
        var scannedAt = Now.AddMinutes(7);
        await using var db = fixture.CreateMigratedContext();
        var repository = Repository(db, scannedAt);
        var ct = TestContext.Current.CancellationToken;
        var id = await repository.NextIdentityAsync(ct);
        var movie = Movie.Create(id, "Scanned", new LibraryPath("C:/library/scanned.mkv"), new MediaFormat("mkv"));

        // act
        await repository.AddAsync(movie, ct);
        await repository.SaveChangesAsync(ct);

        // assert
        await using var verify = OpenSibling(db);
        var addedAt = await verify.Movies.AsNoTracking().Where(item => item.Id == id).Select(item => item.AddedAt)
            .SingleAsync(ct);
        addedAt.ShouldBe(scannedAt);
    }

    [Fact]
    public async Task SaveChanges_ExistingMovieUpdate_DoesNotRestampAddedAt()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        await using var db = fixture.CreateMigratedContext();
        var (_, movie) = await SeedPendingMovieAsync(db, "Added once", "added-once");
        var laterRepository = Repository(db, Now.AddDays(3));
        var loaded = await laterRepository.GetAsync(movie.Id, ct);
        loaded.ShouldNotBeNull();
        loaded.AddToWatchlist();

        // act
        await laterRepository.SaveChangesAsync(ct);

        // assert
        await using var verify = OpenSibling(db);
        var record = await verify.Movies.AsNoTracking().SingleAsync(item => item.Id == movie.Id, ct);
        record.AddedAt.ShouldBe(Now);
    }

    [Fact]
    public async Task AddAsync_DuplicateId_ThrowsInvalidOperationException()
    {
        await using var db = fixture.CreateMigratedContext();
        var repository = Repository(db);
        var id = await repository.NextIdentityAsync(TestContext.Current.CancellationToken);
        var movie = Movie.Create(id, "Movie", new LibraryPath("C:/library/movie.mkv"), new MediaFormat("mkv"));
        await repository.AddAsync(movie, TestContext.Current.CancellationToken);
        await Should.ThrowAsync<InvalidOperationException>(() =>
            repository.AddAsync(movie, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task SaveChanges_PreservesRecordOnlyData_AndPersistsDomainTransitions()
    {
        await using var db = fixture.CreateMigratedContext();
        var id = await Repository(db).NextIdentityAsync(TestContext.Current.CancellationToken);
        var record = new MovieRecord
        {
            Id = id,
            Title = "Library title",
            LibraryPath = new LibraryPath("C:/library/preserve.mkv"),
            Format = new MediaFormat("mkv"),
            Status = EnrichmentStatus.Pending,
            RottenTomatoesRating = 91,
            MetaScore = 82,
            PosterUrl = "https://example.test/poster.jpg",
        };
        record.Actors.Add(new ActorRecord { Name = "Ada Actor" });
        record.Directors.Add(new DirectorRecord { Name = "Dana Director" });
        record.Genres.Add(new GenreRecord { Name = "Drama" });
        db.Movies.Add(record);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var repository = Repository(db);
        var movie = await repository.GetAsync(id, TestContext.Current.CancellationToken);
        movie.ShouldNotBeNull();
        movie.MarkEnriched(
            new MovieMetadata(
                "Metadata", "Plot", runtime: new Runtime(98), metaScore: 82,
                directors: ["Dana Director"], actors: ["Ada Actor"], genres: ["Drama"]),
            Now);
        await repository.SaveChangesAsync(TestContext.Current.CancellationToken);
        movie.AddToWatchlist();
        await repository.SaveChangesAsync(TestContext.Current.CancellationToken);

        await using var verify = OpenSibling(db);
        var loaded = await verify.Movies.Include(item => item.Actors).Include(item => item.Directors)
            .Include(item => item.Genres).Include(item => item.Writers)
            .SingleAsync(item => item.Id == id, TestContext.Current.CancellationToken);
        loaded.Status.ShouldBe(EnrichmentStatus.Enriched);
        loaded.IsInWatchlist.ShouldBeTrue();
        loaded.RottenTomatoesRating.ShouldBe((short)91);
        loaded.MetaScore.ShouldBe((short)82);
        loaded.PosterUrl.ShouldBeNull();
        loaded.Plot.ShouldBe("Plot");
        loaded.Actors.ShouldContain(actor => actor.Name == "Ada Actor");
        loaded.Directors.ShouldContain(director => director.Name == "Dana Director");
        loaded.Genres.ShouldContain(genre => genre.Name == "Drama");
        loaded.Writers.ShouldBeEmpty();
    }

    [Fact]
    public async Task AddAndGet_EnrichedMetadataWithPoster_PersistsEveryMetadataField()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = fixture.CreateMigratedContext();
        var repository = Repository(db);
        var id = await repository.NextIdentityAsync(ct);
        var metadata = Metadata("Full metadata", "https://example.test/full.jpg");
        var movie = Movie.Rehydrate(
            id, "Library title", new LibraryPath("C:/library/full.mkv"), new MediaFormat("mkv"),
            false, metadata, EnrichmentStatus.Enriched, Now.AddDays(-1), 1, null, Now.AddHours(-1));

        await repository.AddAsync(movie, ct);
        await repository.SaveChangesAsync(ct);

        await using var read = OpenSibling(db);
        var loaded = await Repository(read).GetAsync(id, ct);
        loaded.ShouldNotBeNull();
        loaded.Metadata.ShouldBe(metadata);

        var record = await read.Movies.AsNoTracking().SingleAsync(item => item.Id == id, ct);
        record.MetadataTitle.ShouldBe("Full metadata");
        record.Plot.ShouldBe("Synopsis");
        record.ReleaseYear.ShouldNotBeNull().Value.ShouldBe(2024);
        record.RuntimeMinutes.ShouldNotBeNull().Minutes.ShouldBe(121);
        record.ImdbRating.ShouldNotBeNull().Value.ShouldBe(8.1m);
        record.ImdbId.ShouldNotBeNull().Value.ShouldBe("tt1234567");
        record.PosterUrl.ShouldBe("https://example.test/full.jpg");
    }

    [Fact]
    public async Task SaveChanges_MetadataPosterUpdate_PersistsTheStoredPoster()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = fixture.CreateMigratedContext();
        var (repository, movie) = await SeedPendingMovieAsync(db, "Poster update", "poster-update");

        movie.MarkEnriched(Metadata("Version one", "https://example.test/v1.jpg"), Now);
        await repository.SaveChangesAsync(ct);

        await using var verify = OpenSibling(db);
        var record = await verify.Movies.AsNoTracking().SingleAsync(item => item.Id == movie.Id, ct);
        record.PosterUrl.ShouldBe("https://example.test/v1.jpg");
        record.MetadataTitle.ShouldBe("Version one");
    }

    [Fact]
    public async Task SaveChanges_PosterOnlyReplacement_PersistsTheNewPoster()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = fixture.CreateMigratedContext();
        var (repository, movie) = await SeedPendingMovieAsync(db, "Poster replacement", "poster-replacement");
        movie.MarkEnriched(Metadata("Shared title", "https://example.test/old.jpg"), Now);
        await repository.SaveChangesAsync(ct);

        movie.RequestEnrichment();
        movie.MarkEnriched(Metadata("Shared title", "https://example.test/new.jpg"), Now.AddMinutes(1));
        await repository.SaveChangesAsync(ct);

        await using var verify = OpenSibling(db);
        var record = await verify.Movies.AsNoTracking().SingleAsync(item => item.Id == movie.Id, ct);
        record.PosterUrl.ShouldBe("https://example.test/new.jpg");
    }

    [Fact]
    public async Task SaveChanges_ReEnrichmentWithoutPoster_ReplacesStoredPosterWithNull()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = fixture.CreateMigratedContext();
        var (repository, movie) = await SeedPendingMovieAsync(db, "Null replacement", "null-replacement");
        movie.MarkEnriched(Metadata("Shared title", "https://example.test/old.jpg"), Now);
        await repository.SaveChangesAsync(ct);

        movie.RequestEnrichment();
        movie.MarkEnriched(Metadata("Shared title", null), Now.AddMinutes(1));
        await repository.SaveChangesAsync(ct);

        await using var verify = OpenSibling(db);
        var record = await verify.Movies.AsNoTracking().SingleAsync(item => item.Id == movie.Id, ct);
        record.PosterUrl.ShouldBeNull();
    }

    [Fact]
    public async Task SaveChanges_UnrelatedUpdate_KeepsTheStoredPoster()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = fixture.CreateMigratedContext();
        var (repository, movie) = await SeedPendingMovieAsync(db, "Poster preserved", "poster-preserved");
        movie.MarkEnriched(Metadata("Shared title", "https://example.test/kept.jpg"), Now);
        await repository.SaveChangesAsync(ct);

        var loaded = await repository.GetAsync(movie.Id, ct);
        loaded.ShouldNotBeNull();
        loaded.AddToWatchlist();
        await repository.SaveChangesAsync(ct);

        await using var verify = OpenSibling(db);
        var record = await verify.Movies.AsNoTracking().SingleAsync(item => item.Id == movie.Id, ct);
        record.PosterUrl.ShouldBe("https://example.test/kept.jpg");
        record.IsInWatchlist.ShouldBeTrue();
    }

    [Fact]
    public async Task ClearMetadata_PersistedPoster_ClearsEveryMetadataFieldAndPreservesUnrelatedState()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = fixture.CreateMigratedContext();
        var (repository, movie) = await SeedPendingMovieAsync(db, "Clearable", "clearable");
        movie.MarkEnriched(Metadata("Clearable metadata", "https://example.test/clear.jpg"), Now);
        await repository.SaveChangesAsync(ct);

        await using (var seeded = OpenSibling(db))
        {
            var record = await seeded.Movies.AsNoTracking().SingleAsync(item => item.Id == movie.Id, ct);
            record.PosterUrl.ShouldBe("https://example.test/clear.jpg");
            record.MetadataTitle.ShouldBe("Clearable metadata");
        }

        var loaded = await repository.GetAsync(movie.Id, ct);
        loaded.ShouldNotBeNull();
        loaded.ClearMetadata();
        await repository.SaveChangesAsync(ct);

        await using var verify = OpenSibling(db);
        var cleared = await verify.Movies.AsNoTracking().SingleAsync(item => item.Id == movie.Id, ct);
        cleared.MetadataTitle.ShouldBeNull();
        cleared.Plot.ShouldBeNull();
        cleared.ReleaseYear.ShouldBeNull();
        cleared.RuntimeMinutes.ShouldBeNull();
        cleared.ImdbRating.ShouldBeNull();
        cleared.ImdbId.ShouldBeNull();
        cleared.PosterUrl.ShouldBeNull();
        cleared.Status.ShouldBe(EnrichmentStatus.Enriched);
        cleared.EnrichedAt.ShouldBe(Now);
        cleared.EnrichmentAttempts.ShouldBe(0);
        cleared.LastAttemptAt.ShouldBe(Now);
        cleared.IsInWatchlist.ShouldBeFalse();
        cleared.Title.ShouldBe("Clearable");
        cleared.LibraryPath.Value.ShouldBe("C:/library/clearable.mkv");
    }

    [Fact]
    public async Task TryClaim_ExpiredLeasePersistsAndSequentialDoubleClaimDoesNotIncrementTwice()
    {
        await using var db = fixture.CreateMigratedContext();
        var repository = Repository(db, Now);
        var movie = Movie.Create(
            await repository.NextIdentityAsync(TestContext.Current.CancellationToken),
            "Claimable", new LibraryPath("C:/library/claimable.mkv"), new MediaFormat("mkv"));
        await repository.AddAsync(movie, TestContext.Current.CancellationToken);
        await repository.SaveChangesAsync(TestContext.Current.CancellationToken);

        (await repository.TryClaimForEnrichmentAsync(movie.Id, TestContext.Current.CancellationToken)).ShouldBeTrue();
        (await repository.TryClaimForEnrichmentAsync(movie.Id, TestContext.Current.CancellationToken)).ShouldBeFalse();

        await using var verify = OpenSibling(db);
        var record = await verify.Movies.SingleAsync(item => item.Id == movie.Id, TestContext.Current.CancellationToken);
        record.EnrichmentAttempts.ShouldBe(1);
        record.LastAttemptAt.ShouldBe(Now);
    }

    [Fact]
    public async Task TryClaim_RejectsMissingTerminalUnexpiredAndBoundaryCases()
    {
        await using var db = fixture.CreateMigratedContext();
        var repository = Repository(db, Now);
        var absentId = await repository.NextIdentityAsync(TestContext.Current.CancellationToken);
        var enrichedId = await repository.NextIdentityAsync(TestContext.Current.CancellationToken);
        var notFoundId = await repository.NextIdentityAsync(TestContext.Current.CancellationToken);
        var failedId = await repository.NextIdentityAsync(TestContext.Current.CancellationToken);
        var unexpiredId = await repository.NextIdentityAsync(TestContext.Current.CancellationToken);
        var boundaryId = await repository.NextIdentityAsync(TestContext.Current.CancellationToken);
        var expiredId = await repository.NextIdentityAsync(TestContext.Current.CancellationToken);
        db.Movies.AddRange(
            CreateRecord(enrichedId, EnrichmentStatus.Enriched, null),
            CreateRecord(notFoundId, EnrichmentStatus.NotFound, null),
            CreateRecord(failedId, EnrichmentStatus.Failed, null),
            CreateRecord(unexpiredId, EnrichmentStatus.Pending, Now.AddMinutes(-1)),
            CreateRecord(boundaryId, EnrichmentStatus.Pending, Now.AddMinutes(-5)),
            CreateRecord(expiredId, EnrichmentStatus.Pending, Now.AddMinutes(-5).AddMicroseconds(-1)));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        (await repository.TryClaimForEnrichmentAsync(absentId, TestContext.Current.CancellationToken)).ShouldBeFalse();
        (await repository.TryClaimForEnrichmentAsync(enrichedId, TestContext.Current.CancellationToken)).ShouldBeFalse();
        (await repository.TryClaimForEnrichmentAsync(notFoundId, TestContext.Current.CancellationToken)).ShouldBeFalse();
        (await repository.TryClaimForEnrichmentAsync(failedId, TestContext.Current.CancellationToken)).ShouldBeFalse();
        (await repository.TryClaimForEnrichmentAsync(unexpiredId, TestContext.Current.CancellationToken)).ShouldBeFalse();
        (await repository.TryClaimForEnrichmentAsync(boundaryId, TestContext.Current.CancellationToken)).ShouldBeFalse();
        (await repository.TryClaimForEnrichmentAsync(expiredId, TestContext.Current.CancellationToken)).ShouldBeTrue();

        var expired = await db.Movies.AsNoTracking()
            .SingleAsync(movie => movie.Id == expiredId, TestContext.Current.CancellationToken);
        expired.EnrichmentAttempts.ShouldBe(1);
        expired.LastAttemptAt.ShouldBe(Now);
    }

    [Fact]
    public async Task TryClaim_ClaimStateSurvivesWatchlistAndMarkSaves()
    {
        await using var db = fixture.CreateMigratedContext();
        var repository = Repository(db, Now);
        var movie = Movie.Create(
            await repository.NextIdentityAsync(TestContext.Current.CancellationToken),
            "Claim seam", new LibraryPath("C:/library/seam.mkv"), new MediaFormat("mkv"));
        await repository.AddAsync(movie, TestContext.Current.CancellationToken);
        await repository.SaveChangesAsync(TestContext.Current.CancellationToken);
        var loaded = await repository.GetAsync(movie.Id, TestContext.Current.CancellationToken);
        loaded.ShouldNotBeNull();

        (await repository.TryClaimForEnrichmentAsync(movie.Id, TestContext.Current.CancellationToken)).ShouldBeTrue();
        loaded.AddToWatchlist();
        await repository.SaveChangesAsync(TestContext.Current.CancellationToken);

        await using (var seam = OpenSibling(db))
        {
            var claimed = await seam.Movies.SingleAsync(item => item.Id == movie.Id, TestContext.Current.CancellationToken);
            claimed.LastAttemptAt.ShouldBe(Now);
            claimed.EnrichmentAttempts.ShouldBe(1);
            claimed.IsInWatchlist.ShouldBeTrue();
        }

        loaded.MarkEnriched(new MovieMetadata("Enriched"), Now.AddMinutes(1));
        await repository.SaveChangesAsync(TestContext.Current.CancellationToken);

        await using var verify = OpenSibling(db);
        var record = await verify.Movies.SingleAsync(item => item.Id == movie.Id, TestContext.Current.CancellationToken);
        record.EnrichmentAttempts.ShouldBe(1);
        record.LastAttemptAt.ShouldBe(Now.AddMinutes(1));
        record.IsInWatchlist.ShouldBeTrue();
        record.Status.ShouldBe(EnrichmentStatus.Enriched);
    }

    [Fact]
    public async Task TryClaim_FromPersistedNonZeroCount_IncrementsExactlyOnce()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = fixture.CreateMigratedContext();
        var repository = Repository(db, Now);
        var id = await repository.NextIdentityAsync(ct);
        await SeedAsync(id, EnrichmentStatus.Pending, 3, null);

        (await repository.TryClaimForEnrichmentAsync(id, ct)).ShouldBeTrue();

        await using var verify = OpenSibling(db);
        var record = await verify.Movies.SingleAsync(item => item.Id == id, ct);
        record.EnrichmentAttempts.ShouldBe(4);
        record.LastAttemptAt.ShouldBe(Now);
    }

    [Fact]
    public async Task TryClaimThenOutcome_FreshAggregateSuccess_PersistsClaimedCountOnly() =>
        await AssertFreshAggregateOutcomePersistsClaimedCount(Outcome.Success);

    [Fact]
    public async Task TryClaimThenOutcome_FreshAggregateNotFound_PersistsClaimedCountOnly() =>
        await AssertFreshAggregateOutcomePersistsClaimedCount(Outcome.NotFound);

    [Fact]
    public async Task TryClaimThenOutcome_FreshAggregateTerminalFailure_PersistsClaimedCountOnly() =>
        await AssertFreshAggregateOutcomePersistsClaimedCount(Outcome.TerminalFailure);

    [Fact]
    public async Task TryClaimThenOutcome_PreloadedAggregateSuccess_PersistsClaimedCountOnly() =>
        await AssertPreloadedAggregateOutcomePersistsClaimedCount(Outcome.Success);

    [Fact]
    public async Task TryClaimThenOutcome_PreloadedAggregateNotFound_PersistsClaimedCountOnly() =>
        await AssertPreloadedAggregateOutcomePersistsClaimedCount(Outcome.NotFound);

    [Fact]
    public async Task TryClaimThenOutcome_PreloadedAggregateTerminalFailure_PersistsClaimedCountOnly() =>
        await AssertPreloadedAggregateOutcomePersistsClaimedCount(Outcome.TerminalFailure);

    private async Task AssertFreshAggregateOutcomePersistsClaimedCount(Outcome outcome)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = fixture.CreateMigratedContext();
        var repository = Repository(db, Now);
        var id = await repository.NextIdentityAsync(ct);
        await SeedAsync(id, EnrichmentStatus.Pending, 3, null);

        (await repository.TryClaimForEnrichmentAsync(id, ct)).ShouldBeTrue();

        var movie = await repository.GetAsync(id, ct);
        movie.ShouldNotBeNull();
        movie.EnrichmentAttempts.ShouldBe(4);
        ApplyOutcome(movie, outcome);
        await repository.SaveChangesAsync(ct);

        await using var verify = OpenSibling(db);
        var record = await verify.Movies.SingleAsync(item => item.Id == id, ct);
        record.EnrichmentAttempts.ShouldBe(4);
        record.Status.ShouldBe(StatusOf(outcome));
        record.LastAttemptAt.ShouldBe(Now.AddMinutes(1));
    }

    private async Task AssertPreloadedAggregateOutcomePersistsClaimedCount(Outcome outcome)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = fixture.CreateMigratedContext();
        var repository = Repository(db, Now);
        var id = await repository.NextIdentityAsync(ct);
        await SeedAsync(id, EnrichmentStatus.Pending, 3, null);

        var movie = await repository.GetAsync(id, ct);
        movie.ShouldNotBeNull();
        movie.EnrichmentAttempts.ShouldBe(3);

        (await repository.TryClaimForEnrichmentAsync(id, ct)).ShouldBeTrue();

        ApplyOutcome(movie, outcome);
        await repository.SaveChangesAsync(ct);

        await using var verify = OpenSibling(db);
        var record = await verify.Movies.SingleAsync(item => item.Id == id, ct);
        record.EnrichmentAttempts.ShouldBe(4);
        record.Status.ShouldBe(StatusOf(outcome));
    }

    [Fact]
    public async Task TryClaimThenWatchlistSave_PreservesClaimedCountExactly()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = fixture.CreateMigratedContext();
        var repository = Repository(db, Now);
        var id = await repository.NextIdentityAsync(ct);
        await SeedAsync(id, EnrichmentStatus.Pending, 3, null);

        var movie = await repository.GetAsync(id, ct);
        movie.ShouldNotBeNull();
        (await repository.TryClaimForEnrichmentAsync(id, ct)).ShouldBeTrue();
        movie.AddToWatchlist();
        await repository.SaveChangesAsync(ct);

        await using var verify = OpenSibling(db);
        var record = await verify.Movies.SingleAsync(item => item.Id == id, ct);
        record.EnrichmentAttempts.ShouldBe(4);
        record.IsInWatchlist.ShouldBeTrue();
        record.Status.ShouldBe(EnrichmentStatus.Pending);
        record.LastAttemptAt.ShouldBe(Now);
    }

    [Fact]
    public async Task TryClaim_RefusedDoubleAndLosingClaims_AddZeroBeyondTheWinningClaim()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = fixture.CreateMigratedContext();
        var repository = Repository(db, Now);
        var claimableId = await repository.NextIdentityAsync(ct);
        var terminalId = await repository.NextIdentityAsync(ct);
        var absentId = await repository.NextIdentityAsync(ct);
        await SeedAsync(claimableId, EnrichmentStatus.Pending, 3, null);
        await SeedAsync(terminalId, EnrichmentStatus.Enriched, 5, Now.AddDays(-1));

        (await repository.TryClaimForEnrichmentAsync(claimableId, ct)).ShouldBeTrue();
        (await repository.TryClaimForEnrichmentAsync(claimableId, ct)).ShouldBeFalse();
        (await repository.TryClaimForEnrichmentAsync(terminalId, ct)).ShouldBeFalse();
        (await repository.TryClaimForEnrichmentAsync(absentId, ct)).ShouldBeFalse();

        await using (var secondClaimer = OpenSibling(db))
        {
            var other = Repository(secondClaimer, Now);
            (await other.TryClaimForEnrichmentAsync(claimableId, ct)).ShouldBeFalse();
        }

        await using var verify = OpenSibling(db);
        var winner = await verify.Movies.SingleAsync(item => item.Id == claimableId, ct);
        winner.EnrichmentAttempts.ShouldBe(4);
        var terminal = await verify.Movies.SingleAsync(item => item.Id == terminalId, ct);
        terminal.EnrichmentAttempts.ShouldBe(5);
    }

    [Fact]
    public async Task RetryDecision_WithoutOutcomeLeavesCountNextClaimAddsOneFinalOutcomeAddsNothing()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = fixture.CreateMigratedContext();
        var clock = new LeaseClock(Now);
        var repository = RepositoryAt(db, clock);
        var id = await repository.NextIdentityAsync(ct);
        await SeedAsync(id, EnrichmentStatus.Pending, 2, null);

        (await repository.TryClaimForEnrichmentAsync(id, ct)).ShouldBeTrue();

        await using (var afterFirstClaim = OpenSibling(db))
        {
            var firstClaim = await afterFirstClaim.Movies.SingleAsync(item => item.Id == id, ct);
            firstClaim.EnrichmentAttempts.ShouldBe(3);
        }

        clock.Advance(TimeSpan.FromMinutes(10));
        (await repository.TryClaimForEnrichmentAsync(id, ct)).ShouldBeTrue();

        var movie = await repository.GetAsync(id, ct);
        movie.ShouldNotBeNull();
        movie.EnrichmentAttempts.ShouldBe(4);
        movie.MarkNotFound(Now.AddMinutes(20));
        await repository.SaveChangesAsync(ct);

        await using var verify = OpenSibling(db);
        var record = await verify.Movies.SingleAsync(item => item.Id == id, ct);
        record.EnrichmentAttempts.ShouldBe(4);
        record.Status.ShouldBe(EnrichmentStatus.NotFound);
    }

    [Fact]
    public async Task ManualRetry_SavesAndStagesWireOneAtSameCountNextClaimAddsOneFinalOutcomeAddsNothing()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = fixture.CreateMigratedContext();
        var repository = Repository(db, Now);
        var id = await repository.NextIdentityAsync(ct);
        await SeedAsync(id, EnrichmentStatus.Failed, 3, Now.AddDays(-1));

        var handler = new RequestEnrichmentCommandHandler(repository, new EfEnrichmentOutbox(db, TimeProvider.System));
        await handler.HandleAsync(new RequestEnrichmentCommand(id), ct);

        var staged = await db.OutboxMessages.AsNoTracking().SingleAsync(ct);
        staged.ProcessedAt.ShouldBeNull();
        var wire = JsonSerializer.Deserialize<EnrichmentRequested>(
            staged.Payload,
            new JsonSerializerOptions(JsonSerializerDefaults.Web));
        wire.ShouldNotBeNull().ShouldBe(new EnrichmentRequested(id, 1));

        await using (var afterRequest = OpenSibling(db))
        {
            var requested = await afterRequest.Movies.SingleAsync(item => item.Id == id, ct);
            requested.EnrichmentAttempts.ShouldBe(3);
            requested.Status.ShouldBe(EnrichmentStatus.Pending);
        }

        (await repository.TryClaimForEnrichmentAsync(id, ct)).ShouldBeTrue();

        var movie = await repository.GetAsync(id, ct);
        movie.ShouldNotBeNull();
        movie.MarkEnriched(new MovieMetadata("Recovered"), Now.AddMinutes(1));
        await repository.SaveChangesAsync(ct);

        await using var verify = OpenSibling(db);
        var record = await verify.Movies.SingleAsync(item => item.Id == id, ct);
        record.EnrichmentAttempts.ShouldBe(4);
        record.Status.ShouldBe(EnrichmentStatus.Enriched);
    }

    [Fact]
    public async Task RequeueAlone_EnqueuesWireOneWithoutChangingPersistedCount()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = fixture.CreateMigratedContext();
        var repository = Repository(db, Now);
        var id = await repository.NextIdentityAsync(ct);
        await SeedAsync(id, EnrichmentStatus.Pending, 3, null);

        var queue = new RecordingQueue();
        var handler = new RequeueStrandedMoviesCommandHandler(queue);
        (await handler.HandleAsync(new RequeueStrandedMoviesCommand([id]), ct)).ShouldBe(1);

        queue.Messages.Count.ShouldBe(1);
        queue.Messages[0].ShouldBe(new EnrichmentRequested(id, 1));

        await using var verify = OpenSibling(db);
        var record = await verify.Movies.SingleAsync(item => item.Id == id, ct);
        record.EnrichmentAttempts.ShouldBe(3);
        record.LastAttemptAt.ShouldBeNull();
    }

    [Fact]
    public async Task SaveChanges_FullSnapshot_FreshContextReloadReturnsCompleteSnapshot()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = fixture.CreateMigratedContext();
        var (repository, movie) = await SeedPendingMovieAsync(db, "Snapshot", "snapshot");
        var metadata = SnapshotMetadata(
            "Snapshot title", "tt0000001", ["Drama", "Thriller"], ["Dana Director"], ["Wanda Writer"], ["Ada Actor"], 66);

        movie.MarkEnriched(metadata, Now);
        await repository.SaveChangesAsync(ct);

        await using var read = OpenSibling(db);
        var loaded = await Repository(read).GetAsync(movie.Id, ct);
        loaded.ShouldNotBeNull();
        var restored = loaded.Metadata;
        restored.ShouldNotBeNull();
        restored.Synopsis.ShouldBe("Full synopsis");
        restored.MetaScore.ShouldBe((short)66);
        restored.Genres.OrderBy(genre => genre, StringComparer.Ordinal).ShouldBe(["Drama", "Thriller"]);
        restored.Directors.ShouldBe(["Dana Director"]);
        restored.Actors.ShouldBe(["Ada Actor"]);
        restored.Writers.ShouldBe(["Wanda Writer"]);

        (await read.Writers.Select(writer => writer.Name).ToArrayAsync(ct)).ShouldBe(["Wanda Writer"]);
        (await read.Movies.Where(item => item.Id == movie.Id).SelectMany(item => item.Writers).CountAsync(ct))
            .ShouldBe(1);
    }

    [Fact]
    public async Task SaveChanges_ReEnrichment_ReplacesAssociationsAndKeepsSharedLookups()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = fixture.CreateMigratedContext();
        var (repository, movie) = await SeedPendingMovieAsync(db, "Replace", "replace");
        movie.MarkEnriched(
            SnapshotMetadata("First", "tt0000002", ["Drama"], ["Old Director"], ["Old Writer"], ["Old Actor"], 50), Now);
        await repository.SaveChangesAsync(ct);

        movie.RequestEnrichment();
        movie.MarkEnriched(
            SnapshotMetadata("Second", "tt0000002", ["Comedy"], ["New Director"], ["New Writer"], ["New Actor"], 70),
            Now.AddMinutes(1));
        await repository.SaveChangesAsync(ct);

        await using var verify = OpenSibling(db);
        var record = await verify.Movies.AsNoTracking()
            .Include(item => item.Actors).Include(item => item.Directors)
            .Include(item => item.Genres).Include(item => item.Writers)
            .SingleAsync(item => item.Id == movie.Id, ct);
        record.MetaScore.ShouldBe((short)70);
        record.Writers.Select(writer => writer.Name).ShouldBe(["New Writer"]);
        record.Genres.Select(genre => genre.Name).ShouldBe(["Comedy"]);
        record.Directors.Select(director => director.Name).ShouldBe(["New Director"]);
        record.Actors.Select(actor => actor.Name).ShouldBe(["New Actor"]);

        (await verify.Writers.Select(writer => writer.Name).ToArrayAsync(ct)).ShouldBe(["Old Writer", "New Writer"], ignoreOrder: true);
        (await verify.Genres.Select(genre => genre.Name).ToArrayAsync(ct)).ShouldBe(["Drama", "Comedy"], ignoreOrder: true);
    }

    [Fact]
    public async Task SaveChanges_RepeatedSnapshotWithSameNames_DoesNotDuplicateRows()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = fixture.CreateMigratedContext();
        var (repository, movie) = await SeedPendingMovieAsync(db, "Idempotent", "idempotent");
        movie.MarkEnriched(
            SnapshotMetadata("First", "tt0000003", ["Drama"], ["Shared Director"], ["Shared Writer"], ["Shared Actor"], 60), Now);
        await repository.SaveChangesAsync(ct);

        movie.RequestEnrichment();
        movie.MarkEnriched(
            SnapshotMetadata("Second", "tt0000003", ["Drama"], ["Shared Director"], ["Shared Writer"], ["Shared Actor"], 61),
            Now.AddMinutes(1));
        await repository.SaveChangesAsync(ct);

        await using var verify = OpenSibling(db);
        (await verify.Genres.CountAsync(ct)).ShouldBe(1);
        (await verify.Directors.CountAsync(ct)).ShouldBe(1);
        (await verify.Writers.CountAsync(ct)).ShouldBe(1);
        (await verify.Actors.CountAsync(ct)).ShouldBe(1);
        (await verify.Movies.SelectMany(item => item.Genres).CountAsync(ct)).ShouldBe(1);
        (await verify.Movies.SelectMany(item => item.Writers).CountAsync(ct)).ShouldBe(1);
    }

    [Fact]
    public async Task SaveChanges_LookupReuse_KeepsStoredCasing()
    {
        var ct = TestContext.Current.CancellationToken;
        await using (var seed = fixture.CreateMigratedContext())
        {
            seed.Writers.Add(new WriterRecord { Name = "WANDA WRITER" });
            seed.Genres.Add(new GenreRecord { Name = "drama" });
            await seed.SaveChangesAsync(ct);
        }

        await using var db = fixture.CreateMigratedContext();
        var (repository, movie) = await SeedPendingMovieAsync(db, "Casing", "casing");
        movie.MarkEnriched(
            SnapshotMetadata("Casing", "tt0000004", ["Drama"], [], ["wanda writer"], [], 60), Now);
        await repository.SaveChangesAsync(ct);

        await using var verify = OpenSibling(db);
        (await verify.Writers.Select(writer => writer.Name).ToArrayAsync(ct)).ShouldBe(["WANDA WRITER"]);
        (await verify.Genres.Select(genre => genre.Name).ToArrayAsync(ct)).ShouldBe(["drama"]);
        var record = await verify.Movies.AsNoTracking().Include(item => item.Writers).Include(item => item.Genres)
            .SingleAsync(item => item.Id == movie.Id, ct);
        record.Writers.Select(writer => writer.Name).ShouldBe(["WANDA WRITER"]);
        record.Genres.Select(genre => genre.Name).ShouldBe(["drama"]);
    }

    [Fact]
    public async Task ClearMetadata_RemovesAssociationsAndKeepsSharedLookups()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = fixture.CreateMigratedContext();
        var (repository, movie) = await SeedPendingMovieAsync(db, "Clearable snapshot", "clearable-snapshot");
        movie.MarkEnriched(
            SnapshotMetadata("Clear", "tt0000005", ["Drama"], ["Dana Director"], ["Wanda Writer"], ["Ada Actor"], 60), Now);
        await repository.SaveChangesAsync(ct);

        var loaded = await repository.GetAsync(movie.Id, ct);
        loaded.ShouldNotBeNull();
        loaded.ClearMetadata();
        await repository.SaveChangesAsync(ct);

        await using var verify = OpenSibling(db);
        var record = await verify.Movies.AsNoTracking()
            .Include(item => item.Actors).Include(item => item.Directors)
            .Include(item => item.Genres).Include(item => item.Writers)
            .SingleAsync(item => item.Id == movie.Id, ct);
        record.MetadataTitle.ShouldBeNull();
        record.Plot.ShouldBeNull();
        record.MetaScore.ShouldBeNull();
        record.Actors.ShouldBeEmpty();
        record.Directors.ShouldBeEmpty();
        record.Genres.ShouldBeEmpty();
        record.Writers.ShouldBeEmpty();

        (await verify.Writers.CountAsync(ct)).ShouldBe(1);
        (await verify.Genres.CountAsync(ct)).ShouldBe(1);
        (await verify.Directors.CountAsync(ct)).ShouldBe(1);
        (await verify.Actors.CountAsync(ct)).ShouldBe(1);
    }

    [Fact]
    public async Task ConcurrentEnrichment_TwoMoviesSharingNewNames_CreateSingleLookupPerRole()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var contextA = fixture.CreateMigratedContext();
        await using var contextB = fixture.CreateMigratedContext();
        var repositoryA = Repository(contextA);
        var repositoryB = Repository(contextB);
        var movieA = PendingMovie(await repositoryA.NextIdentityAsync(ct), "Alpha", "concurrent-alpha");
        var movieB = PendingMovie(await repositoryB.NextIdentityAsync(ct), "Bravo", "concurrent-bravo");
        await repositoryA.AddAsync(movieA, ct);
        await repositoryB.AddAsync(movieB, ct);
        movieA.MarkEnriched(
            SnapshotMetadata("Alpha", "tt0000011", ["Drama"], ["Shared Director"], ["Shared Writer"], ["Shared Actor"], 60), Now);
        movieB.MarkEnriched(
            SnapshotMetadata("Bravo", "tt0000012", ["Drama"], ["Shared Director"], ["Shared Writer"], ["Shared Actor"], 61), Now);

        await using var gate = fixture.CreateMigratedContext();
        await using (var gateTransaction = await gate.Database.BeginTransactionAsync(ct))
        {
            await gate.Database.ExecuteSqlRawAsync(
                "SELECT pg_advisory_xact_lock({0}, hashtext({1}))", [1, "drama"], ct);

            var saveA = repositoryA.SaveChangesAsync(ct);
            var saveB = repositoryB.SaveChangesAsync(ct);
            await fixture.WaitForAdvisoryLockWaitersAsync(2, ct);
            saveA.IsCompleted.ShouldBeFalse();
            saveB.IsCompleted.ShouldBeFalse();

            await gateTransaction.RollbackAsync(ct);
            await Task.WhenAll(saveA, saveB);
        }

        await using var verify = fixture.CreateMigratedContext();
        (await verify.Genres.Select(genre => genre.Name).ToArrayAsync(ct)).ShouldBe(["Drama"]);
        (await verify.Directors.Select(director => director.Name).ToArrayAsync(ct)).ShouldBe(["Shared Director"]);
        (await verify.Writers.Select(writer => writer.Name).ToArrayAsync(ct)).ShouldBe(["Shared Writer"]);
        (await verify.Actors.Select(actor => actor.Name).ToArrayAsync(ct)).ShouldBe(["Shared Actor"]);
        (await verify.Movies.SelectMany(item => item.Writers).CountAsync(ct)).ShouldBe(2);
        (await verify.Movies.SelectMany(item => item.Genres).CountAsync(ct)).ShouldBe(2);
        (await verify.Movies.SelectMany(item => item.Directors).CountAsync(ct)).ShouldBe(2);
        (await verify.Movies.SelectMany(item => item.Actors).CountAsync(ct)).ShouldBe(2);
    }

    [Fact]
    public async Task MetadataSave_RetryableConflict_ReplaysAndSucceedsWithinThreeAttempts()
    {
        var ct = TestContext.Current.CancellationToken;
        var interceptor = new RetryableConflictInterceptor(2);
        await using var db = OpenInstrumentedContext(fixture.ConnectionString, interceptor);
        var repository = Repository(db);
        var movie = PendingMovie(await repository.NextIdentityAsync(ct), "Retry", "retry");
        await repository.AddAsync(movie, ct);
        movie.MarkEnriched(
            SnapshotMetadata("Retry", "tt0000021", ["Retry Genre"], [], ["Retry Writer"], [], 60), Now);

        await repository.SaveChangesAsync(ct);

        interceptor.FailureCount.ShouldBe(2);
        await using var verify = fixture.CreateMigratedContext();
        (await verify.Writers.Select(writer => writer.Name).ToArrayAsync(ct)).ShouldBe(["Retry Writer"]);
        (await verify.Movies.SelectMany(item => item.Writers).CountAsync(ct)).ShouldBe(1);
    }

    [Fact]
    public async Task MetadataSave_RetryableConflictOnEveryAttempt_ExhaustsAndLeavesNoPartialRows()
    {
        var ct = TestContext.Current.CancellationToken;
        var interceptor = new RetryableConflictInterceptor(int.MaxValue);
        await using var db = OpenInstrumentedContext(fixture.ConnectionString, interceptor);
        var repository = Repository(db);
        var movie = PendingMovie(await repository.NextIdentityAsync(ct), "Exhaust", "exhaust");
        await repository.AddAsync(movie, ct);
        movie.MarkEnriched(
            SnapshotMetadata("Exhaust", "tt0000022", ["Exhaust Genre"], [], ["Exhaust Writer"], [], 60), Now);

        var failure = await Should.ThrowAsync<Exception>(() => repository.SaveChangesAsync(ct));
        FindPostgres(failure).ShouldNotBeNull().SqlState.ShouldBe("40001");

        interceptor.FailureCount.ShouldBe(3);
        await using var verify = fixture.CreateMigratedContext();
        (await verify.Writers.CountAsync(ct)).ShouldBe(0);
        (await verify.Genres.CountAsync(ct)).ShouldBe(0);
        (await verify.Movies.CountAsync(item => item.Id == movie.Id, ct)).ShouldBe(0);
    }

    [Fact]
    public async Task MetadataSave_AmbientTransaction_RetryableConflict_DoesNotRetryAndRethrows()
    {
        var ct = TestContext.Current.CancellationToken;
        var interceptor = new RetryableConflictInterceptor(5);
        await using var db = OpenInstrumentedContext(fixture.ConnectionString, interceptor);
        var repository = Repository(db);
        var movie = PendingMovie(await repository.NextIdentityAsync(ct), "Ambient", "ambient");
        await repository.AddAsync(movie, ct);
        movie.MarkEnriched(
            SnapshotMetadata("Ambient", "tt0000023", ["Ambient Genre"], [], ["Ambient Writer"], [], 60), Now);

        await using var ambient = await db.Database.BeginTransactionAsync(ct);
        var failure = await Should.ThrowAsync<Exception>(() => repository.SaveChangesAsync(ct));
        FindPostgres(failure).ShouldNotBeNull().SqlState.ShouldBe("40001");
        interceptor.FailureCount.ShouldBe(1);
        await ambient.RollbackAsync(ct);
    }

    [Fact]
    public async Task FindMovieIdByImdbIdAsync_HeldIdReturnsTheHolderAndAbsentIdReturnsNull()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = fixture.CreateMigratedContext();
        var repository = Repository(db);
        var id = await repository.NextIdentityAsync(ct);
        var movie = Movie.Rehydrate(
            id, "Holder", new LibraryPath("C:/library/holder.mkv"), new MediaFormat("mkv"),
            false, SnapshotMetadata("Holder", "tt0000031", [], [], [], [], null), EnrichmentStatus.Enriched,
            Now, 1, null, Now);

        await repository.AddAsync(movie, ct);
        await repository.SaveChangesAsync(ct);

        (await repository.FindMovieIdByImdbIdAsync(new ImdbId("tt0000031"), ct)).ShouldBe(id);
        (await repository.FindMovieIdByImdbIdAsync(new ImdbId("tt0000032"), ct)).ShouldBeNull();
    }

    /// <summary>
    /// DEV-522 US2, real database: the identity a known IMDb id resolves to is the single existing row,
    /// including when the id is held only as <see cref="Movie.ManualImdbId"/>. This is the reuse seam
    /// import-time and enrichment-time lookups share; resolving it creates no row, no Failed row and no
    /// enrichment enqueue, so a distinct path can never add a second movie for that identity.
    /// </summary>
    [Fact]
    public async Task FindMovieIdByImdbIdAsync_ManualIdHolder_ReturnsTheExistingIdentityWithoutAddingRows()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = fixture.CreateMigratedContext();
        var repository = Repository(db);
        var holderId = await repository.NextIdentityAsync(ct);
        var holder = PendingMovie(holderId, "Rogue One", "rogue-one");
        holder.MatchManually(new ImdbId("tt3748528"));
        await repository.AddAsync(holder, ct);
        await repository.SaveChangesAsync(ct);
        var enqueued = (await db.OutboxMessages.AsNoTracking().CountAsync(ct));

        // act
        var resolved = await repository.FindMovieIdByImdbIdAsync(new ImdbId("tt3748528"), ct);

        // assert
        resolved.ShouldBe(holderId);
        await using var verify = fixture.CreateMigratedContext();
        (await verify.Movies.AsNoTracking().CountAsync(ct)).ShouldBe(1);
        (await verify.Movies.AsNoTracking().CountAsync(
            movie => movie.Status == EnrichmentStatus.Failed, ct)).ShouldBe(0);
        (await verify.OutboxMessages.AsNoTracking().CountAsync(ct)).ShouldBe(enqueued);
    }

    [Fact]
    public async Task SaveChanges_ImdbIdHeldByAnotherRow_ThrowsDuplicateImdbIdAndLeavesTheRowPendingOnReload()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = fixture.CreateMigratedContext();
        var repository = Repository(db);
        var holder = PendingMovie(await repository.NextIdentityAsync(ct), "Holder", "dup-holder");
        holder.MarkEnriched(SnapshotMetadata("Holder", "tt0000033", [], [], [], [], null), Now);
        await repository.AddAsync(holder, ct);
        await repository.SaveChangesAsync(ct);

        var loserId = await repository.NextIdentityAsync(ct);
        var loser = PendingMovie(loserId, "Loser", "dup-loser");
        await repository.AddAsync(loser, ct);
        await repository.SaveChangesAsync(ct);
        loser.MarkEnriched(SnapshotMetadata("Loser", "tt0000033", [], [], [], [], null), Now);

        await Should.ThrowAsync<DuplicateImdbIdException>(() => repository.SaveChangesAsync(ct));

        await using var read = OpenSibling(db);
        var reloaded = await Repository(read).GetAsync(loserId, ct);
        reloaded.ShouldNotBeNull();
        reloaded.Status.ShouldBe(EnrichmentStatus.Pending);
        reloaded.Metadata.ShouldBeNull();
    }

    /// <summary>
    /// DEV-522 T001 mechanism evidence, real database: a distinct library path that learns an IMDb id
    /// already held by another row settles to Failed with duplicate_imdb_id and the canonical caller-safe
    /// message. Import never sees the id, so it cannot skip; enrichment is where the collision surfaces.
    /// No row is merged or deleted, and no raw exception text is persisted.
    /// </summary>
    [Fact]
    public async Task LateImdbCollision_RealDatabase_SettlesTheLoserFailedAsDuplicateWithoutMergingRows()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        await using var db = fixture.CreateMigratedContext();
        var repository = Repository(db);
        var holder = PendingMovie(await repository.NextIdentityAsync(ct), "Inception", "inception-1080p");
        holder.MarkEnriched(SnapshotMetadata("Inception", "tt1375666", [], [], [], [], null), Now);
        await repository.AddAsync(holder, ct);
        await repository.SaveChangesAsync(ct);

        var loser = PendingMovie(await repository.NextIdentityAsync(ct), "Inception", "inception-bracket");
        await repository.AddAsync(loser, ct);
        await repository.SaveChangesAsync(ct);

        var handler = new ProcessEnrichmentCommandHandler(
            repository,
            new ScriptedMetadataProvider(_ => new MetadataLookupResult.Found(
                SnapshotMetadata("Inception", "tt1375666", [], [], [], [], null))),
            new RecordingQueue(),
            Options.Create(new EnrichmentOptions { ClaimLease = TimeSpan.FromMinutes(5), MaxAttempts = 3 }),
            new FixedTimeProvider(Now),
            NullLogger<ProcessEnrichmentCommandHandler>.Instance);

        // act: the duplicate path is enriched after the holder already owns the id
        var outcome = await handler.HandleAsync(new ProcessEnrichmentCommand(loser.Id, 1), ct);

        // assert
        outcome.ShouldBeOfType<ProcessEnrichmentOutcome.Failed>()
            .Category.ShouldBe(EnrichmentFailureCategory.DuplicateImdbId);
        await using var afterCollision = OpenSibling(db);
        var settled = await afterCollision.Movies.AsNoTracking()
            .SingleAsync(movie => movie.Id == loser.Id, ct);
        settled.Status.ShouldBe(EnrichmentStatus.Failed);
        settled.EnrichmentFailureCategory.ShouldBe(EnrichmentFailureCategory.DuplicateImdbId);
        settled.MetadataTitle.ShouldBeNull();
        settled.ImdbId.ShouldBeNull();
        (await afterCollision.Movies.AsNoTracking().CountAsync(ct)).ShouldBe(2);
        EnrichmentFailureCategory.DuplicateImdbId.SafeDescription
            .ShouldBe("Another movie in the library already has this IMDb id.");
    }

    /// <summary>
    /// DEV-522 T007, real database: the late-collision settlement is truthful and durable — the loser is
    /// persisted Failed with duplicate_imdb_id and its canonical caller-safe reason, both rows survive
    /// (no merge/delete), and the failed row stages no enrichment or features message. Retry integrity
    /// per T006 then holds on that same durable row: a manual retry requeues exactly one wire message and
    /// adds no movie, so the collision cannot turn into an indefinite enqueue loop.
    /// </summary>
    [Fact]
    public async Task LateImdbCollision_RealDatabase_SettledRowRetriesOnceWithoutAddingOrMergingMovies()
    {
        // arrange: an enriched holder at one path and a distinct pending path whose folder names differ
        var ct = TestContext.Current.CancellationToken;
        await using var db = fixture.CreateMigratedContext();
        var repository = Repository(db);
        var holder = PendingMovie(await repository.NextIdentityAsync(ct), "Rogue One", "rogue-one-2016");
        holder.MarkEnriched(SnapshotMetadata("Rogue One", "tt3748528", [], [], [], [], null), Now);
        await repository.AddAsync(holder, ct);
        await repository.SaveChangesAsync(ct);

        var loser = PendingMovie(
            await repository.NextIdentityAsync(ct),
            "Rogue One A Star Wars Story",
            "rogue-one-a-star-wars-story-2016");
        await repository.AddAsync(loser, ct);
        await repository.SaveChangesAsync(ct);

        var queue = new RecordingQueue();
        var handler = new ProcessEnrichmentCommandHandler(
            repository,
            new ScriptedMetadataProvider(_ => new MetadataLookupResult.Found(
                SnapshotMetadata("Rogue One", "tt3748528", [], [], [], [], null))),
            queue,
            Options.Create(new EnrichmentOptions { ClaimLease = TimeSpan.FromMinutes(5), MaxAttempts = 3 }),
            new FixedTimeProvider(Now),
            NullLogger<ProcessEnrichmentCommandHandler>.Instance);

        // act: enrichment discovers the collision only after the holder already owns the id
        var outcome = await handler.HandleAsync(new ProcessEnrichmentCommand(loser.Id, 1), ct);

        // assert: truthful terminal settlement, visible as the canonical safe reason rather than a gap
        var failed = outcome.ShouldBeOfType<ProcessEnrichmentOutcome.Failed>();
        failed.Category.ShouldBe(EnrichmentFailureCategory.DuplicateImdbId);
        failed.Decision.ShouldBe(new EnrichmentFailureDecision(EnrichmentFailureAction.DeadLetter, null));
        queue.Messages.ShouldBeEmpty();
        queue.FeaturesMessages.ShouldBeEmpty();

        await using (var settled1 = OpenSibling(db))
        {
            var record = await settled1.Movies.AsNoTracking().SingleAsync(movie => movie.Id == loser.Id, ct);
            record.Status.ShouldBe(EnrichmentStatus.Failed);
            record.EnrichmentFailureCategory.ShouldBe(EnrichmentFailureCategory.DuplicateImdbId);
            (record.EnrichmentFailureCategory is { } settledCategory
                ? settledCategory.SafeDescription
                : null).ShouldBe("Another movie in the library already has this IMDb id.");
            // the claim that admitted this attempt is the only attempt recorded: the collision
            // settles terminally on attempt 1, not after cycling to MaxAttempts
            record.EnrichmentAttempts.ShouldBe(1);
            record.MetadataTitle.ShouldBeNull();
            record.ImdbId.ShouldBeNull();
            record.LibraryPath.ShouldBe(loser.Path);
            (await settled1.Movies.AsNoTracking().CountAsync(ct)).ShouldBe(2);
        }

        // act: a manual retry on the durable failed row (the T006 retry path, on real persistence)
        var retry = new RequestEnrichmentCommandHandler(repository, new EfEnrichmentOutbox(db, TimeProvider.System));
        await retry.HandleAsync(new RequestEnrichmentCommand(loser.Id), ct);

        // assert: exactly one requeue for the existing row and no new movie, so no loop and no duplicate
        await using var afterRetry = OpenSibling(db);
        var staged = await afterRetry.OutboxMessages.AsNoTracking().SingleAsync(ct);
        JsonSerializer.Deserialize<EnrichmentRequested>(
                staged.Payload,
                new JsonSerializerOptions(JsonSerializerDefaults.Web))
            .ShouldBe(new EnrichmentRequested(loser.Id, 1));
        (await afterRetry.Movies.AsNoTracking().CountAsync(ct)).ShouldBe(2);
        var requeued = await afterRetry.Movies.AsNoTracking().SingleAsync(movie => movie.Id == loser.Id, ct);
        requeued.Status.ShouldBe(EnrichmentStatus.Pending);
        requeued.EnrichmentFailureCategory.ShouldBe(EnrichmentFailureCategory.DuplicateImdbId);
    }

    private static PostgresException? FindPostgres(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is PostgresException postgres)
            {
                return postgres;
            }
        }

        return null;
    }

    private static Movie PendingMovie(MovieId id, string title, string pathSuffix) =>
        Movie.Create(id, title, new LibraryPath($"C:/library/{pathSuffix}.mkv"), new MediaFormat("mkv"));

    private static MovieMetadata SnapshotMetadata(
        string title,
        string imdbId,
        IEnumerable<string> genres,
        IEnumerable<string> directors,
        IEnumerable<string> writers,
        IEnumerable<string> actors,
        short? metaScore) =>
        new(
            title,
            "Full synopsis",
            new ReleaseYear(2024, Now),
            new Runtime(121),
            new ImdbRating(8.1m),
            new ImdbId(imdbId),
            "https://example.test/poster.jpg",
            null,
            metaScore,
            directors,
            actors,
            genres,
            writers);

    private static LamuFlixDbContext OpenInstrumentedContext(string connectionString, DbCommandInterceptor interceptor)
    {
        var options = new DbContextOptionsBuilder<LamuFlixDbContext>()
            .UseNpgsql(connectionString, o => o.UseVector())
            .AddInterceptors(interceptor)
            .Options;
        return new LamuFlixDbContext(options);
    }

    private static int AssociationJoins(string command)
    {
        var counted = 0;
        foreach (var table in AssociationTables)
        {
            if (command.Contains(table, StringComparison.Ordinal))
            {
                counted++;
            }
        }

        return counted;
    }

    private sealed class ReaderCommandCaptureInterceptor : DbCommandInterceptor
    {
        public List<string> Commands { get; } = [];

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Commands.Add(command.CommandText);
            return ValueTask.FromResult(result);
        }
    }

    private sealed class RetryableConflictInterceptor(int allowedFailures) : DbCommandInterceptor
    {
        private int remaining = allowedFailures;

        public int FailureCount { get; private set; }

        public override ValueTask<DbDataReader> ReaderExecutedAsync(
            DbCommand command,
            CommandExecutedEventData eventData,
            DbDataReader result,
            CancellationToken cancellationToken = default)
        {
            if (ShouldInject(command.CommandText))
            {
                result.Dispose();
                ThrowInjected();
            }

            return new ValueTask<DbDataReader>(result);
        }

        public override DbDataReader ReaderExecuted(
            DbCommand command,
            CommandExecutedEventData eventData,
            DbDataReader result)
        {
            if (ShouldInject(command.CommandText))
            {
                result.Dispose();
                ThrowInjected();
            }

            return result;
        }

        public override int NonQueryExecuted(
            DbCommand command,
            CommandExecutedEventData eventData,
            int result)
        {
            if (ShouldInject(command.CommandText))
            {
                ThrowInjected();
            }

            return result;
        }

        public override ValueTask<int> NonQueryExecutedAsync(
            DbCommand command,
            CommandExecutedEventData eventData,
            int result,
            CancellationToken cancellationToken = default)
        {
            if (ShouldInject(command.CommandText))
            {
                ThrowInjected();
            }

            return new ValueTask<int>(result);
        }

        private bool ShouldInject(string commandText)
        {
            var isWriterInsert = commandText.Contains("INSERT INTO writers", StringComparison.Ordinal)
                || commandText.Contains("INSERT INTO \"writers\"", StringComparison.Ordinal);
            if (remaining <= 0 || !isWriterInsert)
            {
                return false;
            }

            remaining--;
            FailureCount++;
            return true;
        }

        private static void ThrowInjected() =>
            throw new PostgresException("synthetic retryable conflict", "ERROR", "ERROR", "40001");
    }

    private async Task SeedAsync(
        MovieId id, EnrichmentStatus status, int enrichmentAttempts, DateTimeOffset? lastAttemptAt)
    {
        await using var seed = fixture.CreateMigratedContext();
        seed.Movies.Add(CreateRecord(id, status, lastAttemptAt, enrichmentAttempts));
        await seed.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private static void ApplyOutcome(Movie movie, Outcome outcome)
    {
        var at = Now.AddMinutes(1);
        switch (outcome)
        {
            case Outcome.Success:
                movie.MarkEnriched(new MovieMetadata("Seam outcome"), at);
                return;
            case Outcome.NotFound:
                movie.MarkNotFound(at);
                return;
            case Outcome.TerminalFailure:
                movie.MarkFailed(EnrichmentFailureCategory.InvalidResponse, at);
                return;
            default:
                throw new ArgumentOutOfRangeException(nameof(outcome), outcome, "Unknown outcome.");
        }
    }

    private static EnrichmentStatus StatusOf(Outcome outcome) =>
        outcome switch
        {
            Outcome.Success => EnrichmentStatus.Enriched,
            Outcome.NotFound => EnrichmentStatus.NotFound,
            Outcome.TerminalFailure => EnrichmentStatus.Failed,
            _ => throw new ArgumentOutOfRangeException(nameof(outcome), outcome, "Unknown outcome."),
        };

    private enum Outcome
    {
        Success,
        NotFound,
        TerminalFailure,
    }

    // ReSharper disable once ParameterOnlyUsedForPreconditionCheck.Local - `source` is deliberately only a guard: every sibling must open the same fixture connection string, so the parameter documents which context is being mirrored without changing the target.
    private LamuFlixDbContext OpenSibling(LamuFlixDbContext source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var connectionString = fixture.ConnectionString;
        connectionString.ShouldNotBeNullOrWhiteSpace();
        return LamuFlixDbContextFactory.OpenContext(connectionString);
    }

    private static EfMovieRepository Repository(LamuFlixDbContext db, DateTimeOffset? now = null) =>
        new(
            db,
            new FixedTimeProvider(now ?? Now),
            Options.Create(new EnrichmentOptions { ClaimLease = TimeSpan.FromMinutes(5) }),
            new RecordingEnrichmentStatusNotifier(),
            NullLogger<EfMovieRepository>.Instance);

    private static EfMovieRepository RepositoryAt(LamuFlixDbContext db, LeaseClock clock) =>
        new(
            db,
            clock,
            Options.Create(new EnrichmentOptions { ClaimLease = TimeSpan.FromMinutes(5) }),
            new RecordingEnrichmentStatusNotifier(),
            NullLogger<EfMovieRepository>.Instance);

    private static async Task<(EfMovieRepository Repository, Movie Movie)> SeedPendingMovieAsync(
        LamuFlixDbContext db, string title, string pathSuffix)
    {
        var ct = TestContext.Current.CancellationToken;
        var repository = Repository(db);
        var id = await repository.NextIdentityAsync(ct);
        var movie = Movie.Create(id, title, new LibraryPath($"C:/library/{pathSuffix}.mkv"), new MediaFormat("mkv"));
        await repository.AddAsync(movie, ct);
        await repository.SaveChangesAsync(ct);
        return (repository, movie);
    }

    private static MovieMetadata Metadata(string title, string? posterUrl) =>
        new(
            title,
            "Synopsis",
            new ReleaseYear(2024, Now),
            new Runtime(121),
            new ImdbRating(8.1m),
            new ImdbId("tt1234567"),
            posterUrl);

    private static MovieRecord CreateRecord(
        MovieId id, EnrichmentStatus status, DateTimeOffset? lastAttemptAt, int enrichmentAttempts = 0) =>
        new()
        {
            Id = id,
            Title = $"Movie {id.Value}",
            LibraryPath = new LibraryPath($"C:/library/movie-{id.Value}.mkv"),
            Format = new MediaFormat("mkv"),
            Status = status,
            EnrichmentAttempts = enrichmentAttempts,
            LastAttemptAt = lastAttemptAt,
        };

    private sealed class LeaseClock(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset utcNow = start;

        public override DateTimeOffset GetUtcNow() => utcNow;

        public void Advance(TimeSpan elapsed) => utcNow += elapsed;
    }

    private sealed class RecordingQueue : IEnrichmentQueue
    {
        public List<EnrichmentRequested> Messages { get; } = [];

        // ReSharper disable once CollectionNeverQueried.Local - test double records features messages for interface compliance; this fixture asserts only enrichment messages.
        // ReSharper disable once MemberCanBePrivate.Local - interface implementation must stay public.
        public List<FeaturesRequested> FeaturesMessages { get; } = [];

        public Task EnqueueAsync(EnrichmentRequested message, CancellationToken ct)
        {
            Messages.Add(message);
            return Task.CompletedTask;
        }

        public Task EnqueueAsync(FeaturesRequested message, CancellationToken ct)
        {
            FeaturesMessages.Add(message);
            return Task.CompletedTask;
        }
    }

}