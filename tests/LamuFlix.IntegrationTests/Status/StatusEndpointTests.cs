using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Api.Status;
using LamuFlix.Core.Options;
using LamuFlix.UnitTests;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Http;
using Shouldly;
using Xunit;

namespace LamuFlix.IntegrationTests.Status;

public sealed class StatusEndpointTests
{
    private const string Sentinel = "SENTINEL-DO-NOT-EMIT";

    [Fact]
    public async Task GetStatus_MakesNoHttpClientRequests()
    {
        // arrange
        var counter = new RequestCounter();
        await using var host = new ApiHostFactory().WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton<IHttpMessageHandlerBuilderFilter>(new CountingHandlerFilter(counter))));
        using var client = host.CreateClient();

        // act
        var response = await client.GetAsync("/api/status", TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        body.ShouldContain("\"checks\"");
        counter.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task StatusEndpoints_NeverEmitConfiguredSecretValues()
    {
        // arrange
        await using var host = Host(
        [
            new("Omdb:ApiKey", Sentinel),
            new("Tmdb:ApiKey", Sentinel),
            new("Tmdb:Enabled", "false"),
            new($"{SubtitleProviderOptions.SectionName}:ApiKey", Sentinel),
            new("Thumbnails:Enabled", "false"),
        ],
        services =>
        {
            services.RemoveAll<IEmbeddingGenerator<string, Embedding<float>>>();
            services.AddSingleton<IEmbeddingGenerator<string, Embedding<float>>>(new FakeEmbeddingGenerator());
        });
        using var client = host.CreateClient();

        // act
        var cheap = await client.GetAsync("/api/status", TestContext.Current.CancellationToken);
        var cheapBody = await cheap.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var live = await client.PostAsync("/api/status/live", null, TestContext.Current.CancellationToken);
        var liveBody = await live.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // assert
        cheap.StatusCode.ShouldBe(HttpStatusCode.OK);
        live.StatusCode.ShouldBe(HttpStatusCode.OK);
        cheapBody.ShouldNotContain(Sentinel);
        liveBody.ShouldNotContain(Sentinel);
    }

    [Fact]
    public async Task StatusEndpoints_Return200ForMixedStatesWithQ2Metadata()
    {
        // arrange
        await using var host = new ApiHostFactory()
            .WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IStatusCheck>();
                foreach (var state in new[] { StatusState.Ok, StatusState.Warning, StatusState.Failing, StatusState.Off })
                {
                    services.AddSingleton<IStatusCheck>(new FixedStatusCheck(state.Name, StatusKind.Cheap, state));
                    services.AddSingleton<IStatusCheck>(new FixedStatusCheck($"live-{state.Name}", StatusKind.Live, state));
                }
            }));
        using var client = host.CreateClient();

        // act
        var cheap = await client.GetAsync("/api/status", TestContext.Current.CancellationToken);
        var live = await client.PostAsync("/api/status/live", null, TestContext.Current.CancellationToken);
        using var cheapPayload = JsonDocument.Parse(await cheap.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        using var livePayload = JsonDocument.Parse(await live.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        // assert
        cheap.StatusCode.ShouldBe(HttpStatusCode.OK);
        live.StatusCode.ShouldBe(HttpStatusCode.OK);
        States(cheapPayload).ShouldBe(["ok", "warning", "failing", "off"]);
        States(livePayload).ShouldBe(["ok", "warning", "failing", "off"]);
        foreach (var payload in new[] { cheapPayload, livePayload })
        {
            var root = payload.RootElement;
            root.GetProperty("commit").GetString().ShouldNotBeNullOrWhiteSpace();
            root.GetProperty("keySet").GetString().ShouldBe("test");
            root.TryGetProperty("version", out _).ShouldBeTrue();
        }
    }

    [Fact]
    public async Task StatusEndpoints_ExposeTwelveOrderedCheapChecksAndSingleLiveTmdb()
    {
        // arrange
        await using var host = Host(
            [],
            services =>
            {
                services.RemoveAll<IEmbeddingGenerator<string, Embedding<float>>>();
                services.AddSingleton<IEmbeddingGenerator<string, Embedding<float>>>(new FakeEmbeddingGenerator());
            });
        using var client = host.CreateClient();

        // act
        var cheap = await client.GetAsync("/api/status", TestContext.Current.CancellationToken);
        using var cheapPayload = JsonDocument.Parse(await cheap.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var live = await client.PostAsync("/api/status/live", null, TestContext.Current.CancellationToken);
        using var livePayload = JsonDocument.Parse(await live.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        // assert
        cheap.StatusCode.ShouldBe(HttpStatusCode.OK);
        live.StatusCode.ShouldBe(HttpStatusCode.OK);
        Names(cheapPayload).ShouldBe(
        [
            "library folder",
            "postgres",
            "rabbitmq",
            "outbox-relay",
            "enrichment-consumer",
            "features-consumer",
            "omdb",
            "tmdb",
            "ollama",
            "subtitles",
            "ffmpeg",
            "LocalPlay",
        ]);
        Kinds(cheapPayload).ShouldAllBe(kind => kind == "cheap");
        Names(livePayload).Where(name => name == "tmdb").ShouldHaveSingleItem();
    }

    private static WebApplicationFactory<Program> Host(
        IEnumerable<KeyValuePair<string, string?>> settings,
        Action<IServiceCollection>? configure = null)
    {
        var factory = new ApiHostFactory(false, additionalSettings: settings);
        return configure is null
            ? factory
            : factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(configure));
    }

    private static IEnumerable<string?> Names(JsonDocument payload) =>
        payload.RootElement.GetProperty("checks").EnumerateArray()
            .Select(check => check.GetProperty("name").GetString());

    private static IEnumerable<string?> Kinds(JsonDocument payload) =>
        payload.RootElement.GetProperty("checks").EnumerateArray()
            .Select(check => check.GetProperty("kind").GetString());

    private static IEnumerable<string?> States(JsonDocument payload) =>
        payload.RootElement.GetProperty("checks").EnumerateArray()
            .Select(check => check.GetProperty("state").GetString());

    private sealed class RequestCounter
    {
        private int calls;

        public int Calls => Volatile.Read(ref calls);

        public void Record() => Interlocked.Increment(ref calls);
    }

    private sealed class CountingHandlerFilter(RequestCounter counter) : IHttpMessageHandlerBuilderFilter
    {
        public Action<HttpMessageHandlerBuilder> Configure(Action<HttpMessageHandlerBuilder> next) =>
            builder =>
            {
                next(builder);
                builder.AdditionalHandlers.Add(new CountingHandler(counter));
            };
    }

    private sealed class CountingHandler(RequestCounter counter) : DelegatingHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            counter.Record();
            return base.SendAsync(request, cancellationToken);
        }
    }

    private sealed class FixedStatusCheck(string name, StatusKind kind, StatusState state) : IStatusCheck
    {
        public int Order => 1;

        public string Name => name;

        public StatusKind Kind => kind;

        public string Fix => "fixed fix";

        public Task<StatusCheck> RunAsync(CancellationToken ct) =>
            Task.FromResult(new StatusCheck(Name, Kind, state, "fixed summary", Fix));
    }
}
