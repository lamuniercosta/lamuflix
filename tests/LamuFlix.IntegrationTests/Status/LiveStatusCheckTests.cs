using System;
using System.Collections.Generic;
using System.IO.Abstractions;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Api;
using LamuFlix.Api.Status;
using LamuFlix.Core.Options;
using LamuFlix.Core.Pipeline;
using LamuFlix.Core.Ports;
using LamuFlix.Infrastructure.Thumbnails;
using LamuFlix.UnitTests;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using NSubstitute;
using Shouldly;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;
using Xunit;

namespace LamuFlix.IntegrationTests.Status;

public sealed class LiveStatusCheckTests
{
    private const string Sentinel = "SENTINEL-DO-NOT-EMIT";

    [Fact]
    public async Task LiveChecks_UseWireMockForTmdbAndNeverCallMeteredProviderPaths()
    {
        // arrange
        using var server = LoopbackWireMock.Start();
        server.Given(Request.Create().WithPath("/configuration").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody("{}"));
        var options = Options.Create(new TmdbOptions
        {
            Enabled = true,
            ApiKey = "tmdb-status-key",
            BaseUrl = server.Urls[0],
        });
        var runner = Runner(new FakeTimeProvider(), LiveChecks(options, new StubHttpClientFactory(() => new HttpClient())));

        // act
        var response = await runner.RunLiveAsync(CancellationToken.None);

        // assert
        response.Checks.Count.ShouldBe(8);
        response.Checks.ShouldAllBe(check => check.Kind == StatusKind.Live);
        response.Checks.Single(check => check.Name == "tmdb").State.ShouldBe(StatusState.Ok);
        var paths = server.LogEntries.Select(entry => entry.RequestMessage?.Path).ToArray();
        paths.ShouldBe(["/configuration"]);
        paths.ShouldNotContain(path => path != null && path.Contains("search", StringComparison.OrdinalIgnoreCase));
        paths.ShouldNotContain(path => path != null && path.Contains("download", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task RunLiveAsync_WhenAProbeHangs_ReportsTimeoutForThatCheckOnly()
    {
        // arrange
        var hanging = new ThrowingHandler(async (_, ct) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, ct);
            return new HttpResponseMessage();
        });
        var tmdb = TmdbCheck(new StubHttpClientFactory(() => new HttpClient(hanging)), "http://localhost:9999/");
        var healthy = new FakeLiveCheck("healthy", _ => Task.FromResult(Result("healthy", StatusState.Ok)));
        var runner = Runner(new ImmediateTimerTimeProvider(), tmdb, healthy);

        // act
        var response = await runner.RunLiveAsync(CancellationToken.None);

        // assert
        var timedOut = response.Checks.Single(check => check.Name == "tmdb");
        timedOut.State.ShouldBe(StatusState.Failing);
        timedOut.Summary.ShouldBe("The check timed out after 5 seconds.");
        response.Checks.Single(check => check.Name == "healthy").State.ShouldBe(StatusState.Ok);
    }

    [Fact]
    public async Task RunLiveAsync_ConcurrentCalls_ShareOneRun()
    {
        // arrange
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var check = new CountingLiveCheck(release.Task);
        var runner = Runner(new FakeTimeProvider(), check);

        // act
        var first = runner.RunLiveAsync(CancellationToken.None);
        var second = runner.RunLiveAsync(CancellationToken.None);
        await Task.Delay(50, TestContext.Current.CancellationToken);
        check.Calls.ShouldBe(1);
        release.SetResult();
        var results = await Task.WhenAll(first, second);

        // assert
        check.Calls.ShouldBe(1);
        results[0].ShouldBeSameAs(results[1]);
        results[1].CheckedAt.ShouldBe(new DateTimeOffset(2026, 12, 1, 10, 30, 0, TimeSpan.Zero));
    }

    [Fact]
    public async Task RunLiveAsync_WhenAProbeThrows_EchoesNeitherExceptionNorSecret()
    {
        // arrange
        var throwing = new ThrowingHandler(
            (_, _) => throw new HttpRequestException($"{Sentinel} https://secret.invalid/?key={Sentinel}"));
        var tmdb = TmdbCheck(new StubHttpClientFactory(() => new HttpClient(throwing)), "http://localhost:9999/");
        var runner = Runner(new FakeTimeProvider(), tmdb);

        // act
        var response = await runner.RunLiveAsync(CancellationToken.None);

        // assert
        response.Checks.ShouldHaveSingleItem().State.ShouldBe(StatusState.Failing);
        var options = new JsonSerializerOptions();
        HttpJsonConfiguration.Apply(options);
        JsonSerializer.Serialize(response, options).ShouldNotContain(Sentinel);
    }

    [Fact]
    public async Task RunLiveAsync_ProbeExceptionsAndHealthDescriptions_NeverLeakSentinels()
    {
        // arrange
        var secret = $"key={Sentinel} https://secret.invalid/?key={Sentinel}";
        var throwing = new ThrowingHandler((_, _) => throw new HttpRequestException(secret));
        var generator = Substitute.For<IEmbeddingGenerator<string, Embedding<float>>>();
        generator.GenerateAsync(
                Arg.Any<IEnumerable<string>>(),
                Arg.Any<EmbeddingGenerationOptions?>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromException<GeneratedEmbeddings<Embedding<float>>>(new InvalidOperationException(secret)));
        var health = Substitute.For<HealthCheckService>();
        health.CheckHealthAsync(Arg.Any<Func<HealthCheckRegistration, bool>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(HealthyReport()));
        var runner = Runner(
            new FakeTimeProvider(),
            TmdbCheck(new StubHttpClientFactory(() => new HttpClient(throwing)), "http://localhost:9999/"),
            new OllamaLiveStatusCheck(generator, Options.Create(new OllamaOptions())),
            new PostgresLiveStatusCheck(health));

        // act
        var response = await runner.RunLiveAsync(CancellationToken.None);

        // assert
        response.Checks.Where(check => check.Name is "tmdb" or "ollama")
            .ShouldAllBe(check => check.State == StatusState.Failing);
        var options = new JsonSerializerOptions();
        HttpJsonConfiguration.Apply(options);
        JsonSerializer.Serialize(response, options).ShouldNotContain(Sentinel);
    }

    private static StatusCheck Result(string name, StatusState state) =>
        new(name, StatusKind.Live, state, "fixed summary", "fixed fix");

    private static TmdbLiveStatusCheck TmdbCheck(IHttpClientFactory factory, string baseUrl) =>
        new(
            factory,
            Options.Create(new TmdbOptions
            {
                Enabled = true,
                ApiKey = "tmdb-status-key",
                BaseUrl = baseUrl,
            }));

    private static IStatusCheck[] LiveChecks(IOptions<TmdbOptions> tmdb, IHttpClientFactory httpClientFactory)
    {
        var repository = Substitute.For<IMovieRepository>();
        repository.GetEnrichmentResultSummaryAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(EnrichmentResultSummary.Empty));
        var health = Substitute.For<HealthCheckService>();
        health.CheckHealthAsync(Arg.Any<Func<HealthCheckRegistration, bool>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(HealthyReport()));
        var fileSystem = Substitute.For<IFileSystem>();
        fileSystem.File.Exists(Arg.Any<string>()).Returns(true);
        var runner = Substitute.For<IProcessRunner>();
        runner.RunAsync(
                Arg.Any<string>(),
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<TimeSpan>(),
                Arg.Any<CancellationToken>(),
                Arg.Any<string?>())
            .Returns(Task.FromResult(new ProcessResult(true, 0, "ffmpeg version 8.0", string.Empty, null)));
        return
        [
            new MetadataStatusCheck(
                "omdb",
                7,
                true,
                new ServiceCollection().AddScoped(_ => repository).BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
                "fix",
                StatusKind.Live),
            new TmdbLiveStatusCheck(httpClientFactory, tmdb),
            new OllamaLiveStatusCheck(new FakeEmbeddingGenerator(), Options.Create(new OllamaOptions())),
            new PostgresLiveStatusCheck(health),
            new RabbitMqLiveStatusCheck(health),
            new SubtitleStatusCheck(
                Options.Create(new SubtitleProviderOptions()),
                new SubtitleStatusRecorder(TimeProvider.System),
                StatusKind.Live),
            new FfmpegLiveStatusCheck(
                Options.Create(new ThumbnailOptions { Enabled = true, FfmpegPath = "/bin/ffmpeg" }),
                fileSystem,
                runner),
            new LocalPlayStatusCheck(
                Options.Create(new FeatureOptions()),
                StatusKind.Live),
        ];
    }

    private static HealthReport HealthyReport() =>
        new(
            new Dictionary<string, HealthReportEntry>
            {
                ["postgres"] = new(HealthStatus.Healthy, Sentinel, TimeSpan.Zero, null, null),
                ["rabbitmq"] = new(HealthStatus.Healthy, Sentinel, TimeSpan.Zero, null, null),
            },
            TimeSpan.Zero);

    private static StatusRunner Runner(TimeProvider timeProvider, params IStatusCheck[] checks) =>
        new(checks, timeProvider, new StatusResponseMetadata("v1", "abc123", "test"));

    private sealed class StubHttpClientFactory(Func<HttpClient> create) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => create();
    }

    private sealed class ThrowingHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            send(request, ct);
    }

    private sealed class FakeLiveCheck(string name, Func<CancellationToken, Task<StatusCheck>> run) : IStatusCheck
    {
        public int Order => 2;

        public string Name => name;

        public StatusKind Kind => StatusKind.Live;

        public string Fix => "fix";

        public Task<StatusCheck> RunAsync(CancellationToken ct) => run(ct);
    }

    private sealed class CountingLiveCheck(Task release) : IStatusCheck
    {
        public int Calls { get; private set; }

        public int Order => 1;

        public string Name => "counted";

        public StatusKind Kind => StatusKind.Live;

        public string Fix => "fix";

        public async Task<StatusCheck> RunAsync(CancellationToken ct)
        {
            Calls++;
            await release.WaitAsync(ct);
            return Result(Name, StatusState.Ok);
        }
    }

    private sealed class FakeTimeProvider : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 12, 1, 10, 30, 0, TimeSpan.Zero);
    }

    private sealed class ImmediateTimerTimeProvider : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 12, 1, 10, 30, 0, TimeSpan.Zero);

        public override ITimer CreateTimer(
            TimerCallback callback,
            object? state,
            TimeSpan dueTime,
            TimeSpan period)
        {
            callback(state);
            return new NoopTimer();
        }

        private sealed class NoopTimer : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => true;

            public void Dispose()
            {
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }
}
