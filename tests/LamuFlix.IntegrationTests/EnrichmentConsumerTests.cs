using System;
using System.Collections.Concurrent;
using System.IO;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using FluentValidation;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Enrichment;
using LamuFlix.Core.Options;
using LamuFlix.Core.Pipeline;
using LamuFlix.Core.Ports;
using LamuFlix.Infrastructure.Pipeline;
using LamuFlix.Infrastructure.RabbitMq;
using LamuFlix.Tests.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;
using Shouldly;
using Xunit;

namespace LamuFlix.IntegrationTests;

public sealed class EnrichmentConsumerTests(RabbitMqFixture fixture) : IClassFixture<RabbitMqFixture>, IAsyncLifetime
{
    private static readonly TimeSpan ClaimLease = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan ShortRetryTtl = TimeSpan.FromMilliseconds(1500);
    private const int DefaultMaxAttempts = 3;
    private const int SmallMaxAttempts = 2;
    private const string SkippedOutcomeValue = "skipped";

    private readonly RabbitMqProbe probe = new(fixture);

    public async ValueTask InitializeAsync() => await fixture.ResetTopologyAsync(TestContext.Current.CancellationToken);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Consumer_ARetryableOutcome_ReclaimsAndCallsTheProviderAgain()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = NewHost(_ => new MetadataLookupResult.Failed(EnrichmentFailureCategory.ProviderUnavailable));
        var movie = host.AddPendingMovie(101);

        await host.StartAsync(ct);
        await host.Publisher.EnqueueAsync(new EnrichmentRequested(movie, 1), ct);
        await host.WaitForProviderCallsAsync(ct, 2);
        await host.StopAsync(CancellationToken.None);

        host.Repository.Find(movie).ShouldNotBeNull().EnrichmentAttempts.ShouldBe(2);
        (await probe.PollQuietGetAsync(RabbitMqTopology.DeadLetterQueue, ct)).ShouldBeNull();
    }

    [Fact]
    public async Task Consumer_ADelayedRetryOutcome_ReclaimsAndCallsTheProviderAgain()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = NewHost(_ => new MetadataLookupResult.Failed(EnrichmentFailureCategory.RateLimited));
        var movie = host.AddPendingMovie(102);

        await host.StartAsync(ct);
        await host.Publisher.EnqueueAsync(new EnrichmentRequested(movie, 1), ct);
        await host.WaitForProviderCallsAsync(ct, 2);
        await host.StopAsync(CancellationToken.None);

        host.Repository.Find(movie).ShouldNotBeNull().EnrichmentAttempts.ShouldBe(2);
    }

    public static TheoryData<EnrichmentFailureCategory> RetryableCategories() =>
        new()
        {
            EnrichmentFailureCategory.ProviderUnavailable,
            EnrichmentFailureCategory.RateLimited,
        };

    [Theory]
    [MemberData(nameof(RetryableCategories))]
    public async Task Consumer_ARetryableFailureBelowMax_RepublishesToRetryAndReturnsThroughTheTtl(
        EnrichmentFailureCategory category)
    {
        var ct = TestContext.Current.CancellationToken;
        var gateEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var gate = new MovieId(403);
        var gateTitle = $"Movie {gate.Value}";
        await fixture.DeleteTopologyAsync(ct);
        await using var host = NewHost(
            lookup => lookup.Title == gateTitle
                ? new MetadataLookupResult.Found(new MovieMetadata("Enriched"))
                : new MetadataLookupResult.Failed(category),
            maxAttempts: SmallMaxAttempts,
            rabbitOptions: fixture.Options with { RetryDelay = ShortRetryTtl },
            beforeLookup: (lookup, _) => lookup.Title == gateTitle
                ? HoldTheGate(gateEntered, releaseGate, ct)
                : Task.CompletedTask);
        await host.Topology.EnsureDeclaredAsync(ct);
        var ingress = host.AddPendingMovie(401);
        var subject = host.AddPendingMovie(402);
        host.AddPendingMovie(gate.Value);

        await host.StartAsync(ct);
        await host.Publisher.EnqueueAsync(new EnrichmentRequested(ingress, 1), ct);
        var republished = await probe.PollGetMatchingAsync(
            RabbitMqTopology.RetryQueue,
            candidate => Read(candidate).MovieId.Value == ingress.Value,
            ct);
        republished.ShouldNotBeNull();
        Read(republished).Attempt.ShouldBe(2);
        RawHeader(republished, "x-lamuflix-failure-category").ShouldBeNull();
        RawHeader(republished, "x-lamuflix-failure-reason").ShouldBeNull();
        RawHeader(republished, "x-lamuflix-failure-attempt").ShouldBeNull();
        Header(republished, TraceContextCarrier.TraceParentHeader).ShouldStartWith("00-");

        await host.Publisher.EnqueueAsync(new EnrichmentRequested(subject, 1), ct);
        await host.Publisher.EnqueueAsync(new EnrichmentRequested(gate, 1), ct);
        try
        {
            await gateEntered.Task.WaitAsync(TimeSpan.FromSeconds(30), ct);
            (await probe.PollMessageCountAsync(RabbitMqTopology.RequestedQueue, ct)).ShouldBeGreaterThan(0U);
        }
        finally
        {
            host.Time.Advance(ClaimLease + TimeSpan.FromMilliseconds(250));
            releaseGate.TrySetResult();
        }

        await host.WaitForProviderCallsAsync(ct, 4);
        var dead = await probe.PollGetMatchingAsync(
            RabbitMqTopology.DeadLetterQueue,
            candidate => Read(candidate).MovieId.Value == subject.Value,
            ct);
        await host.StopAsync(CancellationToken.None);

        dead.ShouldNotBeNull();
        host.Repository.Find(ingress).ShouldNotBeNull().EnrichmentAttempts.ShouldBe(1);
        host.Repository.Find(subject).ShouldNotBeNull().Status.ShouldBe(EnrichmentStatus.Failed);
        host.Repository.Find(subject).ShouldNotBeNull().EnrichmentAttempts.ShouldBe(2);
        host.Repository.Find(gate).ShouldNotBeNull().Status.ShouldBe(EnrichmentStatus.Enriched);
        host.Provider.Calls.ShouldBe(4);
        (await ReadyMessageCountAsync(RabbitMqTopology.RequestedQueue, ct)).ShouldBe(0U);
        (await ReadyMessageCountAsync(RabbitMqTopology.RetryQueue, ct)).ShouldBe(0U);
    }

    [Fact]
    public async Task Consumer_AnEligibleEnrichmentWithThumbnailsEnabled_PublishesBeforeAck()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = NewHost(
            _ => new MetadataLookupResult.Found(new MovieMetadata("Enriched")),
            thumbnailOptions: new ThumbnailOptions { Enabled = true });
        var movie = host.AddPendingMovie(1101);

        await host.StartAsync(ct);
        await host.Publisher.EnqueueAsync(new EnrichmentRequested(movie, 1), ct);
        await host.WaitForStatusAsync(ct, movie, EnrichmentStatus.Enriched);
        var published = await probe.PollConsumeAsync(
            RabbitMqTopology.ThumbnailQueue,
            candidate => ReadThumbnail(candidate).MovieId.Value == 1101,
            ct);
        await host.StopAsync(CancellationToken.None);

        published.ShouldNotBeNull();
        var publishedPath = ReadThumbnail(published).FilePath;
        publishedPath.ShouldBe(host.Repository.Find(movie).ShouldNotBeNull().Path.Value);
        publishedPath.ShouldBe("library/movies/a");
        Path.IsPathRooted(publishedPath).ShouldBeFalse();
        ThumbnailTraceParent(published).ShouldStartWith("00-");
        (await ReadyMessageCountAsync(RabbitMqTopology.RequestedQueue, ct)).ShouldBe(0U);
    }

    [Fact]
    public async Task Consumer_APosterPresentMovie_DoesNotPublishAThumbnail()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = NewHost(
            _ => new MetadataLookupResult.Found(
                new MovieMetadata("Enriched", posterUrl: "https://example.test/poster.jpg")),
            thumbnailOptions: new ThumbnailOptions { Enabled = true });
        var movie = host.AddPendingMovie(1102);

        await host.StartAsync(ct);
        await host.Publisher.EnqueueAsync(new EnrichmentRequested(movie, 1), ct);
        await host.WaitForStatusAsync(ct, movie, EnrichmentStatus.Enriched);
        await host.StopAsync(CancellationToken.None);

        (await ReadyMessageCountAsync(RabbitMqTopology.ThumbnailQueue, ct)).ShouldBe(0U);
    }

    [Fact]
    public async Task Consumer_ACompletedEnrichmentWithThumbnailsDisabled_DoesNotPublishAThumbnail()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = NewHost(_ => new MetadataLookupResult.Found(new MovieMetadata("Enriched")));
        var movie = host.AddPendingMovie(1103);

        await host.StartAsync(ct);
        await host.Publisher.EnqueueAsync(new EnrichmentRequested(movie, 1), ct);
        await host.WaitForStatusAsync(ct, movie, EnrichmentStatus.Enriched);
        await host.StopAsync(CancellationToken.None);

        (await ReadyMessageCountAsync(RabbitMqTopology.ThumbnailQueue, ct)).ShouldBe(0U);
    }

    [Fact]
    public async Task Consumer_AThumbnailPublicationFailure_DoesNotAckAndDeadLettersTheEnrichment()
    {
        var ct = TestContext.Current.CancellationToken;
        var liveness = new RecordingLiveness();
        await using var host = NewHost(
            _ => new MetadataLookupResult.Found(new MovieMetadata("Enriched")),
            liveness: liveness,
            thumbnailOptions: new ThumbnailOptions { Enabled = true });
        var movie = host.AddPendingMovie(1104);

        await host.StartAsync(ct);
        await WaitUntilListeningAsync(liveness, ct);
        await host.DeleteThumbnailQueueAsync(ct);
        await host.Publisher.EnqueueAsync(new EnrichmentRequested(movie, 1), ct);
        var dead = await probe.PollGetMatchingAsync(
            RabbitMqTopology.DeadLetterQueue,
            candidate => Read(candidate).MovieId.Value == 1104,
            ct);
        await host.StopAsync(CancellationToken.None);

        dead.ShouldNotBeNull();
    }

    [Fact]
    public async Task Consumer_ASuccessfulOutcome_IsAckedAndTheMovieIsEnriched()
    {
        var ct = TestContext.Current.CancellationToken;
        var delivered = new ConcurrentQueue<Activity>();
        using var listener = ObserveConsumerDeliveries(delivered);
        await using var host = NewHost(_ => new MetadataLookupResult.Found(new MovieMetadata("Enriched")));
        var movie = host.AddPendingMovie(103);

        await host.StartAsync(ct);
        await host.Publisher.EnqueueAsync(new EnrichmentRequested(movie, 1), ct);
        await WaitForDeliveryAsync(delivered, movie, ct);
        var readyWhileConsuming = await ReadyMessageCountAsync(RabbitMqTopology.RequestedQueue, ct);
        await host.StopAsync(CancellationToken.None);

        host.Repository.Find(movie).ShouldNotBeNull().Status.ShouldBe(EnrichmentStatus.Enriched);
        readyWhileConsuming.ShouldBe(0U);
        await ShouldHaveEmptyQueuesAsync(ct);
    }

    [Fact]
    public async Task Consumer_ANotFoundOutcome_IsAckedWithoutRetryOrDeadLetterEntry()
    {
        var ct = TestContext.Current.CancellationToken;
        var delivered = new ConcurrentQueue<Activity>();
        using var listener = ObserveConsumerDeliveries(delivered);
        await using var host = NewHost(_ => new MetadataLookupResult.NotFound());
        var movie = host.AddPendingMovie(301);

        await host.StartAsync(ct);
        await host.Publisher.EnqueueAsync(new EnrichmentRequested(movie, 1), ct);
        await WaitForDeliveryAsync(delivered, movie, ct);
        var readyWhileConsuming = await ReadyMessageCountAsync(RabbitMqTopology.RequestedQueue, ct);
        await host.StopAsync(CancellationToken.None);

        host.Repository.Find(movie).ShouldNotBeNull().Status.ShouldBe(EnrichmentStatus.NotFound);
        readyWhileConsuming.ShouldBe(0U);
        await ShouldHaveEmptyQueuesAsync(ct);
    }

    [Fact]
    public async Task Consumer_ATerminalOutcome_ReachesTheDeadLetterQueueAndMarksTheMovieFailed()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = NewHost(_ => new MetadataLookupResult.Failed(EnrichmentFailureCategory.InvalidResponse));
        var movie = host.AddPendingMovie(104);

        await host.StartAsync(ct);
        await host.Publisher.EnqueueAsync(new EnrichmentRequested(movie, DefaultMaxAttempts), ct);
        var dead = await probe.PollGetMatchingAsync(
            RabbitMqTopology.DeadLetterQueue,
            candidate => Read(candidate).MovieId.Value == 104,
            ct);
        await host.StopAsync(CancellationToken.None);

        dead.ShouldNotBeNull();
        host.Repository.Find(movie).ShouldNotBeNull().Status.ShouldBe(EnrichmentStatus.Failed);
    }

    public static TheoryData<EnrichmentFailureCategory, int, string, string> TerminalRoutes() =>
        new()
        {
            { EnrichmentFailureCategory.InvalidResponse, 1, "invalid_response", "non_retryable" },
            {
                EnrichmentFailureCategory.ProviderUnavailable,
                SmallMaxAttempts,
                "provider_unavailable",
                "max_attempts_exhausted"
            },
            {
                EnrichmentFailureCategory.ProviderUnavailable,
                SmallMaxAttempts + 1,
                "provider_unavailable",
                "max_attempts_exhausted"
            },
        };

    [Theory]
    [MemberData(nameof(TerminalRoutes))]
    public async Task Consumer_ATerminalFailure_ReachesTheDeadLetterQueueWithClosedCodeHeaders(
        EnrichmentFailureCategory category,
        int attempt,
        string expectedCategory,
        string expectedReason)
    {
        var ct = TestContext.Current.CancellationToken;
        await fixture.DeleteTopologyAsync(ct);
        await using var host = NewHost(
            _ => new MetadataLookupResult.Failed(category),
            maxAttempts: SmallMaxAttempts);
        await host.Topology.EnsureDeclaredAsync(ct);
        var movie = host.AddPendingMovie(501);

        await host.StartAsync(ct);
        await host.Publisher.EnqueueAsync(new EnrichmentRequested(movie, attempt), ct);
        var dead = await probe.PollGetMatchingAsync(
            RabbitMqTopology.DeadLetterQueue,
            candidate => Read(candidate).MovieId.Value == movie.Value,
            ct);
        await host.StopAsync(CancellationToken.None);

        dead.ShouldNotBeNull();
        Read(dead).Attempt.ShouldBe(attempt);
        Header(dead, "x-lamuflix-failure-category").ShouldBe(expectedCategory);
        Header(dead, "x-lamuflix-failure-reason").ShouldBe(expectedReason);
        RawHeader(dead, "x-lamuflix-failure-attempt").ShouldBeOfType<int>().ShouldBe(attempt);
        Header(dead, TraceContextCarrier.TraceParentHeader).ShouldStartWith("00-");
        host.Repository.Find(movie).ShouldNotBeNull().Status.ShouldBe(EnrichmentStatus.Failed);
        host.Provider.Calls.ShouldBe(1);
        (await ReadyMessageCountAsync(RabbitMqTopology.RequestedQueue, ct)).ShouldBe(0U);
        (await ReadyMessageCountAsync(RabbitMqTopology.RetryQueue, ct)).ShouldBe(0U);
    }

    [Fact]
    public async Task Consumer_ARetryableFailureAtMaxMinusOne_RetriesOnceAndThenTerminatesInTheDeadLetterQueue()
    {
        var ct = TestContext.Current.CancellationToken;
        await fixture.DeleteTopologyAsync(ct);
        await using var host = NewHost(
            _ => new MetadataLookupResult.Failed(EnrichmentFailureCategory.ProviderUnavailable),
            maxAttempts: SmallMaxAttempts);
        await host.Topology.EnsureDeclaredAsync(ct);
        var movie = host.AddPendingMovie(601);

        await host.StartAsync(ct);
        await host.Publisher.EnqueueAsync(new EnrichmentRequested(movie, 1), ct);

        (await probe.PollMessageCountAsync(RabbitMqTopology.RetryQueue, ct)).ShouldBeGreaterThan(0U);
        await host.WaitForProviderCallsAsync(ct, 2);
        var dead = await probe.PollGetMatchingAsync(
            RabbitMqTopology.DeadLetterQueue,
            candidate => Read(candidate).MovieId.Value == movie.Value,
            ct);
        await host.StopAsync(CancellationToken.None);

        dead.ShouldNotBeNull();
        Read(dead).Attempt.ShouldBe(SmallMaxAttempts);
        Header(dead, "x-lamuflix-failure-category").ShouldBe("provider_unavailable");
        Header(dead, "x-lamuflix-failure-reason").ShouldBe("max_attempts_exhausted");
        RawHeader(dead, "x-lamuflix-failure-attempt").ShouldBeOfType<int>().ShouldBe(SmallMaxAttempts);
        host.Provider.Calls.ShouldBe(2);
        host.Repository.Find(movie).ShouldNotBeNull().Status.ShouldBe(EnrichmentStatus.Failed);
        (await ReadyMessageCountAsync(RabbitMqTopology.RequestedQueue, ct)).ShouldBe(0U);
        (await ReadyMessageCountAsync(RabbitMqTopology.RetryQueue, ct)).ShouldBe(0U);
    }

    [Fact]
    public async Task Consumer_AMalformedBody_ReachesTheDeadLetterQueue()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = NewHost(_ => new MetadataLookupResult.NotFound());
        await host.Topology.EnsureDeclaredAsync(ct);
        await probe.PublishAsync(RabbitMqTopology.RequestedRoutingKey, "not json"u8.ToArray(), ct);

        await host.StartAsync(ct);
        var dead = await probe.PollGetAsync(RabbitMqTopology.DeadLetterQueue, ct);
        await host.StopAsync(CancellationToken.None);

        dead.ShouldNotBeNull();
    }

    [Fact]
    public async Task Consumer_ADispatchThatThrows_ReachesTheDeadLetterQueueAndLeavesTheMoviePending()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = NewHost(_ => new MetadataLookupResult.Failed(EnrichmentFailureCategory.ProviderUnavailable));
        var movie = host.AddPendingMovie(701);
        await host.Topology.EnsureDeclaredAsync(ct);
        await host.Publisher.EnqueueAsync(new EnrichmentRequested(movie, 0), ct);

        await host.StartAsync(ct);
        var dead = await probe.PollGetMatchingAsync(
            RabbitMqTopology.DeadLetterQueue,
            candidate => Read(candidate).MovieId.Value == movie.Value,
            ct);
        await host.StopAsync(CancellationToken.None);

        dead.ShouldNotBeNull();
        RawHeader(dead, "x-lamuflix-failure-category").ShouldBeNull();
        RawHeader(dead, "x-lamuflix-failure-reason").ShouldBeNull();
        RawHeader(dead, "x-lamuflix-failure-attempt").ShouldBeNull();
        host.Provider.Calls.ShouldBe(0);
        host.Repository.Find(movie).ShouldNotBeNull().Status.ShouldBe(EnrichmentStatus.Pending);
        host.Repository.Find(movie).ShouldNotBeNull().EnrichmentAttempts.ShouldBe(0);
        (await ReadyMessageCountAsync(RabbitMqTopology.RequestedQueue, ct)).ShouldBe(0U);
        (await ReadyMessageCountAsync(RabbitMqTopology.RetryQueue, ct)).ShouldBe(0U);
    }

    [Fact]
    public async Task Consumer_ARefusedClaim_IsAckedAndNeverEnriched()
    {
        var ct = TestContext.Current.CancellationToken;
        var delivered = new ConcurrentQueue<Activity>();
        using var listener = ObserveConsumerDeliveries(delivered);
        await using var host = NewHost(_ => new MetadataLookupResult.Found(new MovieMetadata("Enriched")));
        var movie = new MovieId(105);
        await host.Repository.AddAsync(
            Movie.Rehydrate(
                movie,
                "Held",
                new LibraryPath("library/movies/a"),
                new MediaFormat("mkv"),
                false,
                null,
                EnrichmentStatus.Pending,
                null,
                0,
                null,
                host.Time.GetUtcNow()),
            ct);

        await host.StartAsync(ct);
        await host.Publisher.EnqueueAsync(new EnrichmentRequested(movie, 1), ct);
        await WaitForDeliveryAsync(delivered, movie, ct);
        var readyWhileConsuming = await ReadyMessageCountAsync(RabbitMqTopology.RequestedQueue, ct);
        await host.StopAsync(CancellationToken.None);

        host.Provider.Calls.ShouldBe(0);
        host.Repository.Find(movie).ShouldNotBeNull().Status.ShouldBe(EnrichmentStatus.Pending);
        host.Repository.Find(movie).ShouldNotBeNull().EnrichmentAttempts.ShouldBe(0);
        readyWhileConsuming.ShouldBe(0U);
        await ShouldHaveEmptyQueuesAsync(ct);
    }

    [Fact]
    public async Task Consumer_APrefetchOfOne_LeavesTheSecondMessageReady()
    {
        var ct = TestContext.Current.CancellationToken;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var host = NewHost(
            _ =>
            {
                entered.TrySetResult();
                release.Task.Wait(ct);
                return new MetadataLookupResult.NotFound();
            },
            prefetch: 1);
        var movie = host.AddPendingMovie(106);
        await host.Topology.EnsureDeclaredAsync(ct);
        await probe.DrainAsync(RabbitMqTopology.RequestedQueue, ct);
        await probe.DrainAsync(RabbitMqTopology.RetryQueue, ct);
        await host.Publisher.EnqueueAsync(new EnrichmentRequested(movie, 1), ct);
        await host.Publisher.EnqueueAsync(new EnrichmentRequested(movie, 1), ct);

        await host.StartAsync(ct);
        await entered.Task.WaitAsync(ct);
        try
        {
            (await probe.PollMessageCountAsync(RabbitMqTopology.RequestedQueue, ct)).ShouldBe(1U);
        }
        finally
        {
            release.TrySetResult();
        }

        await host.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Consumer_FourEnrichmentConcurrency_RunsFourFilmsAtOnceAndNeverFive()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        var entered = new int[1];
        var inFlight = new int[1];
        var maxInFlight = new int[1];
        var fourEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var host = NewHost(
            _ => new MetadataLookupResult.Found(new MovieMetadata("Enriched")),
            prefetch: 4,
            enrichmentConcurrency: 4,
            beforeLookup: async (_, token) =>
            {
                var now = Interlocked.Increment(ref entered[0]);
                var inFlightNow = Interlocked.Increment(ref inFlight[0]);
                int seen;
                while ((seen = Volatile.Read(ref maxInFlight[0])) < inFlightNow)
                {
                    if (Interlocked.CompareExchange(ref maxInFlight[0], inFlightNow, seen) == seen)
                    {
                        break;
                    }
                }

                if (now == 4)
                {
                    fourEntered.TrySetResult();
                }

                try
                {
                    await release.Task.WaitAsync(token);
                }
                finally
                {
                    Interlocked.Decrement(ref inFlight[0]);
                }
            });
        var movies = new[] { 501, 502, 503, 504, 505, 506 }.Select(host.AddPendingMovie).ToArray();
        await host.Topology.EnsureDeclaredAsync(ct);
        await probe.DrainAsync(RabbitMqTopology.RequestedQueue, ct);
        foreach (var movie in movies)
        {
            await host.Publisher.EnqueueAsync(new EnrichmentRequested(movie, 1), ct);
        }

        // act
        await host.StartAsync(ct);
        int enteredWhileHeld;
        try
        {
            await fourEntered.Task.WaitAsync(TimeSpan.FromSeconds(30), ct);
            await Task.Delay(TimeSpan.FromMilliseconds(500), ct);
            enteredWhileHeld = Volatile.Read(ref entered[0]);
        }
        finally
        {
            release.TrySetResult();
        }
        foreach (var movie in movies)
        {
            await host.WaitForStatusAsync(ct, movie, EnrichmentStatus.Enriched);
        }

        await host.StopAsync(CancellationToken.None);

        // assert
        enteredWhileHeld.ShouldBe(4);
        Volatile.Read(ref maxInFlight[0]).ShouldBe(4);
        host.Provider.Calls.ShouldBe(6);
        (await ReadyMessageCountAsync(RabbitMqTopology.RequestedQueue, ct)).ShouldBe(0U);
    }

    [Fact]
    public async Task Consumer_ConcurrencyOfOne_RunsFilmsSerially()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        var entered = new int[1];
        var firstEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var host = NewHost(
            _ => new MetadataLookupResult.Found(new MovieMetadata("Enriched")),
            prefetch: 1,
            enrichmentConcurrency: 1,
            beforeLookup: async (_, token) =>
            {
                if (Interlocked.Increment(ref entered[0]) == 1)
                {
                    firstEntered.TrySetResult();
                    await release.Task.WaitAsync(token);
                }
            });
        var first = host.AddPendingMovie(511);
        var second = host.AddPendingMovie(512);
        await host.Topology.EnsureDeclaredAsync(ct);
        await probe.DrainAsync(RabbitMqTopology.RequestedQueue, ct);
        await host.Publisher.EnqueueAsync(new EnrichmentRequested(first, 1), ct);
        await host.Publisher.EnqueueAsync(new EnrichmentRequested(second, 1), ct);

        // act
        await host.StartAsync(ct);
        await firstEntered.Task.WaitAsync(TimeSpan.FromSeconds(30), ct);
        await Task.Delay(TimeSpan.FromMilliseconds(500), ct);
        var enteredWhileHeld = Volatile.Read(ref entered[0]);
        release.TrySetResult();
        await host.WaitForStatusAsync(ct, first, EnrichmentStatus.Enriched);
        await host.WaitForStatusAsync(ct, second, EnrichmentStatus.Enriched);
        await host.StopAsync(CancellationToken.None);

        // assert
        enteredWhileHeld.ShouldBe(1);
        host.Provider.Calls.ShouldBe(2);
    }

    [Theory]
    [InlineData(8, 1, 711)]
    [InlineData(8, 4, 721)]
    public async Task Consumer_PrefetchAboveConcurrency_NeverExceedsTheConcurrency(ushort prefetch, int concurrency, int firstMovieId)
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        var entered = new int[1];
        var inFlight = new int[1];
        var maxInFlight = new int[1];
        var expectedEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var host = NewHost(
            _ => new MetadataLookupResult.Found(new MovieMetadata("Enriched")),
            prefetch: prefetch,
            enrichmentConcurrency: concurrency,
            beforeLookup: async (_, token) =>
            {
                var now = Interlocked.Increment(ref entered[0]);
                var inFlightNow = Interlocked.Increment(ref inFlight[0]);
                int seen;
                while ((seen = Volatile.Read(ref maxInFlight[0])) < inFlightNow)
                {
                    if (Interlocked.CompareExchange(ref maxInFlight[0], inFlightNow, seen) == seen)
                    {
                        break;
                    }
                }

                if (now == concurrency)
                {
                    expectedEntered.TrySetResult();
                }

                try
                {
                    await release.Task.WaitAsync(token);
                }
                finally
                {
                    Interlocked.Decrement(ref inFlight[0]);
                }
            });
        var movies = Enumerable.Range(firstMovieId, concurrency + 2).Select(host.AddPendingMovie).ToArray();
        await host.Topology.EnsureDeclaredAsync(ct);
        await probe.DrainAsync(RabbitMqTopology.RequestedQueue, ct);
        foreach (var movie in movies)
        {
            await host.Publisher.EnqueueAsync(new EnrichmentRequested(movie, 1), ct);
        }

        // act
        await host.StartAsync(ct);
        int enteredWhileHeld;
        try
        {
            await expectedEntered.Task.WaitAsync(TimeSpan.FromSeconds(30), ct);
            await Task.Delay(TimeSpan.FromMilliseconds(500), ct);
            enteredWhileHeld = Volatile.Read(ref entered[0]);
        }
        finally
        {
            release.TrySetResult();
        }

        foreach (var movie in movies)
        {
            await host.WaitForStatusAsync(ct, movie, EnrichmentStatus.Enriched);
        }

        await host.StopAsync(CancellationToken.None);

        // assert
        enteredWhileHeld.ShouldBe(concurrency);
        Volatile.Read(ref maxInFlight[0]).ShouldBe(concurrency);
        host.Provider.Calls.ShouldBe(movies.Length);
        (await ReadyMessageCountAsync(RabbitMqTopology.RequestedQueue, ct)).ShouldBe(0U);
    }

    [Fact]
    public async Task Consumer_StopWithFourInFlight_RestartLosesNothing()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        var entered = new int[1];
        var fourEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var host = NewHost(
            _ => new MetadataLookupResult.Found(new MovieMetadata("Enriched")),
            prefetch: 4,
            enrichmentConcurrency: 4,
            beforeLookup: async (_, token) =>
            {
                if (Interlocked.Increment(ref entered[0]) == 4)
                {
                    fourEntered.TrySetResult();
                }

                await Task.Delay(Timeout.Infinite, token);
            });
        var movies = new[] { 601, 602, 603, 604 }.Select(host.AddPendingMovie).ToArray();
        await host.Topology.EnsureDeclaredAsync(ct);
        await probe.DrainAsync(RabbitMqTopology.RequestedQueue, ct);
        foreach (var movie in movies)
        {
            await host.Publisher.EnqueueAsync(new EnrichmentRequested(movie, 1), ct);
        }

        // act
        await host.StartAsync(ct);
        await fourEntered.Task.WaitAsync(TimeSpan.FromSeconds(30), ct);
        await host.StopAsync(CancellationToken.None);
        host.Time.Advance(ClaimLease + TimeSpan.FromMilliseconds(250));
        await using var restarted = NewHost(
            _ => new MetadataLookupResult.Found(new MovieMetadata("Enriched")),
            prefetch: 4,
            enrichmentConcurrency: 4,
            repositoryOverride: host.Repository);
        await restarted.StartAsync(ct);
        foreach (var movie in movies)
        {
            await restarted.WaitForStatusAsync(ct, movie, EnrichmentStatus.Enriched);
        }

        await restarted.StopAsync(CancellationToken.None);

        // assert
        (await ReadyMessageCountAsync(RabbitMqTopology.RequestedQueue, ct)).ShouldBe(0U);
        (await ReadyMessageCountAsync(RabbitMqTopology.DeadLetterQueue, ct)).ShouldBe(0U);
        foreach (var movie in movies)
        {
            host.Repository.Find(movie).ShouldNotBeNull().Status.ShouldBe(EnrichmentStatus.Enriched);
        }
    }

    [Fact]
    public async Task Consumer_AFailedRepublish_NeverSuccessAcksAndLeavesTheMoviePending()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = NewHost(_ => new MetadataLookupResult.Failed(EnrichmentFailureCategory.Unknown));
        var movie = host.AddPendingMovie(107);
        await host.Topology.EnsureDeclaredAsync(ct);
        await probe.DrainAsync(RabbitMqTopology.RequestedQueue, ct);
        await host.Publisher.EnqueueAsync(new EnrichmentRequested(movie, 1), ct);
        await host.CloseRetryQueueAsync(ct);

        await host.StartAsync(ct);
        var dead = await probe.PollGetMatchingAsync(
            RabbitMqTopology.DeadLetterQueue,
            candidate => Read(candidate).MovieId.Value == 107,
            ct);
        await host.StopAsync(CancellationToken.None);

        dead.ShouldNotBeNull();
        host.Repository.Find(movie).ShouldNotBeNull().Status.ShouldBe(EnrichmentStatus.Pending);
    }

    [Fact]
    public async Task Consumer_ANonEmptyPlotEnrichment_PublishesOneFeaturesMessageAndAcksTheEnrichment()
    {
        var ct = TestContext.Current.CancellationToken;
        var delivered = new ConcurrentQueue<Activity>();
        using var listener = ObserveConsumerDeliveries(delivered);
        await using var host = NewHost(_ =>
            new MetadataLookupResult.Found(new MovieMetadata("Enriched Title", synopsis: "A persisted plot.")));
        var movie = host.AddPendingMovie(120);

        await host.StartAsync(ct);
        await host.Publisher.EnqueueAsync(new EnrichmentRequested(movie, 1), ct);
        await WaitForDeliveryAsync(delivered, movie, ct);
        (await probe.PollMessageCountAsync(RabbitMqTopology.FeaturesRequestedQueue, ct)).ShouldBe(1U);
        var features = await probe.PollGetMatchingAsync(
            RabbitMqTopology.FeaturesRequestedQueue,
            candidate => ReadFeatures(candidate).MovieId.Value == movie.Value,
            ct);
        await host.StopAsync(CancellationToken.None);

        features.ShouldNotBeNull();
        ReadFeatures(features).Attempt.ShouldBe(1);
        host.Repository.Find(movie).ShouldNotBeNull().Status.ShouldBe(EnrichmentStatus.Enriched);
        await ShouldHaveEmptyQueuesAsync(ct);
        await ShouldHaveEmptyFeaturesQueuesAsync(ct);
    }

    [Fact]
    public async Task Consumer_AnEmptyPlotEnrichment_PublishesNoFeaturesMessage()
    {
        var ct = TestContext.Current.CancellationToken;
        var delivered = new ConcurrentQueue<Activity>();
        using var listener = ObserveConsumerDeliveries(delivered);
        await using var host = NewHost(_ =>
            new MetadataLookupResult.Found(new MovieMetadata("Enriched Title", synopsis: "   ")));
        var movie = host.AddPendingMovie(121);

        await host.StartAsync(ct);
        await host.Publisher.EnqueueAsync(new EnrichmentRequested(movie, 1), ct);
        await WaitForDeliveryAsync(delivered, movie, ct);
        await host.StopAsync(CancellationToken.None);

        host.Repository.Find(movie).ShouldNotBeNull().Status.ShouldBe(EnrichmentStatus.Enriched);
        await ShouldHaveEmptyQueuesAsync(ct);
        await ShouldHaveEmptyFeaturesQueuesAsync(ct);
    }

    [Fact]
    public async Task Consumer_APostSaveFeaturesPublishFailure_DeadLettersTheEnrichmentAndMarksTheActivityError()
    {
        var ct = TestContext.Current.CancellationToken;
        var delivered = new ConcurrentQueue<Activity>();
        using var listener = ObserveConsumerDeliveries(delivered);
        var logs = new RecordingLogger<EnrichmentConsumer>();
        await using var host = NewHost(
            _ => new MetadataLookupResult.Found(new MovieMetadata("Enriched Title", synopsis: "A persisted plot.")),
            logger: logs);
        var movie = host.AddPendingMovie(122);
        await host.Topology.EnsureDeclaredAsync(ct);
        await host.CloseFeaturesRequestedQueueAsync(ct);

        await host.StartAsync(ct);
        await host.Publisher.EnqueueAsync(new EnrichmentRequested(movie, 1), ct);
        var dead = await probe.PollGetMatchingAsync(
            RabbitMqTopology.DeadLetterQueue,
            candidate => Read(candidate).MovieId.Value == movie.Value,
            ct);
        var failed = (await WaitForDeliveryAsync(delivered, movie, ct)).ShouldHaveSingleItem();
        await WaitForLogAsync(logs, "dead-lettered", ct);
        await host.StopAsync(CancellationToken.None);

        dead.ShouldNotBeNull();
        failed.Status.ShouldBe(ActivityStatusCode.Error);
        failed.GetTagItem(TelemetryConstants.ErrorType).ShouldNotBeNull();
        host.Repository.Find(movie).ShouldNotBeNull().Status.ShouldBe(EnrichmentStatus.Enriched);
        (await ReadyMessageCountAsync(RabbitMqTopology.RequestedQueue, ct)).ShouldBe(0U);
        (await ReadyMessageCountAsync(RabbitMqTopology.RetryQueue, ct)).ShouldBe(0U);
    }

    [Fact]
    public async Task Consumer_ACancellationDuringFeaturesPublish_RequeuesTheEnrichmentDelivery()
    {
        var ct = TestContext.Current.CancellationToken;
        var publishEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var host = NewHost(
            _ => new MetadataLookupResult.Found(new MovieMetadata("Enriched Title", synopsis: "A persisted plot.")),
            featuresPublish: async (_, _, token) =>
            {
                publishEntered.TrySetResult();
                await Task.Delay(Timeout.Infinite, token);
            });
        var movie = host.AddPendingMovie(123);
        await host.Topology.EnsureDeclaredAsync(ct);
        await probe.DrainAsync(RabbitMqTopology.RequestedQueue, ct);
        await host.Publisher.EnqueueAsync(new EnrichmentRequested(movie, 1), ct);

        await host.StartAsync(ct);
        await publishEntered.Task.WaitAsync(TimeSpan.FromSeconds(30), ct);
        await host.StopAsync(CancellationToken.None);

        (await probe.PollGetMatchingAsync(
            RabbitMqTopology.RequestedQueue,
            candidate => Read(candidate).MovieId.Value == movie.Value,
            ct)).ShouldNotBeNull();
        host.Repository.Find(movie).ShouldNotBeNull().Status.ShouldBe(EnrichmentStatus.Enriched);
        (await ReadyMessageCountAsync(RabbitMqTopology.FeaturesRequestedQueue, ct)).ShouldBe(0U);
    }

    [Fact]
    public async Task Consumer_ARedeliveryAfterCommitWithARefusedClaim_SkipsWithoutRepublishingFeatures()
    {
        var ct = TestContext.Current.CancellationToken;
        var delivered = new ConcurrentQueue<Activity>();
        using var listener = ObserveConsumerDeliveries(delivered);
        await using var host = NewHost(_ =>
            new MetadataLookupResult.Found(new MovieMetadata("Enriched Title", synopsis: "A persisted plot.")));
        var movie = host.AddPendingMovie(124);
        await host.Topology.EnsureDeclaredAsync(ct);
        await probe.DrainAsync(RabbitMqTopology.RequestedQueue, ct);
        await probe.DrainAsync(RabbitMqTopology.RetryQueue, ct);

        await host.StartAsync(ct);
        await host.Publisher.EnqueueAsync(new EnrichmentRequested(movie, 1), ct);
        await WaitForDeliveryAsync(delivered, movie, ct);
        (await probe.PollGetMatchingAsync(
            RabbitMqTopology.FeaturesRequestedQueue,
            candidate => ReadFeatures(candidate).MovieId.Value == movie.Value,
            ct)).ShouldNotBeNull();

        await host.Publisher.EnqueueAsync(new EnrichmentRequested(movie, 2), ct);
        var deliveries = await WaitForDeliveriesAsync(delivered, movie, 2, ct);
        await host.StopAsync(CancellationToken.None);

        var skipped = deliveries.MaxBy(activity => activity.StartTimeUtc).ShouldNotBeNull();
        skipped.GetTagItem(TelemetryConstants.EnrichmentOutcome).ShouldBe(SkippedOutcomeValue);
        host.Provider.Calls.ShouldBe(1);
        host.Repository.Find(movie).ShouldNotBeNull().Status.ShouldBe(EnrichmentStatus.Enriched);
        (await ReadyMessageCountAsync(RabbitMqTopology.FeaturesRequestedQueue, ct)).ShouldBe(0U);
        (await ReadyMessageCountAsync(RabbitMqTopology.RequestedQueue, ct)).ShouldBe(0U);
    }

    [Fact]
    public async Task Consumer_AnAmbiguousFeaturesConfirm_DeadLettersTheEnrichmentWithoutAssumingBrokerAcceptance()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = NewHost(
            _ => new MetadataLookupResult.Found(new MovieMetadata("Enriched Title", synopsis: "A persisted plot.")),
            featuresPublish: async (inner, message, token) =>
            {
                await inner.EnqueueAsync(message, token);
                throw new PublishException(0, isReturn: false, "The publisher confirm was lost.");
            });
        var movie = host.AddPendingMovie(125);

        await host.StartAsync(ct);
        await host.Publisher.EnqueueAsync(new EnrichmentRequested(movie, 1), ct);
        var dead = await probe.PollGetMatchingAsync(
            RabbitMqTopology.DeadLetterQueue,
            candidate => Read(candidate).MovieId.Value == movie.Value,
            ct);
        await host.StopAsync(CancellationToken.None);

        dead.ShouldNotBeNull();
        host.Repository.Find(movie).ShouldNotBeNull().Status.ShouldBe(EnrichmentStatus.Enriched);
        (await ReadyMessageCountAsync(RabbitMqTopology.RequestedQueue, ct)).ShouldBe(0U);
        (await ReadyMessageCountAsync(RabbitMqTopology.RetryQueue, ct)).ShouldBe(0U);
    }

    [Fact]
    public async Task Consumer_StopDuringLookup_RequeuesTheMessageAndClearsLiveness()
    {
        var ct = TestContext.Current.CancellationToken;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var liveness = new RecordingLiveness();
        await using var host = NewHost(
            _ => new MetadataLookupResult.Found(new MovieMetadata("Enriched")),
            beforeLookup: async (_, token) =>
            {
                entered.TrySetResult();
                await Task.Delay(Timeout.Infinite, token);
            },
            liveness: liveness);
        var movie = host.AddPendingMovie(317);
        await host.Topology.EnsureDeclaredAsync(ct);
        await probe.DrainAsync(RabbitMqTopology.RequestedQueue, ct);
        await host.Publisher.EnqueueAsync(new EnrichmentRequested(movie, 1), ct);

        await host.StartAsync(ct);
        await entered.Task.WaitAsync(ct);
        liveness.Listening.ShouldBeGreaterThan(0);

        await host.StopAsync(CancellationToken.None);

        liveness.Stopped.ShouldBeGreaterThan(0);
        (await probe.PollGetMatchingAsync(
            RabbitMqTopology.RequestedQueue,
            candidate => Read(candidate).MovieId.Value == 317,
            ct)).ShouldNotBeNull();
        host.Repository.Find(movie).ShouldNotBeNull().Status.ShouldBe(EnrichmentStatus.Pending);
    }

    [Fact]
    public async Task Consumer_LivenessDeleteFailure_StillRemovesTheBrokerConsumer()
    {
        var ct = TestContext.Current.CancellationToken;
        var liveness = new ThrowingLiveness { ThrowOnStop = true };
        await using var host = NewHost(
            _ => new MetadataLookupResult.Found(new MovieMetadata("Enriched")),
            liveness: liveness);

        await host.StartAsync(ct);
        await WaitForListeningAsync(liveness, ct);
        (await probe.DeclarePassiveAsync(RabbitMqTopology.RequestedQueue, ct)).ConsumerCount.ShouldBeGreaterThan(0U);

        await host.StopAsync(CancellationToken.None);

        liveness.Stopped.ShouldBe(1);
        await WaitForConsumerCountAsync(0U, ct);
        host.ExecuteTask.ShouldNotBeNull().IsCompleted.ShouldBeTrue();
    }

    [Fact]
    public async Task Consumer_LivenessWriteFailure_StopsWithoutReconnecting()
    {
        var ct = TestContext.Current.CancellationToken;
        var liveness = new ThrowingLiveness { ThrowOnListen = true };
        await using var host = NewHost(
            _ => new MetadataLookupResult.Found(new MovieMetadata("Enriched")),
            liveness: liveness);

        await host.StartAsync(ct);
        await WaitForListeningAsync(liveness, ct);
        await WaitForExecuteTaskAsync(host, ct);

        await Task.Delay(TimeSpan.FromMilliseconds(200), ct);
        liveness.Listening.ShouldBe(1);
        await WaitForConsumerCountAsync(0U, ct);
        await host.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Consumer_ShutdownToken_BoundsTheDrainWhileAHandlerIgnoresCancellation()
    {
        var ct = TestContext.Current.CancellationToken;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var logs = new RecordingLogger<EnrichmentConsumer>();
        await using var host = NewHost(
            _ => new MetadataLookupResult.Found(new MovieMetadata("Enriched")),
            beforeLookup: (_, _) =>
            {
                entered.TrySetResult();
                return hold.Task;
            },
            logger: logs);
        var movie = host.AddPendingMovie(318);
        await host.Topology.EnsureDeclaredAsync(ct);
        await probe.DrainAsync(RabbitMqTopology.RequestedQueue, ct);
        await host.Publisher.EnqueueAsync(new EnrichmentRequested(movie, 1), ct);

        await host.StartAsync(ct);
        await entered.Task.WaitAsync(ct);
        using var shutdown = new CancellationTokenSource();
        Task? stopping = null;
        try
        {
            stopping = host.StopAsync(shutdown.Token);
            await Task.Delay(TimeSpan.FromMilliseconds(200), ct);
            await shutdown.CancelAsync();
            await WaitForLogAsync(logs, "could not be paused during shutdown", ct);
            hold.Task.IsCompleted.ShouldBeFalse();
        }
        finally
        {
            hold.TrySetResult();
            if (stopping is not null)
            {
                await stopping.WaitAsync(TimeSpan.FromSeconds(10), ct);
            }
        }
    }

    [Fact]
    public async Task Consumer_CancellationRequeues_AndDoesNotMarkTheMovieFailed()
    {
        var ct = TestContext.Current.CancellationToken;
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var host = NewHost(_ =>
        {
            gate.TrySetResult();
            return new MetadataLookupResult.Failed(EnrichmentFailureCategory.Unknown);
        });
        var movie = host.AddPendingMovie(108);
        await host.Topology.EnsureDeclaredAsync(ct);
        await probe.DrainAsync(RabbitMqTopology.RequestedQueue, ct);
        await probe.DrainAsync(RabbitMqTopology.RetryQueue, ct);
        await host.Publisher.EnqueueAsync(new EnrichmentRequested(movie, 1), ct);

        await host.StartAsync(ct);
        await gate.Task.WaitAsync(ct);
        await host.StopAsync(CancellationToken.None);
        (await probe.PollGetMatchingAsync(
            RabbitMqTopology.RequestedQueue,
            candidate => Read(candidate).MovieId.Value == 108,
            ct)).ShouldNotBeNull();
        host.Repository.Find(movie).ShouldNotBeNull().Status.ShouldBe(EnrichmentStatus.Pending);
    }

    [Fact]
    public async Task Consumer_ADroppedConnection_ResumesConsumptionAfterReconnect()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = NewHost(_ => new MetadataLookupResult.Found(new MovieMetadata("Enriched")));
        var first = host.AddPendingMovie(201);
        await host.Topology.EnsureDeclaredAsync(ct);
        await probe.DrainAsync(RabbitMqTopology.RequestedQueue, ct);
        await host.Publisher.EnqueueAsync(new EnrichmentRequested(first, 1), ct);

        await host.StartAsync(ct);
        await host.WaitForStatusAsync(ct, first, EnrichmentStatus.Enriched);

        var connection = await host.Owner.GetAsync(ct);
        await connection.DisposeAsync();

        var second = host.AddPendingMovie(202);
        await host.Publisher.EnqueueAsync(new EnrichmentRequested(second, 1), ct);
        await host.WaitForStatusAsync(ct, second, EnrichmentStatus.Enriched);
        await host.StopAsync(CancellationToken.None);

        host.Repository.Find(second).ShouldNotBeNull().Status.ShouldBe(EnrichmentStatus.Enriched);
    }

    [Fact]
    public async Task Consumer_ABrokerUnreachableAtBoot_StartsAndStopsWithoutThrowing()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = NewHost(
            _ => new MetadataLookupResult.Found(new MovieMetadata("Enriched")),
            rabbitOptions: fixture.Options with { Port = ClosedPort() });

        await host.StartAsync(ct);
        await host.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Consumer_TheConsumerActivity_SharesTheProducerTraceId()
    {
        var ct = TestContext.Current.CancellationToken;
        var observed = new ConcurrentQueue<Activity>();
        using var listener = new ActivityListener();
        listener.ShouldListenTo = ListensToProducerAndClientPublisher;
        SampleActivity<ActivityContext> sample = (ref _) => ActivitySamplingResult.AllData;
        listener.Sample = sample;
        listener.ActivityStopped = activity => observed.Enqueue(activity);
        ActivitySource.AddActivityListener(listener);

        await using var host = NewHost(_ => new MetadataLookupResult.NotFound());
        var movie = host.AddPendingMovie(109);
        var traceId = ActivityTraceId.CreateRandom();
        var spanId = ActivitySpanId.CreateRandom();
        const string traceState = "lamu=initial";
        using (var ambient = new Activity("publish")
                   .SetIdFormat(ActivityIdFormat.W3C)
                   .SetParentId($"00-{traceId}-{spanId}-01"))
        {
            ambient.TraceStateString = traceState;
            ambient.Start();
            await host.Publisher.EnqueueAsync(new EnrichmentRequested(movie, 1), ct);
        }

        var producer = observed.Single(activity => IsProducerActivity(activity, traceId));
        var clientPublish = observed.Single(activity => IsClientPublishActivity(activity, traceId));

        await host.StartAsync(ct);
        await host.WaitForStatusAsync(ct, movie, EnrichmentStatus.NotFound);
        var consumer = (await WaitForActivitiesAsync(
            observed,
            activity => IsConsumerActivity(activity, traceId),
            1,
            ct))[0];
        await host.StopAsync(CancellationToken.None);

        producer.TraceStateString.ShouldBe(traceState);
        consumer.Kind.ShouldBe(ActivityKind.Consumer);
        producer.TraceId.ShouldBe(traceId);
        clientPublish.TraceId.ShouldBe(traceId);
        consumer.TraceId.ShouldBe(traceId);
        clientPublish.ParentSpanId.ShouldBe(producer.SpanId);
        consumer.ParentSpanId.ShouldBe(clientPublish.SpanId);
        consumer.TraceStateString.ShouldBe(traceState);
        consumer.Links.ShouldBeEmpty();
        consumer.GetTagItem(TelemetryConstants.MessagingDeliveryCount).ShouldBe(0);
    }

    [Fact]
    public async Task Consumer_ABrokerRedelivery_KeepsTheProducerParentAndCarriesOneOriginalContextLink()
    {
        var ct = TestContext.Current.CancellationToken;
        Convert.ToInt32(RabbitMqTopology.RequestedArguments(DefaultMaxAttempts)["x-delivery-limit"])
            .ShouldBeGreaterThanOrEqualTo(2);

        var observed = new ConcurrentQueue<Activity>();
        using var listener = new ActivityListener();
        listener.ShouldListenTo = ListensToProducerAndClientPublisher;
        SampleActivity<ActivityContext> sample = (ref _) => ActivitySamplingResult.AllData;
        listener.Sample = sample;
        listener.ActivityStopped = activity => observed.Enqueue(activity);
        ActivitySource.AddActivityListener(listener);

        var calls = 0;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var host = NewHost(_ =>
        {
            if (Interlocked.Increment(ref calls) == 1)
            {
                entered.TrySetResult();
                release.Task.Wait(ct);
            }

            return new MetadataLookupResult.Found(new MovieMetadata("Enriched"));
        });
        await using var restarted = NewHost(_ => new MetadataLookupResult.Found(new MovieMetadata("Enriched")));
        var movie = host.AddPendingMovie(110);
        restarted.AddPendingMovie(110);
        await host.Topology.EnsureDeclaredAsync(ct);
        await probe.DrainAsync(RabbitMqTopology.RequestedQueue, ct);
        await probe.DrainAsync(RabbitMqTopology.RetryQueue, ct);

        var traceId = ActivityTraceId.CreateRandom();
        var spanId = ActivitySpanId.CreateRandom();
        const string traceState = "lamu=redelivery";
        using (var ambient = new Activity("publish")
                   .SetIdFormat(ActivityIdFormat.W3C)
                   .SetParentId($"00-{traceId}-{spanId}-01"))
        {
            ambient.TraceStateString = traceState;
            ambient.Start();
            await host.Publisher.EnqueueAsync(new EnrichmentRequested(movie, 1), ct);
        }

        var producer = observed.Single(activity => IsProducerActivity(activity, traceId));
        var clientPublish = observed.Single(activity => IsClientPublishActivity(activity, traceId));

        await host.StartAsync(ct);
        await entered.Task.WaitAsync(ct);
        // A stop waits for the handler in flight, so only a stop whose deadline has already
        // passed abandons it, closes the channel and lets the broker hand the message back.
        using var expired = new CancellationTokenSource();
        await expired.CancelAsync();
        var stopped = host.StopAsync(expired.Token);
        try
        {
            (await probe.PollMessageCountAsync(RabbitMqTopology.RequestedQueue, ct)).ShouldBe(1U);

            await restarted.StartAsync(ct);
            var deliveries = await WaitForActivitiesAsync(
                observed,
                activity => IsConsumerActivity(activity, traceId),
                1,
                ct);
            var redelivered = deliveries.MaxBy(activity => activity.StartTimeUtc).ShouldNotBeNull();

            redelivered.Kind.ShouldBe(ActivityKind.Consumer);
            producer.TraceId.ShouldBe(traceId);
            clientPublish.TraceId.ShouldBe(traceId);
            redelivered.TraceId.ShouldBe(traceId);
            clientPublish.ParentSpanId.ShouldBe(producer.SpanId);
            redelivered.ParentSpanId.ShouldBe(clientPublish.SpanId);
            redelivered.TraceStateString.ShouldBe(traceState);
            var link = redelivered.Links.ShouldHaveSingleItem();
            link.Context.TraceId.ShouldBe(traceId);
            link.Context.SpanId.ShouldBe(clientPublish.SpanId);
            link.Context.TraceState.ShouldBe(traceState);
            redelivered.GetTagItem(TelemetryConstants.MessagingDeliveryCount).ShouldBe(1);

            producer.TraceStateString.ShouldBe(traceState);
            restarted.Repository.Find(movie).ShouldNotBeNull().Status.ShouldBe(EnrichmentStatus.Enriched);
        }
        finally
        {
            release.TrySetResult();
        }

        await stopped;
        await restarted.StopAsync(CancellationToken.None);
        (await probe.DeclarePassiveAsync(RabbitMqTopology.RequestedQueue, ct)).MessageCount.ShouldBe(0U);
    }

    [Fact]
    public async Task Consumer_TwoMessages_ResolveDistinctScopedHandlersAndDisposeThemAsynchronouslyPerInvocation()
    {
        var ct = TestContext.Current.CancellationToken;
        var log = new DispatchScopeLog();
        await using var host = NewHost(
            _ => new MetadataLookupResult.Found(new MovieMetadata("Enriched")),
            scopeLog: log);
        var first = host.AddPendingMovie(111);
        var second = host.AddPendingMovie(112);
        await host.Topology.EnsureDeclaredAsync(ct);
        await probe.DrainAsync(RabbitMqTopology.RequestedQueue, ct);
        await probe.DrainAsync(RabbitMqTopology.RetryQueue, ct);
        await host.Publisher.EnqueueAsync(new EnrichmentRequested(first, 1), ct);
        await host.Publisher.EnqueueAsync(new EnrichmentRequested(second, 1), ct);

        await host.StartAsync(ct);
        var deadline = TimeProvider.System.GetUtcNow() + TimeSpan.FromSeconds(30);
        while (TimeProvider.System.GetUtcNow() < deadline
               && log.Events.Count(dispatch => dispatch.Kind == DispatchScopeLog.Disposed) < 2)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(50), ct);
        }

        await host.StopAsync(CancellationToken.None);

        string.Join("; ", CollectScopeViolations(host, log)).ShouldBe(string.Empty);
    }

    private static ActivityListener ObserveConsumerDeliveries(ConcurrentQueue<Activity> observed)
    {
        var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == TelemetryConstants.ActivitySourceName,
            ActivityStopped = observed.Enqueue,
        };
        SampleActivity<ActivityContext> sample = (ref _) => ActivitySamplingResult.AllData;
        listener.Sample = sample;
        ActivitySource.AddActivityListener(listener);
        return listener;
    }

    private static Task<IReadOnlyList<Activity>> WaitForDeliveryAsync(
        ConcurrentQueue<Activity> observed,
        MovieId movie,
        CancellationToken ct) =>
        WaitForDeliveriesAsync(observed, movie, 1, ct);

    private static Task<IReadOnlyList<Activity>> WaitForDeliveriesAsync(
        ConcurrentQueue<Activity> observed,
        MovieId movie,
        int count,
        CancellationToken ct) =>
        WaitForActivitiesAsync(
            observed,
            activity => activity.OperationName == TelemetryConstants.EnrichmentProcess
                        && Equals(activity.GetTagItem(TelemetryConstants.MovieId), movie.Value),
            count,
            ct);

    private async Task<uint> ReadyMessageCountAsync(string queue, CancellationToken ct) =>
        (await probe.DeclarePassiveAsync(queue, ct)).MessageCount;

    private async Task ShouldHaveEmptyQueuesAsync(CancellationToken ct)
    {
        (await ReadyMessageCountAsync(RabbitMqTopology.RequestedQueue, ct)).ShouldBe(0U);
        (await ReadyMessageCountAsync(RabbitMqTopology.RetryQueue, ct)).ShouldBe(0U);
        (await ReadyMessageCountAsync(RabbitMqTopology.DeadLetterQueue, ct)).ShouldBe(0U);
    }

    private async Task ShouldHaveEmptyFeaturesQueuesAsync(CancellationToken ct)
    {
        (await ReadyMessageCountAsync(RabbitMqTopology.FeaturesRequestedQueue, ct)).ShouldBe(0U);
        (await ReadyMessageCountAsync(RabbitMqTopology.FeaturesRetryQueue, ct)).ShouldBe(0U);
        (await ReadyMessageCountAsync(RabbitMqTopology.FeaturesDeadLetterQueue, ct)).ShouldBe(0U);
    }

    private static async Task WaitUntilListeningAsync(RecordingLiveness liveness, CancellationToken ct)
    {
        var deadline = TimeProvider.System.GetUtcNow() + TimeSpan.FromSeconds(30);
        while (!liveness.IsListening && TimeProvider.System.GetUtcNow() < deadline)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(50), ct);
        }

        liveness.IsListening.ShouldBeTrue();
    }

    private static async Task HoldTheGate(
        TaskCompletionSource entered,
        TaskCompletionSource release,
        CancellationToken ct)
    {
        entered.TrySetResult();
        await release.Task.WaitAsync(ct);
    }

    private static string? Header(BasicGetResult message, string name) =>
        TraceContextCarrier.TryReadHeader(message.BasicProperties.Headers, name, out var value) ? value : null;

    private static object? RawHeader(BasicGetResult message, string name) =>
        message.BasicProperties.Headers is { } headers && headers.TryGetValue(name, out var value)
            ? value
            : null;

    private static int ClosedPort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private static EnrichmentRequested Read(BasicGetResult message) =>
        JsonSerializer.Deserialize<EnrichmentRequested>(
            Encoding.UTF8.GetString(message.Body.Span),
            new JsonSerializerOptions(JsonSerializerDefaults.Web)).ShouldNotBeNull();

    private static ThumbnailRequested ReadThumbnail(ConsumedMessage message) =>
        JsonSerializer.Deserialize<ThumbnailRequested>(
            Encoding.UTF8.GetString(message.Body),
            new JsonSerializerOptions(JsonSerializerDefaults.Web)).ShouldNotBeNull();

    private static string? ThumbnailTraceParent(ConsumedMessage message) =>
        TraceContextCarrier.TryReadHeader(
            message.Headers,
            TraceContextCarrier.TraceParentHeader,
            out var value)
            ? value
            : null;

    private static FeaturesRequested ReadFeatures(BasicGetResult message) =>
        JsonSerializer.Deserialize<FeaturesRequested>(
            Encoding.UTF8.GetString(message.Body.Span),
            new JsonSerializerOptions(JsonSerializerDefaults.Web)).ShouldNotBeNull();

    private static bool ListensToProducerAndClientPublisher(ActivitySource source) =>
        source.Name == TelemetryConstants.ActivitySourceName
        || source.Name == TelemetryConstants.RabbitMqPublisherActivitySourceName;

    private static bool IsClientPublishActivity(Activity activity, ActivityTraceId traceId) =>
        activity.Source.Name == TelemetryConstants.RabbitMqPublisherActivitySourceName
        && activity.TraceId == traceId;

    private static bool IsProducerActivity(Activity activity, ActivityTraceId traceId) =>
        activity.Source.Name == TelemetryConstants.ActivitySourceName
        && activity.OperationName == TelemetryConstants.EnrichmentEnqueue
        && activity.TraceId == traceId;

    private static bool IsConsumerActivity(Activity activity, ActivityTraceId traceId) =>
        activity.Source.Name == TelemetryConstants.ActivitySourceName
        && activity.OperationName == TelemetryConstants.EnrichmentProcess
        && activity.TraceId == traceId;

    private static async Task<IReadOnlyList<Activity>> WaitForActivitiesAsync(
        ConcurrentQueue<Activity> observed,
        Func<Activity, bool> match,
        int count,
        CancellationToken cancellationToken)
    {
        var deadline = TimeProvider.System.GetUtcNow() + TimeSpan.FromSeconds(30);
        IReadOnlyList<Activity> found = [];
        while (TimeProvider.System.GetUtcNow() < deadline)
        {
            found = [.. observed.Where(match)];
            if (found.Count >= count)
            {
                return found;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(50), cancellationToken);
        }

        found.Count.ShouldBeGreaterThanOrEqualTo(count);
        return found;
    }

    private static IReadOnlyList<string> CollectScopeViolations(ConsumerHost host, DispatchScopeLog log)
    {
        var violations = new List<string>();
        var events = log.Events.ToList();
        var dispatched = events.Count(dispatch => dispatch.Kind == DispatchScopeLog.Invoked);
        if (dispatched != 2)
        {
            violations.Add($"expected 2 dispatches but recorded {dispatched}");
        }

        var handlers = events
            .Where(dispatch => dispatch.Kind == DispatchScopeLog.Invoked)
            .Select(dispatch => dispatch.Handler)
            .Distinct()
            .ToList();
        if (handlers.Count != 2)
        {
            violations.Add($"dispatches resolved {handlers.Count} distinct scoped handler instances instead of 2");
        }

        if (log.Resolutions.Any(resolution => ReferenceEquals(resolution, host.Services)))
        {
            violations.Add("the scoped handler was resolved from the root provider");
        }

        for (var index = 0; index < handlers.Count; index++)
        {
            var handler = handlers[index];
            var returned = events.FindIndex(dispatch =>
                dispatch.Kind == DispatchScopeLog.Returned && ReferenceEquals(dispatch.Handler, handler));
            var disposed = events.FindIndex(dispatch =>
                dispatch.Kind == DispatchScopeLog.Disposed && ReferenceEquals(dispatch.Handler, handler));
            if (disposed < 0)
            {
                violations.Add($"handler {index + 1} was never disposed asynchronously");
            }
            else if (returned >= 0 && disposed < returned)
            {
                violations.Add($"handler {index + 1} was disposed before its invocation returned");
            }
        }

        return violations;
    }

    private ConsumerHost NewHost(
        Func<MetadataLookup, MetadataLookupResult> script,
        int maxAttempts = DefaultMaxAttempts,
        ushort prefetch = 1,
        RabbitMqOptions? rabbitOptions = null,
        DispatchScopeLog? scopeLog = null,
        Func<MetadataLookup, CancellationToken, Task>? beforeLookup = null,
        IWorkerLiveness? liveness = null,
        ILogger<EnrichmentConsumer>? logger = null,
        Func<RabbitMqEnrichmentQueuePublisher, FeaturesRequested, CancellationToken, Task>? featuresPublish = null,
        ThumbnailOptions? thumbnailOptions = null,
        int enrichmentConcurrency = 1,
        LeaseAwareMovieRepository? repositoryOverride = null)
    {
        var clock = new AdjustableTimeProvider(new DateTimeOffset(2026, 9, 30, 12, 0, 0, TimeSpan.Zero));
        var provider = new ScriptedMetadataProvider(script);
        IMetadataProvider metadata = beforeLookup is null
            ? provider
            : new PausingMetadataProvider(provider, beforeLookup);
        var repository = repositoryOverride ?? new LeaseAwareMovieRepository(clock, ClaimLease);
        var options = (rabbitOptions ?? fixture.Options) with
        {
            Prefetch = prefetch,
            EnrichmentConcurrency = enrichmentConcurrency,
        };
        var owner = new RabbitMqConnectionOwner(Options.Create(options));
        var enrichment = Options.Create(new EnrichmentOptions { MaxAttempts = maxAttempts, ClaimLease = ClaimLease });
        var topology = new RabbitMqTopology(owner, Options.Create(options), enrichment);
        var publisher = new RabbitMqEnrichmentQueuePublisher(topology, owner);
        var thumbnailPublisher = new RabbitMqThumbnailQueuePublisher(topology, owner);
        var services = new ServiceCollection();
        services.AddSingleton(options);
        services.AddSingleton(enrichment.Value);
        services.AddSingleton<TimeProvider>(clock);
        services.AddSingleton(enrichment);
        services.AddSingleton(metadata);
        services.AddSingleton<IMovieRepository>(repository);
        services.AddLogging();
        services.AddSingleton<RabbitMqConnectionOwner>(_ => owner);
        services.AddSingleton(topology);
        services.AddSingleton(publisher);
        services.AddSingleton<IEnrichmentQueue>(publisher);
        if (featuresPublish is { } publishFeatures)
        {
            services.AddSingleton<IEnrichmentQueue>(new ScriptedFeaturesQueue(publisher, publishFeatures));
        }

        services.AddScoped<ProcessEnrichmentCommandHandler>();
        services.AddScoped<ProcessEnrichmentCommandValidator>();
        services.AddScoped<IValidator<ProcessEnrichmentCommand>>(p =>
            p.GetRequiredService<ProcessEnrichmentCommandValidator>());
        services.AddHandler<ProcessEnrichmentCommandHandler, ProcessEnrichmentCommand, ProcessEnrichmentOutcome>();
        if (scopeLog is { } observed)
        {
            services.AddScoped<ICommandHandler<ProcessEnrichmentCommand, ProcessEnrichmentOutcome>>(scopeProvider =>
            {
                observed.RecordResolution(scopeProvider);
                return new ScopeProbeHandler(
                    observed,
                    scopeProvider.GetRequiredService<ProcessEnrichmentCommandHandler>());
            });
        }

        var built = services.BuildServiceProvider();
        var consumer = new EnrichmentConsumer(
            owner,
            topology,
            publisher,
            built.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(options),
            Options.Create(thumbnailOptions ?? new ThumbnailOptions()),
            thumbnailPublisher,
            logger ?? NullLogger<EnrichmentConsumer>.Instance,
            liveness ?? NoOpLiveness.Instance,
            clock);
        return new ConsumerHost(owner, topology, publisher, repository, provider, clock, consumer, built);
    }

    private sealed class ConsumerHost(
        RabbitMqConnectionOwner owner,
        RabbitMqTopology topology,
        RabbitMqEnrichmentQueuePublisher publisher,
        LeaseAwareMovieRepository repository,
        ScriptedMetadataProvider provider,
        AdjustableTimeProvider time,
        EnrichmentConsumer consumer,
        ServiceProvider services) : IAsyncDisposable
    {
        public RabbitMqConnectionOwner Owner => owner;

        public RabbitMqTopology Topology { get; } = topology;

        public RabbitMqEnrichmentQueuePublisher Publisher { get; } = publisher;

        public LeaseAwareMovieRepository Repository { get; } = repository;

        public ScriptedMetadataProvider Provider { get; } = provider;

        public AdjustableTimeProvider Time { get; } = time;

        public IServiceProvider Services => services;

        public Task? ExecuteTask => consumer.ExecuteTask;

        public Task StartAsync(CancellationToken cancellationToken) => consumer.StartAsync(cancellationToken);

        public Task StopAsync(CancellationToken cancellationToken) => consumer.StopAsync(cancellationToken);

        public MovieId AddPendingMovie(int id)
        {
            var movieId = new MovieId(id);
            Repository.Add(
                Movie.Create(movieId, $"Movie {id}", new LibraryPath("library/movies/a"), new MediaFormat("mkv")));
            return movieId;
        }

        public async Task WaitForProviderCallsAsync(CancellationToken cancellationToken, int expected)
        {
            var clock = TimeProvider.System;
            var deadline = clock.GetUtcNow() + TimeSpan.FromSeconds(30);
            while (Provider.Calls < expected && clock.GetUtcNow() < deadline)
            {
                Time.Advance(ClaimLease + TimeSpan.FromMilliseconds(250));
                await Task.Delay(TimeSpan.FromMilliseconds(50), cancellationToken);
            }

            Provider.Calls.ShouldBeGreaterThanOrEqualTo(expected);
        }

        public async Task WaitForStatusAsync(CancellationToken cancellationToken, MovieId id, EnrichmentStatus status)
        {
            var clock = TimeProvider.System;
            var deadline = clock.GetUtcNow() + TimeSpan.FromSeconds(30);
            while (clock.GetUtcNow() < deadline)
            {
                if (Repository.Find(id)?.Status == status)
                {
                    return;
                }

                await Task.Delay(TimeSpan.FromMilliseconds(50), cancellationToken);
            }

            Repository.Find(id).ShouldNotBeNull().Status.ShouldBe(status);
        }

        public Task CloseRetryQueueAsync(CancellationToken cancellationToken) =>
            CloseQueueAsync(RabbitMqTopology.RetryQueue, cancellationToken);

        public Task DeleteThumbnailQueueAsync(CancellationToken cancellationToken) =>
            CloseQueueAsync(RabbitMqTopology.ThumbnailQueue, cancellationToken);

        public Task CloseFeaturesRequestedQueueAsync(CancellationToken cancellationToken) =>
            CloseQueueAsync(RabbitMqTopology.FeaturesRequestedQueue, cancellationToken);

        private async Task CloseQueueAsync(string queue, CancellationToken cancellationToken)
        {
            var connection = await owner.GetAsync(cancellationToken);
            await using var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);
            await channel.QueueDeleteAsync(queue, cancellationToken: cancellationToken);
        }

        public ValueTask DisposeAsync()
        {
            services.Dispose();
            return owner.DisposeAsync();
        }
    }

    private sealed class ScriptedFeaturesQueue(
        RabbitMqEnrichmentQueuePublisher inner,
        Func<RabbitMqEnrichmentQueuePublisher, FeaturesRequested, CancellationToken, Task> features)
        : IEnrichmentQueue
    {
        public Task EnqueueAsync(EnrichmentRequested message, CancellationToken ct) =>
            inner.EnqueueAsync(message, ct);

        public Task EnqueueAsync(FeaturesRequested message, CancellationToken ct) =>
            features(inner, message, ct);
    }

    private sealed class RecordingLiveness : IWorkerLiveness
    {
        public int Listening { get; private set; }

        public int Stopped { get; private set; }

        public bool IsListening { get; private set; }

        public void MarkListening()
        {
            Listening++;
            IsListening = true;
        }

        public void MarkStopped()
        {
            Stopped++;
            IsListening = false;
        }
    }

    private sealed class RecordingLogger<T> : ILogger<T>
    {
        private readonly ConcurrentQueue<string> messages = new();

        public IReadOnlyCollection<string> Messages => messages;

        public IDisposable BeginScope<TState>(TState state)
            where TState : notnull =>
            NullLogger<T>.Instance.BeginScope(state);

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            _ = logLevel;
            _ = eventId;
            messages.Enqueue(formatter(state, exception));
        }
    }

    private sealed class ThrowingLiveness : IWorkerLiveness
    {
        public int Listening { get; private set; }

        public int Stopped { get; private set; }

        public bool IsListening { get; private set; }

        public bool ThrowOnListen { get; init; }

        public bool ThrowOnStop { get; init; }

        public void MarkListening()
        {
            Listening++;
            if (ThrowOnListen)
            {
                throw new IOException("liveness write failed");
            }

            IsListening = true;
        }

        public void MarkStopped()
        {
            Stopped++;
            IsListening = false;
            if (ThrowOnStop)
            {
                throw new IOException("liveness delete failed");
            }
        }
    }

    private static async Task WaitForListeningAsync(ThrowingLiveness liveness, CancellationToken ct)
    {
        var deadline = TimeProvider.System.GetUtcNow() + TimeSpan.FromSeconds(30);
        while (liveness.Listening < 1 && TimeProvider.System.GetUtcNow() < deadline)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(50), ct);
        }

        liveness.Listening.ShouldBeGreaterThan(0);
    }

    private async Task WaitForConsumerCountAsync(uint expected, CancellationToken ct)
    {
        var deadline = TimeProvider.System.GetUtcNow() + TimeSpan.FromSeconds(30);
        uint count = uint.MaxValue;
        while (TimeProvider.System.GetUtcNow() < deadline)
        {
            count = (await probe.DeclarePassiveAsync(RabbitMqTopology.RequestedQueue, ct)).ConsumerCount;
            if (count == expected)
            {
                return;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(50), ct);
        }

        count.ShouldBe(expected);
    }

    private static async Task WaitForLogAsync(RecordingLogger<EnrichmentConsumer> logs, string text, CancellationToken ct)
    {
        var deadline = TimeProvider.System.GetUtcNow() + TimeSpan.FromSeconds(5);
        while (TimeProvider.System.GetUtcNow() < deadline)
        {
            if (logs.Messages.Any(message => message.Contains(text, StringComparison.Ordinal)))
            {
                return;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(50), ct);
        }

        logs.Messages.ShouldContain(message => message.Contains(text, StringComparison.Ordinal));
    }

    private static async Task WaitForExecuteTaskAsync(ConsumerHost host, CancellationToken ct)
    {
        var execute = host.ExecuteTask.ShouldNotBeNull();
        var deadline = TimeProvider.System.GetUtcNow() + TimeSpan.FromSeconds(5);
        while (!execute.IsCompleted && TimeProvider.System.GetUtcNow() < deadline)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(50), ct);
        }

        execute.IsCompleted.ShouldBeTrue();
    }

    private sealed class NoOpLiveness : IWorkerLiveness
    {
        public static readonly NoOpLiveness Instance = new();

        public bool IsListening => false;

        public void MarkListening()
        {
            // tests that do not observe liveness still construct a consumer
        }

        public void MarkStopped()
        {
            // tests that do not observe liveness still construct a consumer
        }
    }

    private sealed class PausingMetadataProvider(
        ScriptedMetadataProvider inner,
        Func<MetadataLookup, CancellationToken, Task> pause) : IMetadataProvider
    {
        public async Task<MetadataLookupResult> FindAsync(MetadataLookup lookup, CancellationToken ct)
        {
            await pause(lookup, ct);
            return await inner.FindAsync(lookup, ct);
        }
    }

    private sealed class DispatchScopeLog
    {
        public const string Invoked = "invoked";
        public const string Returned = "returned";
        public const string Disposed = "disposed";

        private readonly ConcurrentQueue<DispatchEvent> dispatches = new();
        private readonly ConcurrentQueue<IServiceProvider> resolutions = new();

        public IReadOnlyList<DispatchEvent> Events => [.. dispatches];

        public IReadOnlyList<IServiceProvider> Resolutions => [.. resolutions];

        public void Record(
            string kind,
            ICommandHandler<ProcessEnrichmentCommand, ProcessEnrichmentOutcome> handler) =>
            dispatches.Enqueue(new DispatchEvent(kind, handler));

        public void RecordResolution(IServiceProvider provider) => resolutions.Enqueue(provider);
    }

    private readonly record struct DispatchEvent(
        string Kind,
        ICommandHandler<ProcessEnrichmentCommand, ProcessEnrichmentOutcome> Handler);

    private sealed class ScopeProbeHandler(
        DispatchScopeLog log,
        ProcessEnrichmentCommandHandler inner)
        : ICommandHandler<ProcessEnrichmentCommand, ProcessEnrichmentOutcome>, IAsyncDisposable
    {
        public async Task<ProcessEnrichmentOutcome> HandleAsync(
            ProcessEnrichmentCommand command,
            CancellationToken cancellationToken)
        {
            log.Record(DispatchScopeLog.Invoked, this);
            var outcome = await inner.HandleAsync(command, cancellationToken);
            log.Record(DispatchScopeLog.Returned, this);
            return outcome;
        }

        public ValueTask DisposeAsync()
        {
            log.Record(DispatchScopeLog.Disposed, this);
            return ValueTask.CompletedTask;
        }
    }

    private sealed class AdjustableTimeProvider(DateTimeOffset now) : TimeProvider
    {
        private readonly Lock sync = new();
        private DateTimeOffset utcNow = now;

        public override DateTimeOffset GetUtcNow()
        {
            lock (sync)
            {
                return utcNow;
            }
        }

        public void Advance(TimeSpan amount)
        {
            lock (sync)
            {
                utcNow += amount;
            }
        }
    }
}





