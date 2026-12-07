using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Recommendations;
using LamuFlix.Core.Options;
using LamuFlix.Core.Ports;
using LamuFlix.Infrastructure.Persistence;
using LamuFlix.Infrastructure.Persistence.Records;
using LamuFlix.Infrastructure.RabbitMq;
using LamuFlix.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using Shouldly;
using Xunit;

namespace LamuFlix.IntegrationTests;

public sealed class MarkedTitleRecommendationTransportTests(
    PostgresFixture postgres,
    RabbitMqFixture rabbitMq,
    SecondaryMetadataProviderProbe tmdb)
    : IClassFixture<PostgresFixture>,
        IClassFixture<RabbitMqFixture>,
        IClassFixture<SecondaryMetadataProviderProbe>,
        IAsyncLifetime
{
    private static readonly DateTimeOffset RecordedAt = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);
    private const int MarkedId = 901;
    private const string RecommendationsPath = "/3/movie/901/recommendations";

    private const string PageOneBody = """
        {
          "page": 1,
          "total_pages": 1,
          "total_results": 2,
          "results": [
            { "id": 911, "title": "First recommendation", "release_date": "1999-05-19", "poster_path": "/first.jpg" },
            { "id": 912, "title": "Second recommendation", "release_date": "2004-11-16", "poster_path": null }
          ]
        }
        """;

    private const string WrongPageBody = """
        {
          "page": 2,
          "total_pages": 2,
          "total_results": 1,
          "results": [
            { "id": 913, "title": "Later page", "release_date": "2010-01-01", "poster_path": "/later.jpg" }
          ]
        }
        """;

    private RabbitMqProbe? probe;

    public async ValueTask InitializeAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        await postgres.ResetAsync(ct);
        await rabbitMq.ResetTopologyAsync(ct);
        await tmdb.ResetAsync(ct);
        probe = new RabbitMqProbe(rabbitMq);
        await probe.InitializeAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (probe is not null)
        {
            await probe.DisposeAsync();
            probe = null;
        }
    }

    [Fact]
    public async Task Transport_SuccessfulDelivery_ReplacesRowsThroughRealRabbitMqAndFakeTmdbPageOne()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedChoiceAsync(OutsideLibraryChoice.Liked, ct);
        await SeedRowsAsync([new MarkedTitleRecommendation(930, "Stale", null, null)], ct);
        tmdb.StubPath(RecommendationsPath, 200, PageOneBody);
        using var fetcherScope = tmdb.BuildServices().CreateScope();
        var fetcher = fetcherScope.ServiceProvider.GetRequiredService<IMarkedTitleRecommendationFetcher>();
        await using var host = NewHost(fetcher: fetcher);

        // act
        await host.StartAsync(ct);
        await host.Publisher.EnqueueAsync(new MarkedTitleRecommendationRequested(MarkedId, 1), ct);
        var rows = await WaitForRowsAsync([911, 912], ct);
        await host.StopAsync(CancellationToken.None);

        // assert
        rows.Count.ShouldBe(2);
        rows[0].Title.ShouldBe("First recommendation");
        rows[0].ReleaseYear.ShouldBe(1999);
        rows[0].PosterPath.ShouldBe("/first.jpg");
        rows[1].RecommendedTmdbId.ShouldBe(912);
        rows[1].ReleaseYear.ShouldBe(2004);
        tmdb.RequestPaths.ShouldContain(RecommendationsPath);
        tmdb.QueryValues("page").ShouldContain("1");
        (await QuietCountAsync(RabbitMqTopology.MarkedTitleRequestedQueue, ct)).ShouldBe(0U);
        (await QuietCountAsync(RabbitMqTopology.MarkedTitleRetryQueue, ct)).ShouldBe(0U);
        (await QuietGetAsync(RabbitMqTopology.MarkedTitleDeadLetterQueue, ct)).ShouldBeNull();
    }

    [Fact]
    public async Task Transport_RetryableFailure_RetriesThenDeadLettersWithExhaustedHeadersAndPreservesPriorRows()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedChoiceAsync(OutsideLibraryChoice.Liked, ct);
        await SeedRowsAsync([new MarkedTitleRecommendation(970, "Prior page", 1998, "/prior.jpg")], ct);
        tmdb.StubPath(RecommendationsPath, 429, string.Empty);
        using var fetcherScope = tmdb.BuildServices().CreateScope();
        var fetcher = fetcherScope.ServiceProvider.GetRequiredService<IMarkedTitleRecommendationFetcher>();
        await using var host = NewHost(maxAttempts: 2, fetcher: fetcher);
        await rabbitMq.DeleteTopologyAsync(ct);
        await host.Topology.EnsureDeclaredAsync(ct);

        // act
        await host.StartAsync(ct);
        await host.Publisher.EnqueueAsync(new MarkedTitleRecommendationRequested(MarkedId, 1), ct);
        var dead = await PollGetMatchingAsync(
            RabbitMqTopology.MarkedTitleDeadLetterQueue,
            candidate => Read(candidate).TmdbId == MarkedId,
            ct);
        await host.StopAsync(CancellationToken.None);

        // assert
        dead.ShouldNotBeNull();
        Read(dead).Attempt.ShouldBe(2);
        Header(dead, "x-lamuflix-failure-category").ShouldBe("rate_limited");
        Header(dead, "x-lamuflix-failure-reason").ShouldBe("max_attempts_exhausted");
        var rows = await RowsAsync(ct);
        rows.Count.ShouldBe(1);
        rows[0].Title.ShouldBe("Prior page");
        rows[0].PosterPath.ShouldBe("/prior.jpg");
        tmdb.RequestPaths.Count(path => string.Equals(path, RecommendationsPath, StringComparison.Ordinal))
            .ShouldBeGreaterThanOrEqualTo(2);
        (await QuietCountAsync(RabbitMqTopology.MarkedTitleRequestedQueue, ct)).ShouldBe(0U);
        (await QuietCountAsync(RabbitMqTopology.MarkedTitleRetryQueue, ct)).ShouldBe(0U);
    }

    [Fact]
    public async Task Transport_NonRetryableFailure_DeadLettersImmediatelyWithClosedCodeHeadersAndPreservesPriorRows()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedChoiceAsync(OutsideLibraryChoice.Liked, ct);
        await SeedRowsAsync([new MarkedTitleRecommendation(970, "Prior page", 1998, "/prior.jpg")], ct);
        tmdb.StubPath(RecommendationsPath, 200, WrongPageBody);
        using var fetcherScope = tmdb.BuildServices().CreateScope();
        var fetcher = fetcherScope.ServiceProvider.GetRequiredService<IMarkedTitleRecommendationFetcher>();
        await using var host = NewHost(fetcher: fetcher);

        // act
        await host.StartAsync(ct);
        await host.Publisher.EnqueueAsync(new MarkedTitleRecommendationRequested(MarkedId, 1), ct);
        var dead = await PollGetMatchingAsync(
            RabbitMqTopology.MarkedTitleDeadLetterQueue,
            candidate => Read(candidate).TmdbId == MarkedId,
            ct);
        await host.StopAsync(CancellationToken.None);

        // assert
        dead.ShouldNotBeNull();
        Read(dead).Attempt.ShouldBe(1);
        Header(dead, "x-lamuflix-failure-category").ShouldBe("invalid_response");
        Header(dead, "x-lamuflix-failure-reason").ShouldBe("non_retryable");
        var rows = await RowsAsync(ct);
        rows.Count.ShouldBe(1);
        rows[0].Title.ShouldBe("Prior page");
        await using var verification = postgres.CreateMigratedContext();
        (await verification.Movies.AsNoTracking().CountAsync(ct)).ShouldBe(0);
        (await verification.OutsideLibraryChoices.AsNoTracking().CountAsync(ct)).ShouldBe(1);
        (await QuietCountAsync(RabbitMqTopology.MarkedTitleRequestedQueue, ct)).ShouldBe(0U);
        (await QuietCountAsync(RabbitMqTopology.MarkedTitleRetryQueue, ct)).ShouldBe(0U);
    }

    [Fact]
    public async Task Transport_MalformedBody_DeadLettersWithoutFetchingOrWriting()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        await SeedChoiceAsync(OutsideLibraryChoice.Liked, ct);
        using var fetcherScope = tmdb.BuildServices().CreateScope();
        var fetcher = fetcherScope.ServiceProvider.GetRequiredService<IMarkedTitleRecommendationFetcher>();
        await using var host = NewHost(fetcher: fetcher);

        // act
        await host.StartAsync(ct);
        await ActiveProbe().PublishAsync(
            RabbitMqTopology.MarkedTitleRequestedRoutingKey,
            "not json"u8.ToArray(),
            ct);
        var dead = await PollGetAsync(RabbitMqTopology.MarkedTitleDeadLetterQueue, ct);
        await host.StopAsync(CancellationToken.None);

        // assert
        dead.ShouldNotBeNull();
        tmdb.RequestPaths.ShouldNotContain(RecommendationsPath);
        (await RowsAsync(ct)).ShouldBeEmpty();
    }

    private TransportHost NewHost(int maxAttempts = 3, IMarkedTitleRecommendationFetcher? fetcher = null)
    {
        var options = rabbitMq.Options;
        var owner = new RabbitMqConnectionOwner(Options.Create(options));
        var enrichment = Options.Create(new EnrichmentOptions { MaxAttempts = maxAttempts });
        var topology = new RabbitMqTopology(owner, Options.Create(options), enrichment);
        var publisher = new RabbitMqEnrichmentQueuePublisher(topology, owner);
        var services = new ServiceCollection();
        services.AddDbContext<LamuFlixDbContext>(builder =>
            builder.UseNpgsql(postgres.ConnectionString, vector => vector.UseVector()));
        services.AddSingleton(Options.Create(options));
        services.AddSingleton(enrichment);
        services.AddSingleton(enrichment.Value);
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(owner);
        services.AddSingleton(topology);
        services.AddSingleton(publisher);
        services.AddScoped<EfOutsideLibraryChoiceStore>();
        if (fetcher is not null)
        {
            services.AddSingleton(fetcher);
        }

        services.AddScoped<MarkedTitleRecommendationProcessor>();
        services.AddLogging();
        var provider = services.BuildServiceProvider();
        var consumer = new MarkedTitleRecommendationsConsumer(
            owner,
            topology,
            publisher,
            provider.GetRequiredService<IServiceScopeFactory>(),
            enrichment,
            NullLogger<MarkedTitleRecommendationsConsumer>.Instance);
        return new TransportHost(owner, topology, publisher, consumer, provider);
    }

    private sealed class TransportHost(
        RabbitMqConnectionOwner owner,
        RabbitMqTopology topology,
        RabbitMqEnrichmentQueuePublisher publisher,
        MarkedTitleRecommendationsConsumer consumer,
        ServiceProvider services) : IAsyncDisposable
    {
        public RabbitMqTopology Topology { get; } = topology;

        public RabbitMqEnrichmentQueuePublisher Publisher { get; } = publisher;

        public Task StartAsync(CancellationToken cancellationToken) => consumer.StartAsync(cancellationToken);

        public Task StopAsync(CancellationToken cancellationToken) => consumer.StopAsync(cancellationToken);

        public ValueTask DisposeAsync()
        {
            services.Dispose();
            return owner.DisposeAsync();
        }
    }

    private RabbitMqProbe ActiveProbe() =>
        probe ?? throw new InvalidOperationException("The RabbitMQ probe has not been initialized.");

    private Task<BasicGetResult?> PollGetAsync(string queue, CancellationToken ct) =>
        ActiveProbe().PollGetAsync(queue, ct);

    private Task<BasicGetResult?> PollGetMatchingAsync(
        string queue,
        Func<BasicGetResult, bool> accept,
        CancellationToken ct) =>
        ActiveProbe().PollGetMatchingAsync(queue, accept, ct);

    private Task<BasicGetResult?> QuietGetAsync(string queue, CancellationToken ct) =>
        ActiveProbe().PollQuietGetAsync(queue, ct);

    private Task<uint> QuietCountAsync(string queue, CancellationToken ct) =>
        ActiveProbe().PollQuietMessageCountAsync(queue, ct);

    private static MarkedTitleRecommendationRequested Read(BasicGetResult message) =>
        JsonSerializer.Deserialize<MarkedTitleRecommendationRequested>(
            Encoding.UTF8.GetString(message.Body.Span),
            SerializerOptions).ShouldNotBeNull();

    private static string? Header(BasicGetResult message, string name) =>
        TraceContextCarrier.TryReadHeader(message.BasicProperties.Headers, name, out var value) ? value : null;

    private async Task SeedChoiceAsync(OutsideLibraryChoice choice, CancellationToken ct)
    {
        await using var context = postgres.CreateMigratedContext();
        context.OutsideLibraryChoices.Add(new OutsideLibraryChoiceRecord
        {
            TmdbId = MarkedId,
            Choice = choice,
            Title = "Marked title",
            RecordedAtUtc = RecordedAt,
        });
        await context.SaveChangesAsync(ct);
    }

    private async Task SeedRowsAsync(IReadOnlyList<MarkedTitleRecommendation> recommendations, CancellationToken ct)
    {
        await using var context = postgres.CreateMigratedContext();
        context.MarkedTitleRecommendations.AddRange(recommendations.Select(recommendation =>
            new MarkedTitleRecommendationRecord
            {
                MarkedTmdbId = MarkedId,
                RecommendedTmdbId = recommendation.RecommendedTmdbId,
                Title = recommendation.Title,
                ReleaseYear = recommendation.ReleaseYear,
                PosterPath = recommendation.PosterPath,
            }));
        await context.SaveChangesAsync(ct);
    }

    private async Task<List<MarkedTitleRecommendationRecord>> RowsAsync(CancellationToken ct)
    {
        await using var verification = postgres.CreateMigratedContext();
        return await verification.MarkedTitleRecommendations.AsNoTracking()
            .Where(row => row.MarkedTmdbId == MarkedId)
            .OrderBy(row => row.RecommendedTmdbId)
            .ToListAsync(ct);
    }

    private async Task<List<MarkedTitleRecommendationRecord>> WaitForRowsAsync(
        IReadOnlyList<int> expectedIds,
        CancellationToken ct)
    {
        var deadline = TimeProvider.System.GetUtcNow() + TimeSpan.FromSeconds(30);
        while (TimeProvider.System.GetUtcNow() < deadline)
        {
            var rows = await RowsAsync(ct);
            if (rows.Select(row => row.RecommendedTmdbId).SequenceEqual(expectedIds))
            {
                return rows;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(100), ct);
        }

        return await RowsAsync(ct);
    }
}
