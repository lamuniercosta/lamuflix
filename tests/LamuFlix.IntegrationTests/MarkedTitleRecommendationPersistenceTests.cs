using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Infrastructure.Persistence;
using LamuFlix.Infrastructure.Persistence.Records;
using LamuFlix.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Shouldly;
using Xunit;

namespace LamuFlix.IntegrationTests;

[Collection(nameof(PostgresCollection))]
public sealed class MarkedTitleRecommendationPersistenceTests(PostgresFixture fixture) : IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await fixture.ResetAsync(TestContext.Current.CancellationToken);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Migration_MarkedTitleTable_HasMarkedIdFirstCompositeKeyNullableMetadataAndNoChoiceForeignKey()
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var context = fixture.CreateMigratedContext();

        // act
        var applied = await context.Database.GetAppliedMigrationsAsync(cancellationToken);

        // assert
        applied.ShouldContain(migration =>
            migration.EndsWith("_AddMarkedTitleRecommendations", StringComparison.Ordinal));
        context.Database.HasPendingModelChanges().ShouldBeFalse();
        (await ColumnNamesAsync(context, cancellationToken)).ShouldBe(
        [
            "marked_tmdb_id",
            "recommended_tmdb_id",
            "title",
            "release_year",
            "poster_path"
        ]);
        (await PrimaryKeyColumnsAsync(context, cancellationToken)).ShouldBe(
        [
            "marked_tmdb_id",
            "recommended_tmdb_id"
        ]);
        (await ColumnNullabilityAsync(context, cancellationToken)).ShouldBe(
        [
            "marked_tmdb_id:NO",
            "recommended_tmdb_id:NO",
            "title:NO",
            "release_year:YES",
            "poster_path:YES"
        ]);
        (await ForeignKeyCountAsync(context, cancellationToken)).ShouldBe(0);
    }

    [Fact]
    public async Task SaveChanges_MigrationApplied_RoundTripsRowsKeyedByMarkedAndRecommendedIds()
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var context = fixture.CreateMigratedContext();
        context.Set<MarkedTitleRecommendationRecord>().AddRange(
            new MarkedTitleRecommendationRecord
            {
                MarkedTmdbId = 701,
                RecommendedTmdbId = 11,
                Title = "Complete metadata",
                ReleaseYear = 1999,
                PosterPath = "/complete.jpg"
            },
            new MarkedTitleRecommendationRecord
            {
                MarkedTmdbId = 701,
                RecommendedTmdbId = 12,
                Title = "Optional metadata absent"
            },
            new MarkedTitleRecommendationRecord
            {
                MarkedTmdbId = 702,
                RecommendedTmdbId = 11,
                Title = "Other marked title",
                ReleaseYear = 2001,
                PosterPath = "/other.jpg"
            });

        // act
        await context.SaveChangesAsync(cancellationToken);
        context.ChangeTracker.Clear();

        // assert
        var rows = await context.Set<MarkedTitleRecommendationRecord>()
            .OrderBy(record => record.MarkedTmdbId)
            .ThenBy(record => record.RecommendedTmdbId)
            .ToListAsync(cancellationToken);
        rows.Count.ShouldBe(3);
        rows[0].MarkedTmdbId.ShouldBe(701);
        rows[0].RecommendedTmdbId.ShouldBe(11);
        rows[0].Title.ShouldBe("Complete metadata");
        rows[0].ReleaseYear.ShouldBe(1999);
        rows[0].PosterPath.ShouldBe("/complete.jpg");
        rows[1].MarkedTmdbId.ShouldBe(701);
        rows[1].RecommendedTmdbId.ShouldBe(12);
        rows[1].Title.ShouldBe("Optional metadata absent");
        rows[1].ReleaseYear.ShouldBeNull();
        rows[1].PosterPath.ShouldBeNull();
        rows[2].MarkedTmdbId.ShouldBe(702);
        rows[2].RecommendedTmdbId.ShouldBe(11);

        (await context.Set<MarkedTitleRecommendationRecord>()
            .Where(record => record.MarkedTmdbId == 701)
            .Select(record => record.RecommendedTmdbId)
            .OrderBy(id => id)
            .ToListAsync(cancellationToken)).ShouldBe([11, 12]);
    }

    [Fact]
    public async Task SaveChanges_DuplicateCompositeKey_IsRejected()
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var context = fixture.CreateMigratedContext();
        context.Set<MarkedTitleRecommendationRecord>().Add(new MarkedTitleRecommendationRecord
        {
            MarkedTmdbId = 710,
            RecommendedTmdbId = 22,
            Title = "First"
        });
        await context.SaveChangesAsync(cancellationToken);
        context.ChangeTracker.Clear();

        // act
        context.Set<MarkedTitleRecommendationRecord>().Add(new MarkedTitleRecommendationRecord
        {
            MarkedTmdbId = 710,
            RecommendedTmdbId = 22,
            Title = "Duplicate"
        });
        var failure = await Should.ThrowAsync<DbUpdateException>(
            () => context.SaveChangesAsync(cancellationToken));

        // assert
        failure.InnerException.ShouldBeOfType<PostgresException>().SqlState.ShouldBe("23505");
    }

    [Fact]
    public async Task RemoveRange_ByMarkedId_DeletesOnlyThatMarkedTitlesRows()
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var context = fixture.CreateMigratedContext();
        context.Set<MarkedTitleRecommendationRecord>().AddRange(
            new MarkedTitleRecommendationRecord
            {
                MarkedTmdbId = 720,
                RecommendedTmdbId = 31,
                Title = "Remove me"
            },
            new MarkedTitleRecommendationRecord
            {
                MarkedTmdbId = 720,
                RecommendedTmdbId = 32,
                Title = "Remove me too"
            },
            new MarkedTitleRecommendationRecord
            {
                MarkedTmdbId = 721,
                RecommendedTmdbId = 31,
                Title = "Keep me"
            });
        await context.SaveChangesAsync(cancellationToken);
        context.ChangeTracker.Clear();

        // act
        var obsolete = await context.Set<MarkedTitleRecommendationRecord>()
            .Where(record => record.MarkedTmdbId == 720)
            .ToListAsync(cancellationToken);
        context.Set<MarkedTitleRecommendationRecord>().RemoveRange(obsolete);
        await context.SaveChangesAsync(cancellationToken);
        context.ChangeTracker.Clear();

        // assert
        var remaining = await context.Set<MarkedTitleRecommendationRecord>().ToListAsync(cancellationToken);
        remaining.Count.ShouldBe(1);
        remaining[0].MarkedTmdbId.ShouldBe(721);
        remaining[0].RecommendedTmdbId.ShouldBe(31);
    }

    private static Task<List<string>> ColumnNamesAsync(
        LamuFlixDbContext context,
        CancellationToken cancellationToken) =>
        context.Database.SqlQueryRaw<string>(
            """
            SELECT column_name AS "Value"
            FROM information_schema.columns
            WHERE table_schema = 'public' AND table_name = 'marked_title_recommendations'
            ORDER BY ordinal_position
            """).ToListAsync(cancellationToken);

    private static Task<List<string>> PrimaryKeyColumnsAsync(
        LamuFlixDbContext context,
        CancellationToken cancellationToken) =>
        context.Database.SqlQueryRaw<string>(
            """
            SELECT key_columns.column_name AS "Value"
            FROM information_schema.table_constraints AS constraints
            JOIN information_schema.key_column_usage AS key_columns
              ON constraints.constraint_name = key_columns.constraint_name
             AND constraints.table_schema = key_columns.table_schema
            WHERE constraints.constraint_type = 'PRIMARY KEY'
              AND constraints.table_schema = 'public'
              AND constraints.table_name = 'marked_title_recommendations'
            ORDER BY key_columns.ordinal_position
            """).ToListAsync(cancellationToken);

    private static Task<List<string>> ColumnNullabilityAsync(
        LamuFlixDbContext context,
        CancellationToken cancellationToken) =>
        context.Database.SqlQueryRaw<string>(
            """
            SELECT column_name || ':' || is_nullable AS "Value"
            FROM information_schema.columns
            WHERE table_schema = 'public' AND table_name = 'marked_title_recommendations'
            ORDER BY ordinal_position
            """).ToListAsync(cancellationToken);

    private static Task<int> ForeignKeyCountAsync(
        LamuFlixDbContext context,
        CancellationToken cancellationToken) =>
        context.Database.SqlQueryRaw<int>(
            """
            SELECT COUNT(*)::int AS "Value"
            FROM information_schema.table_constraints
            WHERE constraint_type = 'FOREIGN KEY'
              AND table_schema = 'public'
              AND table_name = 'marked_title_recommendations'
            """).SingleAsync(cancellationToken);
}
