using System;
using System.Collections.Generic;
using System.Data;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Infrastructure.Persistence;
using LamuFlix.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Xunit;

namespace LamuFlix.IntegrationTests;

public sealed class DatabaseStartupTests(PostgresFixture fixture) : IClassFixture<PostgresFixture>
{
    private const string MigrationsHistoryTable = "__EFMigrationsHistory";

    [Fact]
    public async Task Startup_WithoutMigrationsOnEmptyDatabase_FailsClosedWithSchemaNotReady()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var empty = await fixture.CreateEmptyDatabaseContextAsync(cancellationToken);
        var database = empty.Database.GetDbConnection().Database;
        database.ShouldNotBeNullOrWhiteSpace();
        var builder = new Npgsql.NpgsqlConnectionStringBuilder(fixture.ConnectionString) { Database = database };
        var connectionString = builder.ConnectionString;
        connectionString.ShouldNotBeNullOrWhiteSpace();

        var before = await ListPublicBaseTablesAsync(empty, cancellationToken);
        before.ShouldBeEmpty();

        await using var factory = new ApiHostFactory(
            retainSweeper: false,
            additionalSettings: ConnectionOverride(connectionString),
            disableEnrichmentConsumer: true);

        var failure = Should.Throw<Exception>(() => factory.CreateClient());
        failure.ToString().ShouldContain("Schema not ready");

        await using var untouched = LamuFlixDbContextFactory.OpenContext(connectionString);
        var tables = await ListPublicBaseTablesAsync(untouched, cancellationToken);
        tables.ShouldBeEmpty();
        tables.ShouldNotContain(MigrationsHistoryTable);
    }

    private static IEnumerable<KeyValuePair<string, string?>> ConnectionOverride(string connectionString) =>
    [
        new("ConnectionStrings:DefaultConnection", connectionString),
    ];

    private static async Task<List<string>> ListPublicBaseTablesAsync(
        LamuFlixDbContext context,
        CancellationToken cancellationToken)
    {
        var tables = new List<string>();
        var connection = context.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open)
        {
            await connection.OpenAsync(cancellationToken);
        }

        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT table_name
            FROM information_schema.tables
            WHERE table_schema = 'public' AND table_type = 'BASE TABLE'
            ORDER BY table_name
            """;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            tables.Add(reader.GetString(0));
        }

        return tables;
    }
}
