using System;
using System.Linq;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Subtitles;
using LamuFlix.Core.Options;
using LamuFlix.Core.Ports;
using LamuFlix.Infrastructure.Persistence;
using LamuFlix.Infrastructure.Persistence.Records;
using LamuFlix.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shouldly;
using Xunit;

namespace LamuFlix.IntegrationTests;

[Collection(nameof(PostgresCollection))]
public sealed class EfSubtitleDownloadRecordStoreTests(PostgresFixture fixture) : IAsyncLifetime
{
    private static readonly DateTimeOffset FirstDownload = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);

    public async ValueTask InitializeAsync() => await fixture.ResetAsync(TestContext.Current.CancellationToken);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task UpsertAsync_CanonicalPaths_KeepAdjacentAndSubsPathsDistinctWithExactSegments()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var movieId = new MovieId(10);
        await using var context = fixture.CreateMigratedContext();
        var store = new EfSubtitleDownloadStore(context);

        SubtitleDownloadPath.Canonicalize(@"Subs\Film-en.srt").ShouldBe("Subs/Film-en.srt");

        await store.UpsertAsync(
            Download(movieId, "Film-en.srt", "provider-adjacent", "Adjacent release"),
            cancellationToken);
        await store.UpsertAsync(
            Download(movieId, SubtitleDownloadPath.Canonicalize(@"Subs\Film-Éñ.srt"), "provider-unicode", "Unicode release"),
            cancellationToken);
        await store.UpsertAsync(
            Download(movieId, SubtitleDownloadPath.Canonicalize(@"Subs\Film-en.srt"), "provider-subs", "Subs release"),
            cancellationToken);

        var rows = await store.ReadByMovieAsync(movieId, cancellationToken);
        rows.Count.ShouldBe(3);
        rows.Single(row => row.RelativePath == "Film-en.srt").ProviderId.ShouldBe("provider-adjacent");
        rows.Single(row => row.RelativePath == "Subs/Film-Éñ.srt").ProviderId.ShouldBe("provider-unicode");
        rows.Single(row => row.RelativePath == "Subs/Film-en.srt").ProviderId.ShouldBe("provider-subs");
    }

    [Fact]
    public async Task ReadByMovieAsync_ReadsFullRecordFromAnotherContextAndIsolatesMovies()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var expected = Download(
            new MovieId(20),
            "Subs/Film-en.srt",
            "provider-a",
            "Release with spaces & symbols",
            matchPercent: 87,
            downloadedAtUtc: FirstDownload.AddHours(3));
        var otherMovie = Download(new MovieId(21), expected.RelativePath, "provider-b", "Other movie release");

        await using (var writeContext = fixture.CreateMigratedContext())
        {
            var store = new EfSubtitleDownloadStore(writeContext);
            await store.UpsertAsync(expected, cancellationToken);
            await store.UpsertAsync(otherMovie, cancellationToken);
        }

        await using var readContext = fixture.CreateMigratedContext();
        var rows = await new EfSubtitleDownloadStore(readContext)
            .ReadByMovieAsync(expected.MovieId, cancellationToken);

        rows.Count.ShouldBe(1);
        AssertCompleteRow(rows.Single(), expected);
    }

    [Fact]
    public async Task ReadByMovieAsync_RoundTripsNullMatchPercentAndReleaseName()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var expected = Download(
            new MovieId(22),
            "Film-en.srt",
            "provider-without-score",
            releaseName: null,
            matchPercent: null,
            downloadedAtUtc: FirstDownload.AddHours(5));

        await using (var writeContext = fixture.CreateMigratedContext())
        {
            await new EfSubtitleDownloadStore(writeContext).UpsertAsync(expected, cancellationToken);
        }

        await using var readContext = fixture.CreateMigratedContext();
        var rows = await new EfSubtitleDownloadStore(readContext)
            .ReadByMovieAsync(expected.MovieId, cancellationToken);

        rows.Count.ShouldBe(1);
        AssertCompleteRow(rows.Single(), expected);
    }

    [Fact]
    public async Task UpsertAsync_SameKey_ReplacesTheEntirePreviouslyCommittedRow()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var movieId = new MovieId(30);
        var initial = Download(movieId, "Subs/Film-en.srt", "old-provider", "Old release", 40, false, FirstDownload);
        var replacement = Download(
            movieId,
            initial.RelativePath,
            "new-provider",
            "New release",
            99,
            true,
            FirstDownload.AddHours(1),
            "fr");

        await using var context = fixture.CreateMigratedContext();
        var store = new EfSubtitleDownloadStore(context);
        await store.UpsertAsync(initial, cancellationToken);
        await store.UpsertAsync(replacement, cancellationToken);

        var rows = await store.ReadByMovieAsync(movieId, cancellationToken);
        rows.Count.ShouldBe(1);
        AssertCompleteRow(rows.Single(), replacement);
    }

    [Fact]
    public async Task UpsertAsync_ConcurrentWritersFromSeparateContexts_LeaveOneCompleteRow()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var movieId = new MovieId(40);
        var first = Download(
            movieId,
            "Subs/Film-en.srt",
            "writer-one",
            "Writer one release",
            70,
            true,
            FirstDownload.AddHours(2));
        var second = Download(
            movieId,
            first.RelativePath,
            "writer-two",
            "Writer two release",
            95,
            false,
            FirstDownload.AddHours(4),
            "fr");
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        async Task WriteAsync(SubtitleDownloadProvenance download)
        {
            await gate.Task.WaitAsync(cancellationToken);
            await using var context = fixture.CreateMigratedContext();
            await new EfSubtitleDownloadStore(context).UpsertAsync(download, cancellationToken);
        }

        var writes = new[] { WriteAsync(first), WriteAsync(second) };
        gate.SetResult();
        await Task.WhenAll(writes);

        await using var readContext = fixture.CreateMigratedContext();
        var rows = await new EfSubtitleDownloadStore(readContext)
            .ReadByMovieAsync(movieId, cancellationToken);

        rows.Count.ShouldBe(1);
        var committed = rows.Single();
        Assert.True(
            committed.Equals(first) || committed.Equals(second),
            $"The committed row must be one writer's complete metadata, but was {committed}.");
    }

    [Fact]
    public async Task PersistenceStartup_AppliesTheSubtitleDownloadTableAndBindsTheStore()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var empty = await fixture.CreateEmptyDatabaseContextAsync(cancellationToken);
        var database = empty.Database.GetDbConnection().Database;
        database.ShouldNotBeNullOrWhiteSpace();
        var connectionString = new NpgsqlConnectionStringBuilder(fixture.ConnectionString)
        {
            Database = database,
        }.ConnectionString;

        await using var factory = new ApiHostFactory(
            retainSweeper: false,
            additionalSettings:
            [
                new("ConnectionStrings:DefaultConnection", connectionString),
                new($"{DatabaseOptions.SectionName}:{nameof(DatabaseOptions.ApplyMigrationsOnStartup)}", "true"),
            ],
            disableEnrichmentConsumer: true);

        using var client = factory.CreateClient();
        (await client.GetAsync("/health/live", cancellationToken)).IsSuccessStatusCode.ShouldBeTrue();

        using var scope = factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ISubtitleDownloadRecordStore>()
            .ShouldBeOfType<EfSubtitleDownloadStore>();

        await using var observed = LamuFlixDbContextFactory.OpenContext(connectionString);
        (await observed.Set<SubtitleDownloadRecord>().CountAsync(cancellationToken)).ShouldBe(0);
    }

    private static SubtitleDownloadProvenance Download(
        MovieId movieId,
        string relativePath,
        string providerId,
        string? releaseName,
        int? matchPercent = 80,
        bool matchesMovieHash = true,
        DateTimeOffset? downloadedAtUtc = null,
        string language = "en") =>
        new(
            movieId,
            relativePath,
            providerId,
            releaseName,
            language,
            matchesMovieHash,
            matchPercent,
            downloadedAtUtc ?? FirstDownload);

    private static void AssertCompleteRow(SubtitleDownloadProvenance actual, SubtitleDownloadProvenance expected)
    {
        actual.MovieId.ShouldBe(expected.MovieId);
        actual.RelativePath.ShouldBe(expected.RelativePath);
        actual.ProviderId.ShouldBe(expected.ProviderId);
        actual.ReleaseName.ShouldBe(expected.ReleaseName);
        actual.Language.ShouldBe(expected.Language);
        actual.MatchesMovieHash.ShouldBe(expected.MatchesMovieHash);
        actual.MatchPercent.ShouldBe(expected.MatchPercent);
        actual.DownloadedAtUtc.ShouldBe(expected.DownloadedAtUtc);
    }
}
