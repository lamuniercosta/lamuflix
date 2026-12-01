using System;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Options;
using LamuFlix.Core.Ports;
using LamuFlix.Infrastructure.Persistence;
using LamuFlix.Infrastructure.Persistence.Records;
using LamuFlix.Tests.Common;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Shouldly;
using Xunit;

namespace LamuFlix.IntegrationTests;

public sealed class EnrichmentResultSummaryRepositoryTests(PostgresFixture fixture)
    : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private static readonly DateTimeOffset First = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Second = new(2026, 2, 1, 12, 0, 0, TimeSpan.Zero);

    public async ValueTask InitializeAsync() =>
        await fixture.ResetAsync(TestContext.Current.CancellationToken);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task EmptyTable_ReturnsEmptySummary()
    {
        // arrange
        await using var context = fixture.CreateMigratedContext();
        var repository = Repository(context);

        // act
        var summary = await repository.GetEnrichmentResultSummaryAsync(TestContext.Current.CancellationToken);

        // assert
        summary.LatestEnrichedAt.ShouldBeNull();
        summary.FailedCount.ShouldBe(0);
        summary.MostFrequentCategory.ShouldBeNull();
    }

    [Fact]
    public async Task EnrichedOnly_ReportsLatestEnrichmentTime()
    {
        // arrange
        await using var context = fixture.CreateMigratedContext();
        context.Movies.Add(Movie(1, First));
        context.Movies.Add(Movie(2, Second));
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var repository = Repository(context);

        // act
        var summary = await repository.GetEnrichmentResultSummaryAsync(TestContext.Current.CancellationToken);

        // assert
        summary.LatestEnrichedAt.ShouldBe(Second);
        summary.FailedCount.ShouldBe(0);
        summary.MostFrequentCategory.ShouldBeNull();
    }

    [Fact]
    public async Task MixedFailures_ReportFailureCountAndMostFrequentCategory()
    {
        // arrange
        await using var context = fixture.CreateMigratedContext();
        context.Movies.Add(Movie(1, First));
        context.Movies.Add(Movie(2, null, EnrichmentFailureCategory.ProviderUnavailable));
        context.Movies.Add(Movie(3, null, EnrichmentFailureCategory.RateLimited));
        context.Movies.Add(Movie(4, null, EnrichmentFailureCategory.ProviderUnavailable));
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var repository = Repository(context);

        // act
        var summary = await repository.GetEnrichmentResultSummaryAsync(TestContext.Current.CancellationToken);

        // assert
        summary.LatestEnrichedAt.ShouldBe(First);
        summary.FailedCount.ShouldBe(3);
        summary.MostFrequentCategory.ShouldBe(EnrichmentFailureCategory.ProviderUnavailable);
    }

    [Fact]
    public async Task CategoryTie_UsesCategoryCodeOrder()
    {
        // arrange
        await using var context = fixture.CreateMigratedContext();
        context.Movies.Add(Movie(1, null, EnrichmentFailureCategory.RateLimited));
        context.Movies.Add(Movie(2, null, EnrichmentFailureCategory.ProviderUnavailable));
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var repository = Repository(context);

        // act
        var summary = await repository.GetEnrichmentResultSummaryAsync(TestContext.Current.CancellationToken);

        // assert
        summary.FailedCount.ShouldBe(2);
        summary.MostFrequentCategory.ShouldBe(EnrichmentFailureCategory.ProviderUnavailable);
    }

    private static MovieRecord Movie(
        int id,
        DateTimeOffset? enrichedAt,
        EnrichmentFailureCategory? category = null) =>
        new()
        {
            Id = new MovieId(id),
            Title = $"Movie {id}",
            LibraryPath = new LibraryPath($"X:/library/movie-{id}.mkv"),
            Format = new MediaFormat("mkv"),
            Status = category is null ? EnrichmentStatus.Enriched : EnrichmentStatus.Failed,
            EnrichedAt = enrichedAt,
            EnrichmentFailureCategory = category,
        };

    private static EfMovieRepository Repository(LamuFlixDbContext context) =>
        new(
            context,
            TimeProvider.System,
            Options.Create(new EnrichmentOptions { ClaimLease = TimeSpan.FromMinutes(5) }),
            Substitute.For<IEnrichmentStatusNotifier>(),
            NullLogger<EfMovieRepository>.Instance);
}
