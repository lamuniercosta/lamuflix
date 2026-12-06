using System;
using System.Data.Common;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FsCheck;
using FsCheck.Fluent;
using LamuFlix.Core.Domain;
using LamuFlix.Infrastructure.Persistence;
using LamuFlix.Infrastructure.Persistence.Records;
using LamuFlix.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;
using Shouldly;
using Xunit;

namespace LamuFlix.IntegrationTests;

[Collection(nameof(PostgresCollection))]
public sealed class EfOutsideLibraryChoiceStoreTests(PostgresFixture fixture) : IAsyncLifetime
{
    private static readonly DateTimeOffset FirstRecordedAt = new(2026, 12, 6, 10, 0, 0, TimeSpan.Zero);

    private static readonly DateTimeOffset LaterRecordedAt = FirstRecordedAt.AddHours(1);

    public async ValueTask InitializeAsync() => await fixture.ResetAsync(TestContext.Current.CancellationToken);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task RecordAsync_MigrationApplied_EnforcesUniqueTmdbId()
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var context = fixture.CreateMigratedContext();
        var migrations = await context.Database.GetAppliedMigrationsAsync(cancellationToken);
        migrations.Any(migration => migration.EndsWith("_AddOutsideLibraryChoices", StringComparison.Ordinal))
            .ShouldBeTrue();
        context.Set<OutsideLibraryChoiceRecord>().Add(ChoiceEntity(701, OutsideLibraryChoice.Liked, FirstRecordedAt));
        await context.SaveChangesAsync(cancellationToken);

        // act
        await using var duplicateContext = fixture.CreateMigratedContext();
        duplicateContext.Set<OutsideLibraryChoiceRecord>()
            .Add(ChoiceEntity(701, OutsideLibraryChoice.Watched, LaterRecordedAt));
        var failure = await Should.ThrowAsync<DbUpdateException>(
            () => duplicateContext.SaveChangesAsync(cancellationToken));

        // assert
        failure.InnerException.ShouldBeOfType<PostgresException>().SqlState.ShouldBe("23505");
    }

    [Theory]
    [InlineData("liked", "liked")]
    [InlineData("watched", "watched")]
    [InlineData("notInterested", "not-interested")]
    public async Task RecordAsync_EveryWireValue_PersistsAndReadsBackTheStoredValue(string wireValue, string storedValue)
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var parsed = OutsideLibraryChoice.FromName(wireValue);
        await using var context = fixture.CreateMigratedContext();
        await SeedContributionAsync(context, 710, "Local snapshot", 2024, "/poster.jpg", cancellationToken);
        var store = Store(context, FirstRecordedAt);

        // act
        var recorded = await store.RecordAsync(710, parsed, cancellationToken);
        await using var readContext = fixture.CreateMigratedContext();
        var readBack = await Store(readContext, FirstRecordedAt).ReadAsync(710, cancellationToken);

        // assert
        recorded.Choice.ShouldBe(parsed);
        readBack.ShouldNotBeNull();
        readBack.Choice.StoredValue.ShouldBe(storedValue);
        readBack.Choice.WireValue.ShouldBe(wireValue);
        readBack.Title.ShouldBe("Local snapshot");
        readBack.ReleaseYear.ShouldBe(2024);
        readBack.PosterPath.ShouldBe("/poster.jpg");
        readBack.RecordedAtUtc.ShouldBe(FirstRecordedAt);
    }

    [Fact]
    public async Task RecordAsync_IdenticalRepeatAfterClockAndSnapshotChange_PreservesOriginalRow()
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var context = fixture.CreateMigratedContext();
        await SeedContributionAsync(context, 720, "Original title", 2001, "/original.jpg", cancellationToken);
        await Store(context, FirstRecordedAt).RecordAsync(720, OutsideLibraryChoice.Liked, cancellationToken);
        var contribution = await context.Set<MovieRecommendationRecord>()
            .SingleAsync(row => row.RecommendedTmdbId == 720, cancellationToken);
        contribution.Title = "Changed title";
        contribution.ReleaseYear = 2099;
        contribution.PosterPath = "/changed.jpg";
        await context.SaveChangesAsync(cancellationToken);

        // act
        await Store(context, LaterRecordedAt).RecordAsync(720, OutsideLibraryChoice.Liked, cancellationToken);

        // assert
        await using var readContext = fixture.CreateMigratedContext();
        var rows = await readContext.Set<OutsideLibraryChoiceRecord>().ToListAsync(cancellationToken);
        rows.Count.ShouldBe(1);
        var stored = rows.Single();
        stored.Choice.ShouldBe(OutsideLibraryChoice.Liked);
        stored.Title.ShouldBe("Original title");
        stored.ReleaseYear.ShouldBe(2001);
        stored.PosterPath.ShouldBe("/original.jpg");
        stored.RecordedAtUtc.ShouldBe(FirstRecordedAt);
    }

    [Fact]
    public async Task RecordAsync_DifferentChoice_ReplacesTheSameRow()
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var context = fixture.CreateMigratedContext();
        await SeedContributionAsync(context, 730, "Replacement source", 2010, "/new.jpg", cancellationToken);
        var store = Store(context, FirstRecordedAt);
        await store.RecordAsync(730, OutsideLibraryChoice.Liked, cancellationToken);

        // act
        await Store(context, LaterRecordedAt)
            .RecordAsync(730, OutsideLibraryChoice.NotInterested, cancellationToken);

        // assert
        await using var readContext = fixture.CreateMigratedContext();
        var rows = await readContext.Set<OutsideLibraryChoiceRecord>().ToListAsync(cancellationToken);
        rows.Count.ShouldBe(1);
        var stored = rows.Single();
        stored.Choice.ShouldBe(OutsideLibraryChoice.NotInterested);
        stored.Choice.StoredValue.ShouldBe("not-interested");
        stored.RecordedAtUtc.ShouldBe(LaterRecordedAt);
        stored.Title.ShouldBe("Replacement source");
    }

    [Fact]
    public async Task RecordAsync_NoLocalContribution_StoresNullableSnapshotFields()
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var context = fixture.CreateMigratedContext();
        var store = Store(context, FirstRecordedAt);

        // act
        var recorded = await store.RecordAsync(740, OutsideLibraryChoice.Watched, cancellationToken);

        // assert
        recorded.Title.ShouldBeNull();
        recorded.ReleaseYear.ShouldBeNull();
        recorded.PosterPath.ShouldBeNull();
        await using var readContext = fixture.CreateMigratedContext();
        var stored = await Store(readContext, FirstRecordedAt).ReadAsync(740, cancellationToken);
        stored.ShouldNotBeNull();
        stored.Choice.ShouldBe(OutsideLibraryChoice.Watched);
        stored.RecordedAtUtc.ShouldBe(FirstRecordedAt);
        stored.Title.ShouldBeNull();
        stored.ReleaseYear.ShouldBeNull();
        stored.PosterPath.ShouldBeNull();
    }

    [Fact]
    public async Task RemoveAsync_ExistingAndMissingChoice_LeavesNoRow()
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var context = fixture.CreateMigratedContext();
        var store = Store(context, FirstRecordedAt);
        await store.RecordAsync(750, OutsideLibraryChoice.Liked, cancellationToken);

        // act
        await store.RemoveAsync(750, cancellationToken);
        await store.RemoveAsync(750, cancellationToken);

        // assert
        await using var readContext = fixture.CreateMigratedContext();
        (await Store(readContext, FirstRecordedAt).ReadAsync(750, cancellationToken)).ShouldBeNull();
        (await readContext.Set<OutsideLibraryChoiceRecord>().CountAsync(cancellationToken)).ShouldBe(0);
    }

    [Fact]
    public async Task RecordAsync_ConcurrentFirstWritesFromSeparateContexts_BothSucceedWithOneRow()
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        async Task<OutsideLibraryChoiceRecord> WriteAsync(int tmdbId, OutsideLibraryChoice choice)
        {
            await gate.Task.WaitAsync(cancellationToken);
            await using var context = fixture.CreateMigratedContext();
            return await Store(context, FirstRecordedAt).RecordAsync(tmdbId, choice, cancellationToken);
        }

        // act
        var writes = new[]
        {
            WriteAsync(760, OutsideLibraryChoice.Liked),
            WriteAsync(760, OutsideLibraryChoice.Watched),
        };
        gate.SetResult();
        var committed = await Task.WhenAll(writes);

        // assert
        committed.Length.ShouldBe(2);
        await using var readContext = fixture.CreateMigratedContext();
        var rows = await readContext.Set<OutsideLibraryChoiceRecord>().ToListAsync(cancellationToken);
        rows.Count.ShouldBe(1);
        rows.Single().Choice.ShouldBeOneOf(OutsideLibraryChoice.Liked, OutsideLibraryChoice.Watched);
    }

    [Fact]
    public async Task RecordAsync_RepeatRacingReplacement_SerializesToOneRowWithoutUniqueKeyFailure()
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var context = fixture.CreateMigratedContext();
        await Store(context, FirstRecordedAt).RecordAsync(770, OutsideLibraryChoice.Liked, cancellationToken);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        async Task WriteAsync(OutsideLibraryChoice choice, DateTimeOffset recordedAtUtc)
        {
            await gate.Task.WaitAsync(cancellationToken);
            await using var writeContext = fixture.CreateMigratedContext();
            await Store(writeContext, recordedAtUtc).RecordAsync(770, choice, cancellationToken);
        }

        // act
        var writes = new[]
        {
            WriteAsync(OutsideLibraryChoice.Liked, LaterRecordedAt),
            WriteAsync(OutsideLibraryChoice.NotInterested, LaterRecordedAt),
        };
        gate.SetResult();
        await Task.WhenAll(writes);

        // assert
        await using var readContext = fixture.CreateMigratedContext();
        var rows = await readContext.Set<OutsideLibraryChoiceRecord>().ToListAsync(cancellationToken);
        rows.Count.ShouldBe(1);
        rows.Single().Choice.ShouldBeOneOf(OutsideLibraryChoice.Liked, OutsideLibraryChoice.NotInterested);
    }

    [Fact]
    public async Task RecordAsync_DeleteBetweenWriteAndReadback_ReportsSuccess()
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var seedContext = fixture.CreateMigratedContext();
        await SeedContributionAsync(seedContext, 780, "Raced snapshot", 2015, "/raced.jpg", cancellationToken);
        var connectionString = fixture.FullConnectionString(seedContext);
        var options = new DbContextOptionsBuilder<LamuFlixDbContext>()
            .UseNpgsql(connectionString, builder => builder.UseVector())
            .AddInterceptors(new DeleteAfterUpsertInterceptor(connectionString, 780))
            .Options;
        await using var recordContext = new LamuFlixDbContext(options);
        var store = new EfOutsideLibraryChoiceStore(recordContext, new FixedTimeProvider(FirstRecordedAt));

        // act
        var recorded = await store.RecordAsync(780, OutsideLibraryChoice.Liked, cancellationToken);

        // assert
        recorded.TmdbId.ShouldBe(780);
        recorded.Choice.ShouldBe(OutsideLibraryChoice.Liked);
        recorded.Title.ShouldBe("Raced snapshot");
        recorded.ReleaseYear.ShouldBe(2015);
        recorded.PosterPath.ShouldBe("/raced.jpg");
        recorded.RecordedAtUtc.ShouldBe(FirstRecordedAt);
        await using var readContext = fixture.CreateMigratedContext();
        (await Store(readContext, FirstRecordedAt).ReadAsync(780, cancellationToken)).ShouldBeNull();
    }

    [Fact]
    [Trait("Category", "Property")]
    public void RecordAsync_IdenticalRepeat_PreservesRowForAnyGeneratedChoice()
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;

        // assert
        var property = Prop.ForAll(
            Arb.From(Gen.Choose(0, int.MaxValue)),
            seed => CheckIdenticalRepeatPreservesRow(seed, cancellationToken));
        property.QuickCheckThrowOnFailure();
    }

    private bool CheckIdenticalRepeatPreservesRow(int seed, CancellationToken cancellationToken) =>
        CheckIdenticalRepeatPreservesRowAsync(seed, cancellationToken).GetAwaiter().GetResult();

    private async Task<bool> CheckIdenticalRepeatPreservesRowAsync(int seed, CancellationToken cancellationToken)
    {
        // arrange
        var tmdbId = 90000 + (seed % 997);
        var choice = ChoiceFor(seed);
        await using var context = fixture.CreateMigratedContext();
        await EnsureContributionAsync(context, tmdbId, cancellationToken);
        await Store(context, FirstRecordedAt).RecordAsync(tmdbId, choice, cancellationToken);
        var before = await Store(context, FirstRecordedAt).ReadAsync(tmdbId, cancellationToken);
        var contribution = await context.Set<MovieRecommendationRecord>()
            .SingleAsync(row => row.RecommendedTmdbId == tmdbId, cancellationToken);
        contribution.Title = "Mutated title";
        contribution.ReleaseYear = 2099;
        contribution.PosterPath = "/mutated.jpg";
        await context.SaveChangesAsync(cancellationToken);

        // act
        await Store(context, LaterRecordedAt).RecordAsync(tmdbId, choice, cancellationToken);

        // assert
        var stored = await Store(context, LaterRecordedAt).ReadAsync(tmdbId, cancellationToken);
        stored.ShouldNotBeNull();
        before.ShouldNotBeNull();
        stored.Choice.ShouldBe(before.Choice);
        stored.Title.ShouldBe(before.Title);
        stored.ReleaseYear.ShouldBe(before.ReleaseYear);
        stored.PosterPath.ShouldBe(before.PosterPath);
        stored.RecordedAtUtc.ShouldBe(before.RecordedAtUtc);
        return true;
    }

    private static OutsideLibraryChoice ChoiceFor(int seed) =>
        (seed % 3) switch
        {
            0 => OutsideLibraryChoice.Liked,
            1 => OutsideLibraryChoice.Watched,
            _ => OutsideLibraryChoice.NotInterested,
        };

    private static async Task EnsureContributionAsync(
        LamuFlixDbContext context,
        int tmdbId,
        CancellationToken cancellationToken)
    {
        var exists = await context.Set<MovieRecommendationRecord>()
            .AnyAsync(row => row.RecommendedTmdbId == tmdbId, cancellationToken);
        if (!exists)
        {
            await SeedContributionAsync(context, tmdbId, "Property snapshot", 2000, "/property.jpg", cancellationToken);
        }
    }

    private static EfOutsideLibraryChoiceStore Store(LamuFlixDbContext context, DateTimeOffset recordedAtUtc) =>
        new(context, new FixedTimeProvider(recordedAtUtc));

    private static OutsideLibraryChoiceRecord ChoiceEntity(
        int tmdbId,
        OutsideLibraryChoice choice,
        DateTimeOffset recordedAtUtc) =>
        new()
        {
            TmdbId = tmdbId,
            Choice = choice,
            RecordedAtUtc = recordedAtUtc,
        };

    private sealed class DeleteAfterUpsertInterceptor(string connectionString, int tmdbId)
        : DbCommandInterceptor
    {
        public override async ValueTask<int> NonQueryExecutedAsync(
            DbCommand command,
            CommandExecutedEventData eventData,
            int result,
            CancellationToken cancellationToken = default)
        {
            _ = eventData;
            if (command.CommandText.Contains(
                "INSERT INTO outside_library_choices",
                StringComparison.OrdinalIgnoreCase))
            {
                await using var connection = new NpgsqlConnection(connectionString);
                await connection.OpenAsync(cancellationToken);
                await using var delete = new NpgsqlCommand(
                    $"DELETE FROM outside_library_choices WHERE tmdb_id = {tmdbId}",
                    connection);
                await delete.ExecuteNonQueryAsync(cancellationToken);
            }

            return result;
        }
    }

    private static async Task SeedContributionAsync(
        LamuFlixDbContext context,
        int tmdbId,
        string title,
        int? releaseYear,
        string? posterPath,
        CancellationToken cancellationToken)
    {
        var source = MovieCatalogSeed.Create($"Source for {tmdbId}", $"C:/library/source-{tmdbId}");
        context.Movies.Add(source);
        await context.SaveChangesAsync(cancellationToken);
        context.Set<MovieRecommendationRecord>().Add(new MovieRecommendationRecord
        {
            SourceMovieId = source.Id,
            RecommendedTmdbId = tmdbId,
            Title = title,
            ReleaseYear = releaseYear,
            PosterPath = posterPath,
        });
        await context.SaveChangesAsync(cancellationToken);
    }
}
