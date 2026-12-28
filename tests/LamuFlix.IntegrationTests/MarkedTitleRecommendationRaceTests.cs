using System;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Enrichment;
using LamuFlix.Core.Features.Recommendations;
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

[Collection(nameof(PostgresCollection))]
public sealed class MarkedTitleRecommendationRaceTests(PostgresFixture fixture)
    : IAsyncLifetime
{
    private const int MarkedId = 1101;
    private const string ReplacementInsertFailure = "controlled replacement insert failure";
    private static readonly DateTimeOffset RecordedAt = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);

    public async ValueTask InitializeAsync() => await fixture.ResetAsync(TestContext.Current.CancellationToken);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task UndoFirst_CommitsBeforeReplacement_LeavesNoRowsAndReplacementIsANoop()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedChoiceAndRowsAsync(ct);
        await using var cleanupContext = fixture.CreateMigratedContext();
        await using var cleanupTransaction = await cleanupContext.Database.BeginTransactionAsync(ct);

        // act
        await ChoiceSource(cleanupContext).RemoveOutsideLibraryChoiceAsync(MarkedId, ct);
        await using var replacementContext = fixture.CreateMigratedContext();
        var replacement = Processor(replacementContext).ReplaceAsync(
            MarkedId,
            [new MarkedTitleRecommendation(1201, "Late page", 2001, null)],
            ct);
        await Task.Delay(300, ct);
        replacement.IsCompleted.ShouldBeFalse();
        await cleanupTransaction.CommitAsync(ct);
        var result = await replacement.WaitAsync(TimeSpan.FromSeconds(30), ct);

        // assert
        result.ShouldBe(MarkedTitleRecommendationProcessResult.Noop());
        (await RowCountAsync(ct)).ShouldBe(0);
        (await ChoiceCountAsync(ct)).ShouldBe(0);
    }

    [Fact]
    public async Task UndoAfterAuthoritativeRecheck_CommitsLastAndRemovesReplacementRows()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedChoiceAndRowsAsync(ct);
        await using var replacementContext = fixture.CreateMigratedContext();
        await using var replacementTransaction = await replacementContext.Database.BeginTransactionAsync(ct);
        var rechecked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var processor = Processor(replacementContext);

        // act
        var replacement = processor.ReplaceAsync(
            MarkedId,
            [new MarkedTitleRecommendation(1202, "Committed first", 2002, "/first.jpg")],
            ct,
            async () =>
            {
                rechecked.TrySetResult();
                await release.Task.WaitAsync(ct);
            });
        await rechecked.Task.WaitAsync(TimeSpan.FromSeconds(30), ct);
        await using var cleanupContext = fixture.CreateMigratedContext();
        var cleanup = ChoiceSource(cleanupContext).RemoveOutsideLibraryChoiceAsync(MarkedId, ct);
        await Task.Delay(300, ct);
        cleanup.IsCompleted.ShouldBeFalse();
        release.TrySetResult();
        await replacement.WaitAsync(TimeSpan.FromSeconds(30), ct);
        await replacementTransaction.CommitAsync(ct);
        await cleanup.WaitAsync(TimeSpan.FromSeconds(30), ct);

        // assert
        (await RowCountAsync(ct)).ShouldBe(0);
        (await ChoiceCountAsync(ct)).ShouldBe(0);
    }

    [Fact]
    public async Task CarryOverFirst_CommitsBeforeReplacement_LeavesNoRowsAndReplacementIsANoop()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        var movieId = await SeedPendingMovieAsync(ct);
        await SeedChoiceAndRowsAsync(ct);
        await using var cleanupContext = fixture.CreateMigratedContext();
        var handler = new ApplyEnrichmentResultCommandHandler(Repository(cleanupContext), TimeProvider.System);

        // act
        await handler.HandleAsync(
            new ApplyEnrichmentResultCommand(
                movieId,
                new MetadataLookupResult.Found(new MovieMetadata("Carry first", tmdbId: MarkedId))),
            ct);
        await using var replacementContext = fixture.CreateMigratedContext();
        var replacement = Processor(replacementContext).ReplaceAsync(
            MarkedId,
            [new MarkedTitleRecommendation(1203, "Late page", 2003, null)],
            ct);
        var result = await replacement.WaitAsync(TimeSpan.FromSeconds(30), ct);

        // assert
        result.ShouldBe(MarkedTitleRecommendationProcessResult.Noop());
        (await RowCountAsync(ct)).ShouldBe(0);
        (await ChoiceCountAsync(ct)).ShouldBe(0);
        await using var verification = fixture.CreateMigratedContext();
        (await verification.Movies.AsNoTracking().SingleAsync(movie => movie.Id == movieId, ct)).TmdbId
            .ShouldBe(MarkedId);
    }

    [Fact]
    public async Task CarryOverAfterAuthoritativeRecheck_CommitsLastAndRemovesReplacementRows()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        var movieId = await SeedPendingMovieAsync(ct);
        await SeedChoiceAndRowsAsync(ct);
        await using var replacementContext = fixture.CreateMigratedContext();
        await using var replacementTransaction = await replacementContext.Database.BeginTransactionAsync(ct);
        var rechecked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var processor = Processor(replacementContext);

        // act
        var replacement = processor.ReplaceAsync(
            MarkedId,
            [new MarkedTitleRecommendation(1204, "Committed first", 2004, "/first.jpg")],
            ct,
            async () =>
            {
                rechecked.TrySetResult();
                await release.Task.WaitAsync(ct);
            });
        await rechecked.Task.WaitAsync(TimeSpan.FromSeconds(30), ct);
        await using var cleanupContext = fixture.CreateMigratedContext();
        var handler = new ApplyEnrichmentResultCommandHandler(Repository(cleanupContext), TimeProvider.System);
        var cleanup = handler.HandleAsync(
            new ApplyEnrichmentResultCommand(
                movieId,
                new MetadataLookupResult.Found(new MovieMetadata("Carry last", tmdbId: MarkedId))),
            ct);
        await Task.Delay(300, ct);
        cleanup.IsCompleted.ShouldBeFalse();
        release.TrySetResult();
        await replacement.WaitAsync(TimeSpan.FromSeconds(30), ct);
        await replacementTransaction.CommitAsync(ct);
        await cleanup.WaitAsync(TimeSpan.FromSeconds(30), ct);

        // assert
        (await RowCountAsync(ct)).ShouldBe(0);
        (await ChoiceCountAsync(ct)).ShouldBe(0);
        await using var verification = fixture.CreateMigratedContext();
        (await verification.Movies.AsNoTracking().SingleAsync(movie => movie.Id == movieId, ct)).TmdbId
            .ShouldBe(MarkedId);
    }

    [Fact]
    public async Task ReplacementFailure_RollsBackPriorRowsAndRetrySucceeds()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedChoiceAndRowsAsync(ct);
        var options = new DbContextOptionsBuilder<LamuFlixDbContext>()
            .UseNpgsql(fixture.ConnectionString, postgres => postgres.UseVector())
            .AddInterceptors(new FailOnReplacementInsertInterceptor())
            .Options;
        await using var failing = new LamuFlixDbContext(options);

        // act
        var failure = await Should.ThrowAsync<Exception>(() => Processor(failing).ReplaceAsync(
            MarkedId,
            [new MarkedTitleRecommendation(1205, "Uncommitted page", 2005, null)],
            ct));
        failure.GetBaseException().Message.ShouldBe(ReplacementInsertFailure);
        (await RowCountAsync(ct)).ShouldBe(1);
        await using (var afterFailure = fixture.CreateMigratedContext())
        {
            (await afterFailure.MarkedTitleRecommendations.AsNoTracking().SingleAsync(ct)).Title
                .ShouldBe("Earlier page");
        }

        await using var retry = fixture.CreateMigratedContext();
        var result = await Processor(retry).ReplaceAsync(
            MarkedId,
            [new MarkedTitleRecommendation(1206, "Retried page", 2006, null)],
            ct);

        // assert
        result.ShouldBe(MarkedTitleRecommendationProcessResult.Completed());
        (await RowCountAsync(ct)).ShouldBe(1);
        await using var verification = fixture.CreateMigratedContext();
        (await verification.MarkedTitleRecommendations.AsNoTracking().SingleAsync(ct)).Title
            .ShouldBe("Retried page");
    }

    private sealed class FailOnReplacementInsertInterceptor : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            ThrowWhenInserting(command);
            return ValueTask.FromResult(result);
        }

        public override InterceptionResult<int> NonQueryExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result)
        {
            ThrowWhenInserting(command);
            return result;
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            ThrowWhenInserting(command);
            return ValueTask.FromResult(result);
        }

        private static void ThrowWhenInserting(DbCommand command)
        {
            if (command.CommandText.Contains("marked_title_recommendations", StringComparison.OrdinalIgnoreCase)
                && command.CommandText.Contains("INSERT", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(ReplacementInsertFailure);
            }
        }
    }

    private static EfRecommendationCandidateSource ChoiceSource(LamuFlixDbContext context) =>
        new(context, choiceStore: new EfOutsideLibraryChoiceStore(context, TimeProvider.System));

    private static MarkedTitleRecommendationProcessor Processor(LamuFlixDbContext context)
    {
        var fetcher = Substitute.For<IMarkedTitleRecommendationFetcher>();
        return new MarkedTitleRecommendationProcessor(
            context,
            new EfOutsideLibraryChoiceStore(context, TimeProvider.System),
            fetcher);
    }

    private static EfMovieRepository Repository(LamuFlixDbContext context) =>
        new(
            context,
            TimeProvider.System,
            Options.Create(new EnrichmentOptions { ClaimLease = TimeSpan.FromMinutes(5) }),
            new RecordingEnrichmentStatusNotifier(),
            NullLogger<EfMovieRepository>.Instance);

    private async Task SeedChoiceAndRowsAsync(CancellationToken ct)
    {
        await using var seed = fixture.CreateMigratedContext();
        seed.OutsideLibraryChoices.Add(new OutsideLibraryChoiceRecord
        {
            TmdbId = MarkedId,
            Choice = OutsideLibraryChoice.Liked,
            Title = "Marked title",
            RecordedAtUtc = RecordedAt,
        });
        seed.MarkedTitleRecommendations.Add(new MarkedTitleRecommendationRecord
        {
            MarkedTmdbId = MarkedId,
            RecommendedTmdbId = 1199,
            Title = "Earlier page",
        });
        await seed.SaveChangesAsync(ct);
    }

    private async Task<MovieId> SeedPendingMovieAsync(CancellationToken ct)
    {
        await using var seed = fixture.CreateMigratedContext();
        var repository = Repository(seed);
        var id = await repository.NextIdentityAsync(ct);
        await repository.AddAsync(
            Movie.Create(id, "Pending", new LibraryPath("C:/library/pending.mkv"), new MediaFormat("mkv")),
            ct);
        await repository.SaveChangesAsync(ct);
        return id;
    }

    private async Task<int> RowCountAsync(CancellationToken ct)
    {
        await using var verification = fixture.CreateMigratedContext();
        return await verification.MarkedTitleRecommendations.AsNoTracking().CountAsync(ct);
    }

    private async Task<int> ChoiceCountAsync(CancellationToken ct)
    {
        await using var verification = fixture.CreateMigratedContext();
        return await verification.OutsideLibraryChoices.AsNoTracking().CountAsync(ct);
    }
}
