using System;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Testcontainers.PostgreSql;

namespace LamuFlix.Evaluation.IntegrationTests.RealLibrary;

[CollectionDefinition(Name)]
public sealed class RealLibraryPostgresCollection : ICollectionFixture<RealLibraryPostgresFixture>
{
    public const string Name = "RealLibraryPostgres";
}

public sealed class RealLibraryPostgresFixture : IAsyncLifetime
{
    private const string Image =
        "pgvector/pgvector:0.8.7-pg17@sha256:ac08538c6f8b9904c33c8224c5e5706dbe760aca29db1d096972b4052c22a75d";

    private PostgreSqlContainer? container;

    public string ConnectionString =>
        container?.GetConnectionString()
        ?? throw new InvalidOperationException("The PostgreSQL container is not running.");

    public async ValueTask InitializeAsync()
    {
        container = new PostgreSqlBuilder(Image)
            .WithCommand("-c", "jit=off")
            .Build();
        await container.StartAsync(TestContext.Current.CancellationToken);

        await using var db = OpenContext();
        await db.Database.MigrateAsync(TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        if (container is not null)
        {
            await container.DisposeAsync();
            container = null;
        }
    }

    public LamuFlixDbContext OpenContext(DbCommandInterceptor? interceptor = null)
    {
        var builder = new DbContextOptionsBuilder<LamuFlixDbContext>()
            .UseNpgsql(ConnectionString, npgsql => npgsql.UseVector());
        if (interceptor is not null)
        {
            builder.AddInterceptors(interceptor);
        }

        return new LamuFlixDbContext(builder.Options);
    }

    public async Task ResetAsync(CancellationToken ct)
    {
        await using var db = OpenContext();
        await db.Database.ExecuteSqlRawAsync(
            """
            DO $$
            DECLARE
                stmt text;
            BEGIN
                SELECT 'TRUNCATE TABLE ' || string_agg(quote_ident(tablename), ', ') || ' RESTART IDENTITY CASCADE'
                INTO stmt
                FROM pg_tables
                WHERE schemaname = 'public' AND tablename <> '__EFMigrationsHistory';
                IF stmt IS NOT NULL THEN
                    EXECUTE stmt;
                END IF;
            END $$;
            """,
            ct);
    }
}
