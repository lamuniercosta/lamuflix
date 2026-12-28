using System;
using System.Data.Common;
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
using Shouldly;
using Xunit;

namespace LamuFlix.IntegrationTests;

[Collection(nameof(PostgresCollection))]
public sealed class MarkedTitleCarryOverTests(PostgresFixture fixture) : IAsyncLifetime
{
    private const int MarkedId = 1301;
    private static readonly DateTimeOffset RecordedAt = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);

    public async ValueTask InitializeAsync() => await fixture.ResetAsync(TestContext.Current.CancellationToken);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Liked_EmptyReviewAndUnwatched_FillsBothAndCleansUpAtomically()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        var id = await SeedAsync(OutsideLibraryChoice.Liked, isWatched: false, Review.None, ct);
        await using var context = fixture.CreateMigratedContext();

        // act
        await ApplyAsync(context, id, ct);

        // assert
        var movie = await MovieAsync(id, ct);
        movie.Review.ShouldBe(Review.Liked);
        movie.IsWatched.ShouldBeTrue();
        movie.TmdbId.ShouldBe(MarkedId);
        (await ChoiceCountAsync(ct)).ShouldBe(0);
        (await RowCountAsync(ct)).ShouldBe(0);
    }

    [Fact]
    public async Task Liked_ExistingReviewAndUnwatched_PreservesReviewAndFillsWatched()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        var id = await SeedAsync(OutsideLibraryChoice.Liked, isWatched: false, Review.Liked, ct);
        await using var context = fixture.CreateMigratedContext();

        // act
        await ApplyAsync(context, id, ct);

        // assert
        var movie = await MovieAsync(id, ct);
        movie.Review.ShouldBe(Review.Liked);
        movie.IsWatched.ShouldBeTrue();
        (await ChoiceCountAsync(ct)).ShouldBe(0);
        (await RowCountAsync(ct)).ShouldBe(0);
    }

    [Fact]
    public async Task Watched_UnwatchedMovie_SetsWatchedOnlyAndCleansUp()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        var id = await SeedAsync(OutsideLibraryChoice.Watched, isWatched: false, Review.None, ct);
        await using var context = fixture.CreateMigratedContext();

        // act
        await ApplyAsync(context, id, ct);

        // assert
        var movie = await MovieAsync(id, ct);
        movie.IsWatched.ShouldBeTrue();
        movie.Review.ShouldBe(Review.None);
        (await ChoiceCountAsync(ct)).ShouldBe(0);
        (await RowCountAsync(ct)).ShouldBe(0);
    }

    [Fact]
    public async Task Watched_AlreadyWatchedMovieWithReview_PreservesExistingValues()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        var id = await SeedAsync(OutsideLibraryChoice.Watched, isWatched: true, Review.Liked, ct);
        await using var context = fixture.CreateMigratedContext();

        // act
        await ApplyAsync(context, id, ct);

        // assert
        var movie = await MovieAsync(id, ct);
        movie.IsWatched.ShouldBeTrue();
        movie.Review.ShouldBe(Review.Liked);
        (await ChoiceCountAsync(ct)).ShouldBe(0);
    }

    [Fact]
    public async Task NotInterested_ChangesNoUserStateButCleansUpChoiceAndRows()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        var id = await SeedAsync(OutsideLibraryChoice.NotInterested, isWatched: false, Review.None, ct);
        await using var context = fixture.CreateMigratedContext();

        // act
        await ApplyAsync(context, id, ct);

        // assert
        var movie = await MovieAsync(id, ct);
        movie.IsWatched.ShouldBeFalse();
        movie.Review.ShouldBe(Review.None);
        movie.TmdbId.ShouldBe(MarkedId);
        (await ChoiceCountAsync(ct)).ShouldBe(0);
        (await RowCountAsync(ct)).ShouldBe(0);
    }

    [Fact]
    public async Task CarryOver_Failure_LeavesMovieChoiceAndRowsUntouchedAndRetrySucceeds()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        var id = await SeedAsync(OutsideLibraryChoice.Liked, isWatched: false, Review.None, ct);
        await using var failing = FailingContext();
        var command = new ApplyEnrichmentResultCommand(
            id,
            new MetadataLookupResult.Found(new MovieMetadata("Carry over", tmdbId: MarkedId)));

        // act
        await Should.ThrowAsync<InvalidOperationException>(() =>
            new ApplyEnrichmentResultCommandHandler(Repository(failing), TimeProvider.System)
                .HandleAsync(command, ct));
        var unchanged = await MovieAsync(id, ct);
        unchanged.Review.ShouldBe(Review.None);
        unchanged.IsWatched.ShouldBeFalse();
        unchanged.TmdbId.ShouldBeNull();
        unchanged.MetadataTitle.ShouldBeNull();
        (await ChoiceCountAsync(ct)).ShouldBe(1);
        (await RowCountAsync(ct)).ShouldBe(1);
        await using var retryContext = fixture.CreateMigratedContext();
        await ApplyAsync(retryContext, id, ct);

        // assert
        var movie = await MovieAsync(id, ct);
        movie.Review.ShouldBe(Review.Liked);
        movie.IsWatched.ShouldBeTrue();
        movie.TmdbId.ShouldBe(MarkedId);
        (await ChoiceCountAsync(ct)).ShouldBe(0);
        (await RowCountAsync(ct)).ShouldBe(0);
    }

    [Fact]
    public async Task CarryOver_RepeatedEnrichment_ChangesNothing()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        var id = await SeedAsync(OutsideLibraryChoice.Liked, isWatched: false, Review.None, ct);
        await using var context = fixture.CreateMigratedContext();
        await ApplyAsync(context, id, ct);
        var afterFirst = await MovieAsync(id, ct);

        // act
        await using (var reset = fixture.CreateMigratedContext())
        {
            await reset.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE movies SET status = 0 WHERE id = {id.Value}",
                ct);
        }

        await using var repeatContext = fixture.CreateMigratedContext();
        await ApplyAsync(repeatContext, id, ct);

        // assert
        var afterRepeat = await MovieAsync(id, ct);
        afterRepeat.IsWatched.ShouldBe(afterFirst.IsWatched);
        afterRepeat.Review.ShouldBe(afterFirst.Review);
        afterRepeat.TmdbId.ShouldBe(MarkedId);
        afterRepeat.MetadataTitle.ShouldBe("Carry over");
        (await ChoiceCountAsync(ct)).ShouldBe(0);
        (await RowCountAsync(ct)).ShouldBe(0);
    }

    private static EfMovieRepository Repository(LamuFlixDbContext context) =>
        new(
            context,
            TimeProvider.System,
            Options.Create(new EnrichmentOptions { ClaimLease = TimeSpan.FromMinutes(5) }),
            new RecordingEnrichmentStatusNotifier(),
            NullLogger<EfMovieRepository>.Instance);

    private LamuFlixDbContext FailingContext()
    {
        var options = new DbContextOptionsBuilder<LamuFlixDbContext>()
            .UseNpgsql(fixture.ConnectionString, postgres => postgres.UseVector())
            .AddInterceptors(new FailOnChoiceDeleteInterceptor())
            .Options;
        return new LamuFlixDbContext(options);
    }

    private static Task ApplyAsync(LamuFlixDbContext context, MovieId id, CancellationToken ct) =>
        new ApplyEnrichmentResultCommandHandler(Repository(context), TimeProvider.System)
            .HandleAsync(
                new ApplyEnrichmentResultCommand(
                    id,
                    new MetadataLookupResult.Found(new MovieMetadata("Carry over", tmdbId: MarkedId))),
                ct);

    private async Task<MovieId> SeedAsync(
        OutsideLibraryChoice choice,
        bool isWatched,
        Review review,
        CancellationToken ct)
    {
        await using var seed = fixture.CreateMigratedContext();
        var repository = Repository(seed);
        var id = await repository.NextIdentityAsync(ct);
        var movie = Movie.Rehydrate(
            id,
            "Pending",
            new LibraryPath($"C:/library/pending-{id.Value}.mkv"),
            new MediaFormat("mkv"),
            false,
            null,
            EnrichmentStatus.Pending,
            null,
            0,
            null,
            null,
            isWatched: isWatched,
            review: review);
        await repository.AddAsync(movie, ct);
        await repository.SaveChangesAsync(ct);
        seed.OutsideLibraryChoices.Add(new OutsideLibraryChoiceRecord
        {
            TmdbId = MarkedId,
            Choice = choice,
            Title = "Marked title",
            RecordedAtUtc = RecordedAt,
        });
        seed.MarkedTitleRecommendations.Add(new MarkedTitleRecommendationRecord
        {
            MarkedTmdbId = MarkedId,
            RecommendedTmdbId = 1401,
            Title = "Stored recommendation",
        });
        await seed.SaveChangesAsync(ct);
        return id;
    }

    private async Task<MovieRecord> MovieAsync(MovieId id, CancellationToken ct)
    {
        await using var verification = fixture.CreateMigratedContext();
        return await verification.Movies.AsNoTracking().SingleAsync(movie => movie.Id == id, ct);
    }

    private async Task<int> ChoiceCountAsync(CancellationToken ct)
    {
        await using var verification = fixture.CreateMigratedContext();
        return await verification.OutsideLibraryChoices.AsNoTracking().CountAsync(ct);
    }

    private async Task<int> RowCountAsync(CancellationToken ct)
    {
        await using var verification = fixture.CreateMigratedContext();
        return await verification.MarkedTitleRecommendations.AsNoTracking().CountAsync(ct);
    }

    private sealed class FailOnChoiceDeleteInterceptor : DbCommandInterceptor
    {
        public override InterceptionResult<int> NonQueryExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result)
        {
            ThrowWhenDeleting(command);
            return result;
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            ThrowWhenDeleting(command);
            return ValueTask.FromResult(result);
        }

        private static void ThrowWhenDeleting(DbCommand command)
        {
            if (command.CommandText.Contains("outside_library_choices", StringComparison.OrdinalIgnoreCase)
                && command.CommandText.Contains("DELETE", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("controlled choice delete failure");
            }
        }
    }
}
