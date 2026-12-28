using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Options;
using LamuFlix.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Testcontainers.PostgreSql;
using Xunit;

namespace LamuFlix.Tests.Common;

public sealed class PostgresFixture : IAsyncLifetime
{
    private const string DefaultSchema = "public";
    private const string LockTimeoutStatement = "SET LOCAL lock_timeout = '10s'";

    private PostgreSqlContainer? _container;
    private string? _connectionString;

    public PostgreSqlContainer Container =>
        _container ?? throw new InvalidOperationException(
            "PostgresFixture has not been initialized. InitializeAsync must run first.");

    public string ConnectionString =>
        _connectionString ?? throw new InvalidOperationException(
            "PostgresFixture has not been initialized. InitializeAsync must run first.");

    private const string ActiveLibraryRoot = "C:/library";

    /// <summary>Activation-only gate over the shared active root.</summary>
    private static MovieLibraryPathMigrationGate CreateGate(LamuFlixDbContext context) =>
        new(
            context,
            Options.Create(new LibraryOptions { RootPath = ActiveLibraryRoot }),
            Options.Create(new DatabaseOptions { ApplyMigrationsOnStartup = true }),
            NullLogger<MovieLibraryPathMigrationGate>.Instance);

    public static async Task ActivateLibraryPathKeyAsync(
        LamuFlixDbContext context,
        CancellationToken cancellationToken)
    {
        await CreateGate(context).RunAsync(cancellationToken);
    }

    public async ValueTask InitializeAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var server = await PostgresServer.GetServerAsync(cancellationToken);
        _container = server.Container;
        _connectionString = await PostgresServer.CreateDatabaseAsync(cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        var connectionString = _connectionString;
        _connectionString = null;
        _container = null;
        if (connectionString is null)
        {
            return;
        }

        try
        {
            await PostgresServer.DropDatabaseAsync(connectionString);
        }
        catch (Exception)
        {
            // Deliberately empty: a failed drop must not fail a passing test run.
        }
    }

    public string FullConnectionString(LamuFlixDbContext context) =>
        LamuFlixDbContextFactory.ConnectionStringFor(ConnectionString, context.Database.GetDbConnection().Database);

    public LamuFlixDbContext CreateMigratedContext() =>
        LamuFlixDbContextFactory.OpenContext(ConnectionString);

    public LamuFlixDbContext CreateActivatedContext()
    {
        var context = CreateMigratedContext();
        ActivateLibraryPathKeyAsync(context, CancellationToken.None).GetAwaiter().GetResult();
        return context;
    }

    public async Task<LamuFlixDbContext> CreateEmptyDatabaseContextAsync(CancellationToken cancellationToken) =>
        await LamuFlixDbContextFactory.CreateEmptyDatabaseContextAsync(ConnectionString, cancellationToken);

    public async Task WaitForAdvisoryLockWaitersAsync(int expectedWaiters, CancellationToken cancellationToken)
    {
        var deadline = TimeProvider.System.GetUtcNow() + TimeSpan.FromSeconds(30);
        var waiters = 0;
        while (TimeProvider.System.GetUtcNow() < deadline)
        {
            await using var context = CreateMigratedContext();
            waiters = await context.Database.SqlQueryRaw<int>(
                """
                SELECT COUNT(*)::int AS "Value" FROM pg_locks
                WHERE locktype = 'advisory' AND NOT granted
                  AND database = (SELECT oid FROM pg_database WHERE datname = current_database())
                """).SingleAsync(cancellationToken);
            if (waiters >= expectedWaiters)
            {
                return;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(50), cancellationToken);
        }

        throw new InvalidOperationException(
            $"Expected {expectedWaiters} session(s) waiting on an advisory lock in the current database, but only {waiters} were waiting after 30 seconds.");
    }

    public async Task ResetAsync(CancellationToken cancellationToken)
    {
        await using var context = CreateMigratedContext();
        var statement = await BuildTruncateAsync(context, cancellationToken);
        if (statement is null)
        {
            return;
        }

        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await context.Database.ExecuteSqlRawAsync(LockTimeoutStatement, cancellationToken);
        await context.Database.ExecuteSqlRawAsync(statement, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private static async Task<string?> BuildTruncateAsync(
        LamuFlixDbContext context,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT table_name FROM information_schema.tables
            WHERE table_schema = 'public' AND table_name <> '__EFMigrationsHistory'
            ORDER BY table_name
            """;
        var tables = await context.Database
            .SqlQueryRaw<string>(sql)
            .ToListAsync(cancellationToken);
        if (tables.Count == 0)
        {
            return null;
        }

        var delimits = context.GetService<ISqlGenerationHelper>();
        var targets = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var table in tables)
        {
            targets.Add(delimits.DelimitIdentifier(table, DefaultSchema));
        }

        return $"TRUNCATE TABLE {string.Join(", ", targets)} RESTART IDENTITY CASCADE";
    }

}
