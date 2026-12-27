using System;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;

namespace LamuFlix.Tests.Common;

/// <summary>
/// One PostgreSQL container for the whole test process. Each fixture gets its own
/// database cloned from a migrated template, so classes keep their isolation
/// without paying for a container (and a full migration run) each.
/// </summary>
internal static class PostgresServer
{
    private const string TemplateDatabase = "lamuflix_template";
    private const int MaxInitAttempts = 4;

    private static readonly TimeSpan[] InitRetryDelays =
    [
        TimeSpan.FromSeconds(2),
        TimeSpan.FromSeconds(4),
        TimeSpan.FromSeconds(8),
    ];

    private static readonly SemaphoreSlim CreateDatabaseGate = new(1, 1);
    private static readonly object StartResetLock = new();

    private static Lazy<Task<Server>> _server = new(StartServerAsync, LazyThreadSafetyMode.ExecutionAndPublication);

    static PostgresServer()
    {
        AppDomain.CurrentDomain.ProcessExit += (_, _) => DisposeServerOnProcessExit();
    }

    internal sealed record Server(PostgreSqlContainer Container, string AdminConnectionString);

    internal static async Task<Server> GetServerAsync(CancellationToken cancellationToken)
    {
        Lazy<Task<Server>> current;
        lock (StartResetLock)
        {
            current = _server;
        }

        var start = current.Value;
        try
        {
            // The shared start runs on CancellationToken.None, so one cancelled
            // caller must not cancel it for everyone else.
            return await start.WaitAsync(cancellationToken);
        }
        catch (Exception) when (start.IsFaulted || start.IsCanceled)
        {
            // Do not cache a faulted start forever: the next caller tries again.
            lock (StartResetLock)
            {
                if (ReferenceEquals(_server, current))
                {
                    _server = new Lazy<Task<Server>>(StartServerAsync, LazyThreadSafetyMode.ExecutionAndPublication);
                }
            }

            throw;
        }
    }

    internal static async Task<string> CreateDatabaseAsync(CancellationToken cancellationToken)
    {
        var server = await GetServerAsync(cancellationToken);
        var database = $"lamuflix_fixture_{Guid.NewGuid():N}";

        // CREATE DATABASE ... TEMPLATE needs exclusive access to the template,
        // so clones are created one at a time.
        await CreateDatabaseGate.WaitAsync(cancellationToken);
        try
        {
            await using var connection = new NpgsqlConnection(server.AdminConnectionString);
            await connection.OpenAsync(cancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandText = $"""CREATE DATABASE "{database}" TEMPLATE {TemplateDatabase}""";
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        finally
        {
            CreateDatabaseGate.Release();
        }

        return LamuFlixDbContextFactory.ConnectionStringFor(server.AdminConnectionString, database);
    }

    internal static async Task DropDatabaseAsync(string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        var database = new NpgsqlConnectionStringBuilder(connectionString).Database;
        var server = await GetServerAsync(CancellationToken.None);

        await using var connection = new NpgsqlConnection(server.AdminConnectionString);
        await connection.OpenAsync(CancellationToken.None);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""DROP DATABASE IF EXISTS "{database}" WITH (FORCE)""";
        await command.ExecuteNonQueryAsync(CancellationToken.None);
    }

    private static async Task<Server> StartServerAsync()
    {
        Exception? lastFailure = null;
        for (var attempt = 1; attempt <= MaxInitAttempts; attempt++)
        {
            PostgreSqlContainer? container = null;
            try
            {
                container = new PostgreSqlBuilder(
                        "pgvector/pgvector:0.8.7-pg17@sha256:ac08538c6f8b9904c33c8224c5e5706dbe760aca29db1d096972b4052c22a75d")
                    .WithCommand("-c", "jit=off", "-c", "max_connections=500")
                    .Build();
                await container.StartAsync(CancellationToken.None);
                var adminConnectionString = container.GetConnectionString();
                await CreateTemplateDatabaseAsync(adminConnectionString);
                return new Server(container, adminConnectionString);
            }
            catch (Exception failure) when (attempt < MaxInitAttempts)
            {
                lastFailure = failure;
                await DiscardAsync(container);
                await Task.Delay(InitRetryDelays[attempt - 1], CancellationToken.None);
            }
            catch (Exception failure)
            {
                lastFailure = failure;
                await DiscardAsync(container);
                throw;
            }
        }

        throw lastFailure ?? new InvalidOperationException("PostgresServer initialization failed.");
    }

    private static async Task CreateTemplateDatabaseAsync(string adminConnectionString)
    {
        await using (var connection = new NpgsqlConnection(adminConnectionString))
        {
            await connection.OpenAsync(CancellationToken.None);
            await using var command = connection.CreateCommand();
            command.CommandText = $"""CREATE DATABASE "{TemplateDatabase}" """;
            await command.ExecuteNonQueryAsync(CancellationToken.None);
        }

        var templateConnectionString = LamuFlixDbContextFactory.ConnectionStringFor(
            adminConnectionString,
            TemplateDatabase);
        await using (var context = LamuFlixDbContextFactory.OpenContext(templateConnectionString))
        {
            await context.Database.MigrateAsync(CancellationToken.None);
            await PostgresFixture.ActivateLibraryPathKeyAsync(context, CancellationToken.None);
        }

        // No session may stay open on the template, or CREATE DATABASE ... TEMPLATE fails.
        // The DbContext keeps its own connection pool, so end those sessions on the server.
        await using (var connection = new NpgsqlConnection(adminConnectionString))
        {
            await connection.OpenAsync(CancellationToken.None);
            await using var command = connection.CreateCommand();
            command.CommandText =
                $"SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = '{TemplateDatabase}' AND pid <> pg_backend_pid()";
            await command.ExecuteNonQueryAsync(CancellationToken.None);
        }
    }

    private static async ValueTask DiscardAsync(PostgreSqlContainer? container)
    {
        if (container is null)
        {
            return;
        }

        try
        {
            await container.DisposeAsync();
        }
        catch (Exception)
        {
            // Deliberately empty: a cleanup failure must not replace the initialization failure.
        }
    }

    private static void DisposeServerOnProcessExit()
    {
        try
        {
            Lazy<Task<Server>> current;
            lock (StartResetLock)
            {
                current = _server;
            }

            if (!current.IsValueCreated || !current.Value.IsCompletedSuccessfully)
            {
                return;
            }

            current.Value.Result.Container.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
        catch (Exception)
        {
            // Ryuk remains the backstop if the container cannot be stopped here.
        }
    }
}
