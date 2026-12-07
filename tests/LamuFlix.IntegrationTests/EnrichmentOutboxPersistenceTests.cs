using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Enrichment;
using LamuFlix.Core.Features.Import;
using LamuFlix.Core.Options;
using LamuFlix.Core.Ports;
using LamuFlix.Infrastructure.Persistence;
using LamuFlix.Infrastructure.Persistence.Records;
using LamuFlix.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Shouldly;
using Xunit;

namespace LamuFlix.IntegrationTests;

public sealed class EnrichmentOutboxPersistenceTests(PostgresFixture fixture) : IAsyncLifetime, IClassFixture<PostgresFixture>
{
    private static readonly JsonSerializerOptions WebDefaults = new(JsonSerializerDefaults.Web);
    private static readonly DateTimeOffset StagedAt = new(2026, 10, 26, 12, 0, 0, TimeSpan.Zero);

    public async ValueTask InitializeAsync() => await fixture.ResetAsync(TestContext.Current.CancellationToken);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Stage_ThenSharedSave_StoresPublisherParityPayloadThatRoundTripsForConsumers()
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var request = new EnrichmentRequested(new MovieId(42), 3);
        await using var context = fixture.CreateMigratedContext();
        var outbox = new EfEnrichmentOutbox(context, new FixedTimeProvider(StagedAt));

        // act
        outbox.Stage(request);
        await context.SaveChangesAsync(cancellationToken);

        // assert
        await using var verification = fixture.CreateMigratedContext();
        var stored = await verification.OutboxMessages.AsNoTracking().SingleAsync(cancellationToken);
        var publisherBytes = JsonSerializer.SerializeToUtf8Bytes(
            request,
            new JsonSerializerOptions(JsonSerializerDefaults.Web));
        stored.Payload.ShouldBe(publisherBytes);
        var roundTripped = JsonSerializer.Deserialize<EnrichmentRequested>(stored.Payload, WebDefaults);
        roundTripped.ShouldBe(request);
        roundTripped.ShouldNotBeNull();
        roundTripped.MovieId.Value.ShouldBe(42);
        roundTripped.Attempt.ShouldBe(3);
    }

    [Fact]
    public async Task Stage_UsesInjectedTimeProviderAndLeavesProcessedAtNull()
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var context = fixture.CreateMigratedContext();
        var outbox = new EfEnrichmentOutbox(context, new FixedTimeProvider(StagedAt));

        // act
        outbox.Stage(new EnrichmentRequested(new MovieId(7), 1));
        await context.SaveChangesAsync(cancellationToken);

        // assert
        await using var verification = fixture.CreateMigratedContext();
        var stored = await verification.OutboxMessages.AsNoTracking().SingleAsync(cancellationToken);
        stored.CreatedAt.ShouldBe(StagedAt);
        stored.ProcessedAt.ShouldBeNull();
    }

    [Fact]
    public async Task Stage_RepeatedForTheSameRequest_PersistsDistinctRows()
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var request = new EnrichmentRequested(new MovieId(11), 2);
        await using var context = fixture.CreateMigratedContext();
        var outbox = new EfEnrichmentOutbox(context, new FixedTimeProvider(StagedAt));

        // act
        outbox.Stage(request);
        outbox.Stage(request);
        await context.SaveChangesAsync(cancellationToken);

        // assert
        await using var verification = fixture.CreateMigratedContext();
        var stored = await verification.OutboxMessages.AsNoTracking()
            .OrderBy(message => message.Id)
            .ToListAsync(cancellationToken);
        stored.Count.ShouldBe(2);
        stored[0].Id.ShouldNotBe(stored[1].Id);
        stored.Select(message => message.Payload)
            .ShouldAllBe(payload => payload.SequenceEqual(stored[0].Payload));
        stored.ShouldAllBe(message => message.ProcessedAt == null);
    }

    [Fact]
    public async Task Stage_BeforeTheSharedSave_LeavesNoDurableRow()
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var context = fixture.CreateMigratedContext();
        var outbox = new EfEnrichmentOutbox(context, new FixedTimeProvider(StagedAt));

        // act
        outbox.Stage(new EnrichmentRequested(new MovieId(13), 1));
        await using var beforeSave = fixture.CreateMigratedContext();
        var durableBefore = await beforeSave.OutboxMessages.AsNoTracking().CountAsync(cancellationToken);
        await context.SaveChangesAsync(cancellationToken);
        await using var afterSave = fixture.CreateMigratedContext();
        var durableAfter = await afterSave.OutboxMessages.AsNoTracking().CountAsync(cancellationToken);

        // assert
        durableBefore.ShouldBe(0);
        durableAfter.ShouldBe(1);
    }

    [Fact]
    public async Task Stage_WithSharedMovieWrite_SavesMovieAndOutboxTogetherOnPathA()
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var context = fixture.CreateMigratedContext();
        var timeProvider = new FixedTimeProvider(StagedAt);
        var options = Options.Create(new EnrichmentOptions { ClaimLease = TimeSpan.FromMinutes(5) });
        var repository = new EfMovieRepository(
            context,
            timeProvider,
            options,
            new RecordingEnrichmentStatusNotifier(),
            NullLogger<EfMovieRepository>.Instance);
        var outbox = new EfEnrichmentOutbox(context, timeProvider);
        var id = await repository.NextIdentityAsync(cancellationToken);
        var movie = Movie.Create(
            id,
            "Outbox Together",
            new LibraryPath("C:/library/outbox-together.mkv"),
            new MediaFormat("mkv"));
        await repository.AddAsync(movie, cancellationToken);

        // act
        outbox.Stage(new EnrichmentRequested(id, 1));
        await repository.SaveChangesAsync(cancellationToken);

        // assert
        await using var verification = fixture.CreateMigratedContext();
        (await verification.Movies.AsNoTracking().CountAsync(cancellationToken)).ShouldBe(1);
        var stored = await verification.OutboxMessages.AsNoTracking().SingleAsync(cancellationToken);
        stored.CreatedAt.ShouldBe(StagedAt);
        stored.ProcessedAt.ShouldBeNull();
        var roundTripped = JsonSerializer.Deserialize<EnrichmentRequested>(stored.Payload, WebDefaults);
        roundTripped.ShouldNotBeNull();
        roundTripped.MovieId.ShouldBe(id);
        roundTripped.Attempt.ShouldBe(1);
    }

    [Fact]
    public async Task ImportMovieFolderHandler_OnPathA_CommitsMovieAndOutboxTogether()
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var folder = new LibraryPath("atomic-import");
        var scanned = new ScannedMovie(
            new LibraryPath("atomic-import/film.mkv"),
            "Atomic Import",
            new MediaFormat("mkv"),
            null,
            2048L);
        var scanner = Substitute.For<IMediaLibraryScanner>();
        scanner.Scan(folder).Returns(scanned);
        var timeProvider = new FixedTimeProvider(StagedAt);
        await using var context = fixture.CreateMigratedContext();
        var handler = new ImportMovieFolderCommandHandler(
            scanner,
            CreateRepository(context, timeProvider),
            new EfEnrichmentOutbox(context, timeProvider),
            LibraryOptions());

        // act
        var id = await handler.HandleAsync(new ImportMovieFolderCommand(folder), cancellationToken);

        // assert
        await using var verification = fixture.CreateMigratedContext();
        var storedMovie = await verification.Movies.AsNoTracking().SingleAsync(cancellationToken);
        storedMovie.Id.ShouldBe(id);
        storedMovie.Title.ShouldBe(scanned.Title);
        storedMovie.Status.ShouldBe(EnrichmentStatus.Pending);
        var stored = await verification.OutboxMessages.AsNoTracking().SingleAsync(cancellationToken);
        stored.CreatedAt.ShouldBe(StagedAt);
        stored.ProcessedAt.ShouldBeNull();
        var roundTripped = JsonSerializer.Deserialize<EnrichmentRequested>(stored.Payload, WebDefaults);
        roundTripped.ShouldNotBeNull();
        roundTripped.MovieId.ShouldBe(id);
        roundTripped.Attempt.ShouldBe(1);
    }

    [Fact]
    public async Task MatchImdbIdHandler_OnPathA_CommitsManualMatchAndOutboxTogether()
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var timeProvider = new FixedTimeProvider(StagedAt);
        var id = await SeedNotFoundMovieAsync(timeProvider, "Match Atomic", cancellationToken);
        await using var context = fixture.CreateMigratedContext();
        var handler = new MatchMovieImdbIdCommandHandler(
            CreateRepository(context, timeProvider),
            new EfEnrichmentOutbox(context, timeProvider));

        // act
        var matched = await handler.HandleAsync(
            new MatchMovieImdbIdCommand(id, new ImdbId("tt0083658")),
            cancellationToken);

        // assert
        matched.ShouldBe(id);
        await using var verification = fixture.CreateMigratedContext();
        var storedMovie = await CreateRepository(verification, timeProvider).GetAsync(id, cancellationToken);
        storedMovie.ShouldNotBeNull();
        storedMovie.ManualImdbId.ShouldBe(new ImdbId("tt0083658"));
        storedMovie.Status.ShouldBe(EnrichmentStatus.Pending);
        var stored = await verification.OutboxMessages.AsNoTracking().SingleAsync(cancellationToken);
        stored.CreatedAt.ShouldBe(StagedAt);
        stored.ProcessedAt.ShouldBeNull();
        var roundTripped = JsonSerializer.Deserialize<EnrichmentRequested>(stored.Payload, WebDefaults);
        roundTripped.ShouldNotBeNull();
        roundTripped.MovieId.ShouldBe(id);
        roundTripped.Attempt.ShouldBe(1);
    }

    [Fact]
    public async Task MatchImdbIdHandler_WhenTheOutboxInsertFails_RollsBackTheManualMatch()
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var timeProvider = new FixedTimeProvider(StagedAt);
        var id = await SeedNotFoundMovieAsync(timeProvider, "Match Rollback", cancellationToken);
        await using var context = CreateContextWithOutboxInsertFailure();
        var handler = new MatchMovieImdbIdCommandHandler(
            CreateRepository(context, timeProvider),
            new EfEnrichmentOutbox(context, timeProvider));

        // act
        await Should.ThrowAsync<DbUpdateException>(
            () => handler.HandleAsync(new MatchMovieImdbIdCommand(id, new ImdbId("tt0083658")), cancellationToken));

        // assert
        await using var verification = fixture.CreateMigratedContext();
        var storedMovie = await CreateRepository(verification, timeProvider).GetAsync(id, cancellationToken);
        storedMovie.ShouldNotBeNull();
        storedMovie.ManualImdbId.ShouldBeNull();
        storedMovie.Status.ShouldBe(EnrichmentStatus.NotFound);
        (await verification.OutboxMessages.AsNoTracking().CountAsync(cancellationToken)).ShouldBe(0);
    }

    [Fact]
    public async Task MatchImdbIdHandler_WhenAnAmbientTransactionRollsBack_LeavesNoManualMatchAndNoOutboxRow()
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var timeProvider = new FixedTimeProvider(StagedAt);
        var id = await SeedNotFoundMovieAsync(timeProvider, "Match Ambient Rollback", cancellationToken);
        await using var context = fixture.CreateMigratedContext();
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var handler = new MatchMovieImdbIdCommandHandler(
            CreateRepository(context, timeProvider),
            new EfEnrichmentOutbox(context, timeProvider));
        await handler.HandleAsync(new MatchMovieImdbIdCommand(id, new ImdbId("tt0083658")), cancellationToken);

        // act
        await transaction.RollbackAsync(cancellationToken);

        // assert
        await using var verification = fixture.CreateMigratedContext();
        var storedMovie = await CreateRepository(verification, timeProvider).GetAsync(id, cancellationToken);
        storedMovie.ShouldNotBeNull();
        storedMovie.ManualImdbId.ShouldBeNull();
        storedMovie.Status.ShouldBe(EnrichmentStatus.NotFound);
        (await verification.OutboxMessages.AsNoTracking().CountAsync(cancellationToken)).ShouldBe(0);
    }

    [Fact]
    public async Task MatchImdbIdHandler_WhenASeparateContextAlreadyCommittedTheManualId_ThrowsDuplicateAndLeavesNoLoserOutboxRow()
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var timeProvider = new FixedTimeProvider(StagedAt);
        var winnerId = await SeedNotFoundMovieAsync(timeProvider, "Manual Winner", cancellationToken);
        var loserId = await SeedNotFoundMovieAsync(timeProvider, "Manual Loser", cancellationToken);
        var imdbId = new ImdbId("tt0083658");
        await using var winnerContext = fixture.CreateMigratedContext();
        var winnerRepository = CreateRepository(winnerContext, timeProvider);
        var winner = await winnerRepository.GetAsync(winnerId, cancellationToken);
        await using var loserContext = fixture.CreateMigratedContext();
        var loserRepository = CreateRepository(loserContext, timeProvider);
        var loser = await loserRepository.GetAsync(loserId, cancellationToken);
        loser.ShouldNotBeNull();
        winner.ShouldNotBeNull();

        // act
        winner.MatchManually(imdbId);
        new EfEnrichmentOutbox(winnerContext, timeProvider).Stage(new EnrichmentRequested(winnerId, 1));
        await winnerRepository.SaveChangesAsync(cancellationToken);
        loser.MatchManually(imdbId);
        new EfEnrichmentOutbox(loserContext, timeProvider).Stage(new EnrichmentRequested(loserId, 1));
        var thrown = await Should.ThrowAsync<DuplicateImdbIdException>(
            () => loserRepository.SaveChangesAsync(cancellationToken));

        // assert
        thrown.Message.ShouldNotBeNullOrWhiteSpace();
        await using var verification = fixture.CreateMigratedContext();
        var storedWinner = await CreateRepository(verification, timeProvider).GetAsync(winnerId, cancellationToken);
        storedWinner.ShouldNotBeNull().ManualImdbId.ShouldBe(imdbId);
        var storedLoser = await CreateRepository(verification, timeProvider).GetAsync(loserId, cancellationToken);
        storedLoser.ShouldNotBeNull();
        storedLoser.ManualImdbId.ShouldBeNull();
        storedLoser.Status.ShouldBe(EnrichmentStatus.NotFound);
        var stagedMovieIds = await ReadOutboxMovieIdsAsync(verification, cancellationToken);
        stagedMovieIds.ShouldBe([winnerId.Value]);
        var visibleHolder = await CreateRepository(verification, timeProvider)
            .FindMovieIdByImdbIdAsync(imdbId, cancellationToken);
        visibleHolder.ShouldBe(winnerId);
    }

    [Fact]
    public async Task Movies_WithoutAManualImdbId_PersistMultipleNullClaims()
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var timeProvider = new FixedTimeProvider(StagedAt);

        // act
        var first = await SeedNotFoundMovieAsync(timeProvider, "Null Claim One", cancellationToken);
        var second = await SeedNotFoundMovieAsync(timeProvider, "Null Claim Two", cancellationToken);
        var third = await SeedNotFoundMovieAsync(timeProvider, "Null Claim Three", cancellationToken);

        // assert
        await using var verification = fixture.CreateMigratedContext();
        var stored = await verification.Movies.AsNoTracking()
            .Where(movie => movie.ManualImdbId == null)
            .Select(movie => movie.Id)
            .ToArrayAsync(cancellationToken);
        stored.ShouldContain(first);
        stored.ShouldContain(second);
        stored.ShouldContain(third);
        stored.Length.ShouldBe(3);
    }

    [Fact]
    public async Task RequestEnrichmentHandler_OnPathA_CommitsMovieStateAndOutboxTogether()
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var timeProvider = new FixedTimeProvider(StagedAt);
        var id = await SeedNotFoundMovieAsync(timeProvider, "Request Atomic", cancellationToken);
        await using var context = fixture.CreateMigratedContext();
        var handler = new RequestEnrichmentCommandHandler(
            CreateRepository(context, timeProvider),
            new EfEnrichmentOutbox(context, timeProvider));

        // act
        await handler.HandleAsync(new RequestEnrichmentCommand(id), cancellationToken);

        // assert
        await using var verification = fixture.CreateMigratedContext();
        var storedMovie = await CreateRepository(verification, timeProvider).GetAsync(id, cancellationToken);
        storedMovie.ShouldNotBeNull();
        storedMovie.Status.ShouldBe(EnrichmentStatus.Pending);
        var stored = await verification.OutboxMessages.AsNoTracking().SingleAsync(cancellationToken);
        stored.ProcessedAt.ShouldBeNull();
        var roundTripped = JsonSerializer.Deserialize<EnrichmentRequested>(stored.Payload, WebDefaults);
        roundTripped.ShouldNotBeNull();
        roundTripped.MovieId.ShouldBe(id);
        roundTripped.Attempt.ShouldBe(1);
    }

    [Fact]
    public async Task ImportMovieFolderHandler_WhenTheOutboxInsertFails_RollsBackTheMovieWrite()
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var folder = new LibraryPath("rollback-import");
        var scanned = new ScannedMovie(
            new LibraryPath("rollback-import/film.mkv"),
            "Rolled Back Import",
            new MediaFormat("mkv"),
            null,
            1024L);
        var scanner = Substitute.For<IMediaLibraryScanner>();
        scanner.Scan(folder).Returns(scanned);
        await using var context = CreateContextWithOutboxInsertFailure();
        var handler = new ImportMovieFolderCommandHandler(
            scanner,
            CreateRepository(context, TimeProvider.System),
            new EfEnrichmentOutbox(context, TimeProvider.System),
            LibraryOptions());

        // act
        var failure = await Should.ThrowAsync<DbUpdateException>(
            () => handler.HandleAsync(new ImportMovieFolderCommand(folder), cancellationToken));

        // assert
        failure.InnerException.ShouldBeOfType<InvalidOperationException>()
            .Message.ShouldBe(OutboxInsertFailureInterceptor.FailureMessage);
        await using var verification = fixture.CreateMigratedContext();
        (await verification.Movies.AsNoTracking().CountAsync(cancellationToken)).ShouldBe(0);
        (await verification.OutboxMessages.AsNoTracking().CountAsync(cancellationToken)).ShouldBe(0);
    }

    [Fact]
    public async Task ImportMovieFolderHandler_WhenAnAmbientTransactionRollsBack_LeavesNoDurableChanges()
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var folder = new LibraryPath("ambient-rollback");
        var scanned = new ScannedMovie(
            new LibraryPath("ambient-rollback/film.mkv"),
            "Ambient Rollback",
            new MediaFormat("mkv"),
            null,
            512L);
        var scanner = Substitute.For<IMediaLibraryScanner>();
        scanner.Scan(folder).Returns(scanned);
        await using var context = fixture.CreateMigratedContext();
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var handler = new ImportMovieFolderCommandHandler(
            scanner,
            CreateRepository(context, TimeProvider.System),
            new EfEnrichmentOutbox(context, TimeProvider.System),
            LibraryOptions());
        await handler.HandleAsync(new ImportMovieFolderCommand(folder), cancellationToken);

        // act
        await transaction.RollbackAsync(cancellationToken);

        // assert
        await using var verification = fixture.CreateMigratedContext();
        (await verification.Movies.AsNoTracking().CountAsync(cancellationToken)).ShouldBe(0);
        (await verification.OutboxMessages.AsNoTracking().CountAsync(cancellationToken)).ShouldBe(0);
    }

    [Fact]
    public async Task RequestEnrichmentHandler_WhenAnAmbientTransactionRollsBack_PreservesThePreExistingMovie()
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var timeProvider = new FixedTimeProvider(StagedAt);
        var id = await SeedNotFoundMovieAsync(timeProvider, "Request Rollback", cancellationToken);
        await using var context = fixture.CreateMigratedContext();
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var handler = new RequestEnrichmentCommandHandler(
            CreateRepository(context, timeProvider),
            new EfEnrichmentOutbox(context, timeProvider));
        await handler.HandleAsync(new RequestEnrichmentCommand(id), cancellationToken);

        // act
        await transaction.RollbackAsync(cancellationToken);

        // assert
        await using var verification = fixture.CreateMigratedContext();
        var storedMovie = await CreateRepository(verification, timeProvider).GetAsync(id, cancellationToken);
        storedMovie.ShouldNotBeNull();
        storedMovie.Status.ShouldBe(EnrichmentStatus.NotFound);
        storedMovie.EnrichmentAttempts.ShouldBe(0);
        storedMovie.LastAttemptAt.ShouldBe(StagedAt);
        (await verification.Movies.AsNoTracking().CountAsync(cancellationToken)).ShouldBe(1);
        (await verification.OutboxMessages.AsNoTracking().CountAsync(cancellationToken)).ShouldBe(0);
    }

    [Fact]
    public async Task ImportMovieFolderHandler_WhenTheBrokerIsUnavailable_StillCommitsMovieAndUnprocessedOutbox()
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var folder = new LibraryPath("broker-failure");
        var scanned = new ScannedMovie(
            new LibraryPath("broker-failure/film.mkv"),
            "Broker Failure",
            new MediaFormat("mkv"),
            null,
            4096L);
        var scanner = Substitute.For<IMediaLibraryScanner>();
        scanner.Scan(folder).Returns(scanned);
        var timeProvider = new FixedTimeProvider(StagedAt);
        await using var context = fixture.CreateMigratedContext();
        var handler = new ImportMovieFolderCommandHandler(
            scanner,
            CreateRepository(context, timeProvider),
            new EfEnrichmentOutbox(context, timeProvider),
            LibraryOptions());

        // act
        var id = await handler.HandleAsync(new ImportMovieFolderCommand(folder), cancellationToken);

        // assert
        await using var verification = fixture.CreateMigratedContext();
        var storedMovie = await verification.Movies.AsNoTracking().SingleAsync(cancellationToken);
        storedMovie.Id.ShouldBe(id);
        storedMovie.Title.ShouldBe(scanned.Title);
        var stored = await verification.OutboxMessages.AsNoTracking().SingleAsync(cancellationToken);
        stored.CreatedAt.ShouldBe(StagedAt);
        stored.ProcessedAt.ShouldBeNull();
    }

    [Theory]
    [InlineData("liked")]
    [InlineData("watched")]
    public async Task ChoicePut_EligibleValue_CommitsChoiceAndMarkedTitleMessageAtomically(string wireValue)
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        if (!OutsideLibraryChoice.TryFromWireValue(wireValue, out var choice))
        {
            throw new ArgumentException("Unknown wire value.", nameof(wireValue));
        }

        await using var context = fixture.CreateMigratedContext();
        var source = ChoiceSource(context, new FixedTimeProvider(StagedAt));

        // act
        await source.RecordOutsideLibraryChoiceAsync(701, choice, cancellationToken);

        // assert
        await using var verification = fixture.CreateMigratedContext();
        (await verification.OutsideLibraryChoices.AsNoTracking()
            .SingleAsync(record => record.TmdbId == 701, cancellationToken)).Choice.ShouldBe(choice);
        var payload = await verification.OutboxMessages.AsNoTracking()
            .SingleAsync(cancellationToken);
        var message = JsonSerializer.Deserialize<MarkedTitleRecommendationRequested>(payload.Payload, WebDefaults);
        message.ShouldBe(new MarkedTitleRecommendationRequested(701, 1));
    }

    [Fact]
    public async Task ChoicePut_EligibleValue_WhenAmbientTransactionRollsBack_RemovesChoiceAndMessage()
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var context = fixture.CreateMigratedContext();
        var source = ChoiceSource(context, new FixedTimeProvider(StagedAt));
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        // act
        await source.RecordOutsideLibraryChoiceAsync(
            702,
            OutsideLibraryChoice.Liked,
            cancellationToken);
        await transaction.RollbackAsync(cancellationToken);

        // assert
        await using var verification = fixture.CreateMigratedContext();
        (await verification.OutsideLibraryChoices.AsNoTracking().CountAsync(cancellationToken)).ShouldBe(0);
        (await verification.OutboxMessages.AsNoTracking().CountAsync(cancellationToken)).ShouldBe(0);
    }

    [Fact]
    public async Task ChoicePut_SameEligibleValue_StillStagesRefresh()
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var seed = fixture.CreateMigratedContext();
        seed.OutsideLibraryChoices.Add(new OutsideLibraryChoiceRecord
        {
            TmdbId = 703,
            Choice = OutsideLibraryChoice.Liked,
            Title = "Marked",
            RecordedAtUtc = StagedAt,
        });
        await seed.SaveChangesAsync(cancellationToken);
        await using var context = fixture.CreateMigratedContext();

        // act
        await ChoiceSource(context, new FixedTimeProvider(StagedAt))
            .RecordOutsideLibraryChoiceAsync(703, OutsideLibraryChoice.Liked, cancellationToken);

        // assert
        await using var verification = fixture.CreateMigratedContext();
        var messages = await verification.OutboxMessages.AsNoTracking().ToListAsync(cancellationToken);
        messages.Count.ShouldBe(1);
        JsonSerializer.Deserialize<MarkedTitleRecommendationRequested>(messages[0].Payload, WebDefaults)
            .ShouldBe(new MarkedTitleRecommendationRequested(703, 1));
    }

    [Fact]
    public async Task ChoicePut_NotInterested_StagesNoMessageAndRetainsStoredPage()
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var seed = fixture.CreateMigratedContext();
        seed.MarkedTitleRecommendations.Add(new MarkedTitleRecommendationRecord
        {
            MarkedTmdbId = 704,
            RecommendedTmdbId = 804,
            Title = "Earlier page",
            ReleaseYear = 2001,
            PosterPath = "/earlier.jpg",
        });
        seed.OutsideLibraryChoices.Add(new OutsideLibraryChoiceRecord
        {
            TmdbId = 704,
            Choice = OutsideLibraryChoice.Liked,
            Title = "Marked",
            RecordedAtUtc = StagedAt,
        });
        await seed.SaveChangesAsync(cancellationToken);
        await using var context = fixture.CreateMigratedContext();

        // act
        await ChoiceSource(context, new FixedTimeProvider(StagedAt))
            .RecordOutsideLibraryChoiceAsync(704, OutsideLibraryChoice.NotInterested, cancellationToken);

        // assert
        await using var verification = fixture.CreateMigratedContext();
        (await verification.OutboxMessages.AsNoTracking().CountAsync(cancellationToken)).ShouldBe(0);
        (await verification.OutsideLibraryChoices.AsNoTracking()
            .SingleAsync(record => record.TmdbId == 704, cancellationToken)).Choice
            .ShouldBe(OutsideLibraryChoice.NotInterested);
        (await verification.MarkedTitleRecommendations.AsNoTracking()
            .SingleAsync(record => record.MarkedTmdbId == 704, cancellationToken)).Title.ShouldBe("Earlier page");
    }

    [Fact]
    public async Task ChoiceDelete_Undo_DeletesChoiceAndStoredRowsTogetherAndIsIdempotent()
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var seed = fixture.CreateMigratedContext();
        seed.OutsideLibraryChoices.Add(new OutsideLibraryChoiceRecord
        {
            TmdbId = 705,
            Choice = OutsideLibraryChoice.Watched,
            RecordedAtUtc = StagedAt,
        });
        seed.MarkedTitleRecommendations.AddRange(
            new MarkedTitleRecommendationRecord
            {
                MarkedTmdbId = 705,
                RecommendedTmdbId = 805,
                Title = "First",
            },
            new MarkedTitleRecommendationRecord
            {
                MarkedTmdbId = 705,
                RecommendedTmdbId = 806,
                Title = "Second",
            });
        await seed.SaveChangesAsync(cancellationToken);
        await using var context = fixture.CreateMigratedContext();
        var source = ChoiceSource(context, new FixedTimeProvider(StagedAt));

        // act
        await source.RemoveOutsideLibraryChoiceAsync(705, cancellationToken);
        await source.RemoveOutsideLibraryChoiceAsync(705, cancellationToken);

        // assert
        await using var verification = fixture.CreateMigratedContext();
        (await verification.OutsideLibraryChoices.AsNoTracking().CountAsync(cancellationToken)).ShouldBe(0);
        (await verification.MarkedTitleRecommendations.AsNoTracking().CountAsync(cancellationToken)).ShouldBe(0);
    }

    [Fact]
    public async Task ChoiceDelete_WhenAmbientTransactionRollsBack_RestoresChoiceAndRows()
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using (var seed = fixture.CreateMigratedContext())
        {
            seed.OutsideLibraryChoices.Add(new OutsideLibraryChoiceRecord
            {
                TmdbId = 706,
                Choice = OutsideLibraryChoice.Liked,
                RecordedAtUtc = StagedAt,
            });
            seed.MarkedTitleRecommendations.Add(new MarkedTitleRecommendationRecord
            {
                MarkedTmdbId = 706,
                RecommendedTmdbId = 806,
                Title = "Retained",
            });
            await seed.SaveChangesAsync(cancellationToken);
        }

        await using var context = fixture.CreateMigratedContext();
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        // act
        await ChoiceSource(context, new FixedTimeProvider(StagedAt))
            .RemoveOutsideLibraryChoiceAsync(706, cancellationToken);
        await transaction.RollbackAsync(cancellationToken);

        // assert
        await using var verification = fixture.CreateMigratedContext();
        (await verification.OutsideLibraryChoices.AsNoTracking().CountAsync(cancellationToken)).ShouldBe(1);
        (await verification.MarkedTitleRecommendations.AsNoTracking()
            .SingleAsync(record => record.MarkedTmdbId == 706, cancellationToken)).Title.ShouldBe("Retained");
    }

    private static EfRecommendationCandidateSource ChoiceSource(
        LamuFlixDbContext context,
        TimeProvider timeProvider)
    {
        var choices = new EfOutsideLibraryChoiceStore(context, timeProvider);
        return new EfRecommendationCandidateSource(
            context,
            choiceStore: choices,
            outbox: new EfEnrichmentOutbox(context, timeProvider));
    }

    private static readonly IOptions<LibraryOptions> ActiveLibraryOptions =
        Options.Create(new LibraryOptions { RootPath = "C:/library" });

    private static IOptions<LibraryOptions> LibraryOptions() => ActiveLibraryOptions;

    private static EfMovieRepository CreateRepository(LamuFlixDbContext context, TimeProvider timeProvider) =>
        new(
            context,
            timeProvider,
            Options.Create(new EnrichmentOptions { ClaimLease = TimeSpan.FromMinutes(5) }),
            new RecordingEnrichmentStatusNotifier(),
            NullLogger<EfMovieRepository>.Instance);

    private async Task<MovieId> SeedNotFoundMovieAsync(
        TimeProvider timeProvider,
        string title,
        CancellationToken cancellationToken)
    {
        await using var context = fixture.CreateMigratedContext();
        var repository = CreateRepository(context, timeProvider);
        var id = await repository.NextIdentityAsync(cancellationToken);
        var movie = Movie.Create(
            id,
            title,
            new LibraryPath($"C:/library/{title.Replace(' ', '-').ToLowerInvariant()}.mkv"),
            new MediaFormat("mkv"));
        movie.MarkNotFound(StagedAt);
        await repository.AddAsync(movie, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);
        return id;
    }

    private static async Task<int[]> ReadOutboxMovieIdsAsync(
        LamuFlixDbContext context,
        CancellationToken cancellationToken)
    {
        var payloads = await context.OutboxMessages.AsNoTracking()
            .Select(message => message.Payload)
            .ToListAsync(cancellationToken);
        var ids = new List<int>(payloads.Count);
        foreach (var payload in payloads)
        {
            var request = JsonSerializer.Deserialize<EnrichmentRequested>(payload, WebDefaults);
            if (request is not null)
            {
                ids.Add(request.MovieId.Value);
            }
        }

        ids.Sort();
        return [.. ids];
    }

    private LamuFlixDbContext CreateContextWithOutboxInsertFailure()
    {
        var options = new DbContextOptionsBuilder<LamuFlixDbContext>()
            .UseNpgsql(fixture.ConnectionString, npgsql =>
            {
                npgsql.UseVector();
                npgsql.MaxBatchSize(1);
            })
            .AddInterceptors(new OutboxInsertFailureInterceptor())
            .Options;
        return new LamuFlixDbContext(options);
    }

    private sealed class OutboxInsertFailureInterceptor : DbCommandInterceptor
    {
        public const string FailureMessage = "controlled outbox insert failure";

        public override InterceptionResult<DbDataReader> ReaderExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result)
        {
            ThrowWhenOutboxInsert(command);
            return result;
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            ThrowWhenOutboxInsert(command);
            return ValueTask.FromResult(result);
        }

        public override InterceptionResult<int> NonQueryExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result)
        {
            ThrowWhenOutboxInsert(command);
            return result;
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            ThrowWhenOutboxInsert(command);
            return ValueTask.FromResult(result);
        }

        private static void ThrowWhenOutboxInsert(DbCommand command)
        {
            if (command.CommandText.Contains("outbox_messages", StringComparison.OrdinalIgnoreCase)
                && command.CommandText.Contains("INSERT", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(FailureMessage);
            }
        }
    }
}
