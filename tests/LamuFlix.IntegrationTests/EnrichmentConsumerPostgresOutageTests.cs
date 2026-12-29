using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using FluentValidation;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Enrichment;
using LamuFlix.Core.Options;
using LamuFlix.Core.Ports;
using LamuFlix.Infrastructure.Persistence;
using LamuFlix.Infrastructure.Persistence.Records;
using LamuFlix.Infrastructure.Pipeline;
using LamuFlix.Infrastructure.RabbitMq;
using LamuFlix.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using Shouldly;
using Testcontainers.PostgreSql;
using Xunit;

namespace LamuFlix.IntegrationTests;

public sealed class EnrichmentConsumerPostgresOutageTests(RabbitMqFixture rabbitFixture)
    : IClassFixture<RabbitMqFixture>, IAsyncLifetime
{
    private const string PostgresImage =
        "pgvector/pgvector:0.8.7-pg17@sha256:ac08538c6f8b9904c33c8224c5e5706dbe760aca29db1d096972b4052c22a75d";

    private const int FilmCount = 4;
    private const int CommandTimeoutSeconds = 2;
    private const int ConnectTimeoutSeconds = 2;

    private static readonly TimeSpan ClaimLease = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(1500);

    private readonly RabbitMqProbe _probe = new(rabbitFixture);

    public async ValueTask InitializeAsync() =>
        await rabbitFixture.ResetTopologyAsync(TestContext.Current.CancellationToken);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Consumer_WhenPostgresIsPausedDuringEnrichment_RetriesAndEnrichesAllFourFilms()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        await using var postgres = BuildPostgresContainer();
        await postgres.StartAsync(ct);

        var connectionString = WithShortTimeouts(postgres.GetConnectionString());
        await MigrateAndActivateAsync(connectionString, ct);

        var movieIds = await SeedPendingMoviesAsync(connectionString, 9101, FilmCount, ct);
        var entered = 0;
        var allEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var logger = new CapturingLogger<EnrichmentConsumer>();

        await rabbitFixture.DeleteTopologyAsync(ct);
        await using var host = CreateHost(
            connectionString,
            logger,
            beforeLookup: async (_, token) =>
            {
                if (Interlocked.Increment(ref entered) == FilmCount)
                {
                    allEntered.TrySetResult();
                }

                await release.Task.WaitAsync(TimeSpan.FromSeconds(30), token);
            });
        await host.Topology.EnsureDeclaredAsync(ct);

        // act
        await host.StartAsync(ct);
        foreach (var id in movieIds)
        {
            await host.Publisher.EnqueueAsync(new EnrichmentRequested(id, 1), ct);
        }

        await allEntered.Task.WaitAsync(TimeSpan.FromSeconds(30), ct);
        await postgres.PauseAsync(ct);
        release.TrySetResult();

        await WaitForCapturedExceptionAsync(logger, TimeSpan.FromSeconds(20), ct);
        await postgres.UnpauseAsync(ct);

        await WaitForAllEnrichedAsync(connectionString, movieIds, TimeSpan.FromSeconds(30), ct);
        var deadLetterCount = await _probe.PollMessageCountAsync(RabbitMqTopology.DeadLetterQueue, ct);
        await host.StopAsync(CancellationToken.None);

        // assert
        deadLetterCount.ShouldBe(0U);
        var statuses = await ReadStatusesAsync(connectionString, movieIds, ct);
        statuses.Values.ShouldAllBe(status => status == EnrichmentStatus.Enriched);
        if (!logger.Exceptions.IsEmpty)
        {
            foreach (var exception in logger.Exceptions)
            {
                TestContext.Current.TestOutputHelper?.WriteLine(FormatExceptionChain(exception));
            }
        }
    }

    [Fact]
    public async Task Consumer_WhenPostgresIsStoppedAndRestartedDuringEnrichment_RetriesAndEnrichesAllFourFilms()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        await using var postgres = BuildPostgresContainer();
        await postgres.StartAsync(ct);
        await using var proxy = new TcpProxy(postgres.GetMappedPublicPort(5432));

        var connectionString = WithShortTimeouts(
            new NpgsqlConnectionStringBuilder(postgres.GetConnectionString())
            {
                Host = "127.0.0.1",
                Port = proxy.ListenPort,
            }.ConnectionString);
        await MigrateAndActivateAsync(connectionString, ct);

        var movieIds = await SeedPendingMoviesAsync(connectionString, 9201, FilmCount, ct);
        var entered = 0;
        var allEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var logger = new CapturingLogger<EnrichmentConsumer>();

        await rabbitFixture.DeleteTopologyAsync(ct);
        await using var host = CreateHost(
            connectionString,
            logger,
            beforeLookup: async (_, token) =>
            {
                if (Interlocked.Increment(ref entered) == FilmCount)
                {
                    allEntered.TrySetResult();
                }

                await release.Task.WaitAsync(TimeSpan.FromSeconds(30), token);
            });
        await host.Topology.EnsureDeclaredAsync(ct);

        // act
        await host.StartAsync(ct);
        foreach (var id in movieIds)
        {
            await host.Publisher.EnqueueAsync(new EnrichmentRequested(id, 1), ct);
        }

        await allEntered.Task.WaitAsync(TimeSpan.FromSeconds(30), ct);
        await postgres.StopAsync(ct);
        release.TrySetResult();

        await WaitForCapturedExceptionAsync(logger, TimeSpan.FromSeconds(20), ct);
        await postgres.StartAsync(ct);
        proxy.UpdateTargetPort(postgres.GetMappedPublicPort(5432));

        await WaitForAllEnrichedAsync(connectionString, movieIds, TimeSpan.FromSeconds(30), ct);
        var deadLetterCount = await _probe.PollMessageCountAsync(RabbitMqTopology.DeadLetterQueue, ct);
        await host.StopAsync(CancellationToken.None);

        // assert
        deadLetterCount.ShouldBe(0U);
        var statuses = await ReadStatusesAsync(connectionString, movieIds, ct);
        statuses.Values.ShouldAllBe(status => status == EnrichmentStatus.Enriched);
        if (!logger.Exceptions.IsEmpty)
        {
            foreach (var exception in logger.Exceptions)
            {
                TestContext.Current.TestOutputHelper?.WriteLine(FormatExceptionChain(exception));
            }
        }
    }

    private static PostgreSqlContainer BuildPostgresContainer() =>
        new PostgreSqlBuilder(PostgresImage)
            .WithCommand("-c", "jit=off")
            .Build();

    private static string WithShortTimeouts(string connectionString) =>
        new NpgsqlConnectionStringBuilder(connectionString)
        {
            CommandTimeout = CommandTimeoutSeconds,
            Timeout = ConnectTimeoutSeconds,
            Pooling = true,
            KeepAlive = 0,
        }.ConnectionString;

    private static async Task MigrateAndActivateAsync(string connectionString, CancellationToken ct)
    {
        await using var context = LamuFlixDbContextFactory.OpenContext(connectionString);
        await context.Database.MigrateAsync(ct);
        await PostgresFixture.ActivateLibraryPathKeyAsync(context, ct);
    }

    private static async Task<IReadOnlyList<MovieId>> SeedPendingMoviesAsync(
        string connectionString,
        int firstId,
        int count,
        CancellationToken ct)
    {
        await using var context = LamuFlixDbContextFactory.OpenContext(connectionString);
        var ids = new List<MovieId>(count);
        for (var i = 0; i < count; i++)
        {
            var id = new MovieId(firstId + i);
            ids.Add(id);
            context.Movies.Add(new MovieRecord
            {
                Id = id,
                Title = $"Movie {id.Value}",
                LibraryPath = new LibraryPath($"C:/library/outage-{id.Value}.mkv"),
                Format = new MediaFormat("mkv"),
                Status = EnrichmentStatus.Pending,
            });
        }

        await context.SaveChangesAsync(ct);
        return ids;
    }

    private static async Task<Dictionary<MovieId, EnrichmentStatus>> ReadStatusesAsync(
        string connectionString,
        IReadOnlyList<MovieId> ids,
        CancellationToken ct)
    {
        await using var context = LamuFlixDbContextFactory.OpenContext(connectionString);
        var rawIds = ids.ToList();
        return await context.Movies
            .AsNoTracking()
            .Where(movie => movie.Id != null && rawIds.Contains(movie.Id))
            .ToDictionaryAsync(movie => movie.Id.ShouldNotBeNull(), movie => movie.Status, ct);
    }

    private static async Task WaitForCapturedExceptionAsync(
        CapturingLogger<EnrichmentConsumer> logger,
        TimeSpan timeout,
        CancellationToken ct)
    {
        var deadline = TimeProvider.System.GetUtcNow() + timeout;
        while (TimeProvider.System.GetUtcNow() < deadline)
        {
            if (!logger.Exceptions.IsEmpty || logger.Messages.Any(message => message.Contains("transient database failure", StringComparison.Ordinal)))
            {
                return;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(100), ct);
        }

        throw new TimeoutException("Expected EnrichmentConsumer to log a database exception during the outage.");
    }

    private static async Task WaitForAllEnrichedAsync(
        string connectionString,
        IReadOnlyList<MovieId> ids,
        TimeSpan timeout,
        CancellationToken ct)
    {
        var deadline = TimeProvider.System.GetUtcNow() + timeout;
        while (TimeProvider.System.GetUtcNow() < deadline)
        {
            try
            {
                var statuses = await ReadStatusesAsync(connectionString, ids, ct);
                if (statuses.Count == ids.Count && statuses.Values.All(status => status == EnrichmentStatus.Enriched))
                {
                    return;
                }
            }
            catch (Exception exception) when (exception is NpgsqlException or TimeoutException or InvalidOperationException)
            {
                // Deliberately empty: Postgres may still be accepting connections immediately after restart.
            }

            await Task.Delay(TimeSpan.FromMilliseconds(200), ct);
        }

        throw new TimeoutException("Timed out waiting for all four movies to reach Enriched status.");
    }

    private OutageHost CreateHost(
        string connectionString,
        ILogger<EnrichmentConsumer> logger,
        Func<MetadataLookup, CancellationToken, Task> beforeLookup)
    {
        var clock = TimeProvider.System;
        var provider = new ScriptedMetadataProvider(lookup => new MetadataLookupResult.Found(new MovieMetadata($"Enriched {lookup.Title}")));
        IMetadataProvider metadata = new PausingMetadataProvider(provider, beforeLookup);
        var rabbitOptions = rabbitFixture.Options with
        {
            RetryDelay = RetryDelay,
            Prefetch = FilmCount,
            EnrichmentConcurrency = FilmCount,
        };
        var owner = new RabbitMqConnectionOwner(Options.Create(rabbitOptions));
        var enrichment = Options.Create(new EnrichmentOptions
        {
            MaxAttempts = 3,
            ClaimLease = ClaimLease,
        });
        var topology = new RabbitMqTopology(owner, Options.Create(rabbitOptions), enrichment);
        var publisher = new RabbitMqEnrichmentQueuePublisher(topology, owner);
        var thumbnailPublisher = new RabbitMqThumbnailQueuePublisher(topology, owner);

        var services = new ServiceCollection();
        services.AddSingleton(rabbitOptions);
        services.AddSingleton(enrichment.Value);
        services.AddSingleton(enrichment);
        services.AddSingleton(clock);
        services.AddSingleton(metadata);
        services.AddLogging();
        services.AddDbContext<LamuFlixDbContext>(options => options.UseNpgsql(connectionString, o => o.UseVector()));
        services.AddSingleton<IEnrichmentStatusNotifier, RecordingEnrichmentStatusNotifier>();
        services.AddScoped<IMovieRepository, EfMovieRepository>();
        services.AddSingleton<RabbitMqConnectionOwner>(_ => owner);
        services.AddSingleton(topology);
        services.AddSingleton(publisher);
        services.AddSingleton<IEnrichmentQueue>(publisher);
        services.AddScoped<ProcessEnrichmentCommandHandler>();
        services.AddScoped<ProcessEnrichmentCommandValidator>();
        services.AddScoped<IValidator<ProcessEnrichmentCommand>>(p =>
            p.GetRequiredService<ProcessEnrichmentCommandValidator>());
        services.AddHandler<ProcessEnrichmentCommandHandler, ProcessEnrichmentCommand, ProcessEnrichmentOutcome>();

        var built = services.BuildServiceProvider();
        var consumer = new EnrichmentConsumer(
            owner,
            topology,
            publisher,
            built.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(rabbitOptions),
            Options.Create(new ThumbnailOptions()),
            thumbnailPublisher,
            logger,
            NoOpLiveness.Instance,
            clock);

        return new OutageHost(owner, topology, publisher, consumer, built);
    }

    private static string FormatExceptionChain(Exception exception)
    {
        var parts = new List<string>();
        Exception? current = exception;
        while (current is not null)
        {
            var transient = current is DbException dbEx ? $" IsTransient={dbEx.IsTransient}" : string.Empty;
            parts.Add($"{current.GetType().FullName}{transient}: {current.Message}");
            current = current.InnerException;
        }

        return string.Join(" -> ", parts);
    }

    private sealed class OutageHost(
        RabbitMqConnectionOwner owner,
        RabbitMqTopology topology,
        RabbitMqEnrichmentQueuePublisher publisher,
        EnrichmentConsumer consumer,
        ServiceProvider services) : IAsyncDisposable
    {
        public RabbitMqTopology Topology { get; } = topology;

        public RabbitMqEnrichmentQueuePublisher Publisher { get; } = publisher;

        public Task StartAsync(CancellationToken ct) => consumer.StartAsync(ct);

        public Task StopAsync(CancellationToken ct) => consumer.StopAsync(ct);

        public async ValueTask DisposeAsync()
        {
            consumer.Dispose();
            await services.DisposeAsync();
            await owner.DisposeAsync();
        }
    }

    private sealed class PausingMetadataProvider(
        IMetadataProvider inner,
        Func<MetadataLookup, CancellationToken, Task> beforeLookup) : IMetadataProvider
    {
        public async Task<MetadataLookupResult> FindAsync(MetadataLookup lookup, CancellationToken cancellationToken = default)
        {
            await beforeLookup(lookup, cancellationToken);
            return await inner.FindAsync(lookup, cancellationToken);
        }
    }

    private sealed class CapturingLogger<T> : ILogger<T>
    {
        public ConcurrentQueue<Exception> Exceptions { get; } = new();

        public ConcurrentQueue<string> Messages { get; } = new();

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Messages.Enqueue(formatter(state, exception));
            if (exception is not null)
            {
                Exceptions.Enqueue(exception);
            }
        }
    }

    private sealed class NoOpLiveness : IWorkerLiveness
    {
        public static readonly NoOpLiveness Instance = new();

        public bool IsListening => true;

        public void MarkListening()
        {
        }

        public void MarkStopped()
        {
        }
    }

    private sealed class TcpProxy : IAsyncDisposable
    {
        private readonly TcpListener _listener;
        private readonly CancellationTokenSource _cts = new();
        private readonly Task _acceptLoop;
        private int _targetPort;

        public TcpProxy(int initialTargetPort)
        {
            _targetPort = initialTargetPort;
            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start();
            ListenPort = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _acceptLoop = AcceptAsync(_cts.Token);
        }

        public int ListenPort { get; }

        public void UpdateTargetPort(int targetPort) => Volatile.Write(ref _targetPort, targetPort);

        private async Task AcceptAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                TcpClient client;
                try
                {
                    client = await _listener.AcceptTcpClientAsync(ct);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (ObjectDisposedException)
                {
                    break;
                }

                _ = ForwardAsync(client, Volatile.Read(ref _targetPort), ct);
            }
        }

        private static async Task ForwardAsync(TcpClient client, int targetPort, CancellationToken ct)
        {
            using (client)
            using (var upstream = new TcpClient())
            {
                try
                {
                    await upstream.ConnectAsync(IPAddress.Loopback, targetPort, ct);
                }
                catch (Exception)
                {
                    return;
                }

                await using var clientStream = client.GetStream();
                await using var upstreamStream = upstream.GetStream();
                var up = clientStream.CopyToAsync(upstreamStream, ct);
                var down = upstreamStream.CopyToAsync(clientStream, ct);
                try
                {
                    await Task.WhenAny(up, down);
                }
                catch (Exception)
                {
                    // Deliberately empty: closing one side ends the forwarded connection.
                }
            }
        }

        public async ValueTask DisposeAsync()
        {
            await _cts.CancelAsync();
            _listener.Stop();
            try
            {
                await _acceptLoop;
            }
            catch (OperationCanceledException)
            {
                // Deliberately empty: shutdown cancels the accept loop.
            }

            _cts.Dispose();
        }
    }
}
