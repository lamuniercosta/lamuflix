using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Options;
using LamuFlix.Core.Ports;
using LamuFlix.Infrastructure.Adapters;
using LamuFlix.ServiceDefaults;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Shouldly;
using Xunit;

namespace LamuFlix.IntegrationTests;

public sealed class OutboundHttpClientGuardBehaviorTests
{
    private const string ClientName = "GuardedBehaviorClient";
    private const string SubtitleName = "ISubtitleProvider";
    private const string GuardedHost = "guarded.invalid";
    private const string RedirectHost = "redirect.invalid";
    private const string SecretValue = "topsecret-header-value";
    private const string SecretQuery = "token=topsecret-query-value";
    private static readonly IPAddress PublicAddress = IPAddress.Parse("8.8.8.8");
    private static readonly IPAddress MetadataAddress = IPAddress.Parse("169.254.169.254");
    private static readonly IPAddress PrivateAddress = IPAddress.Parse("10.1.2.3");

    public static TheoryData<string, bool, bool, bool> AddressCases => new()
    {
        { "169.254.0.0", false, false, false },
        { "169.253.255.255", false, false, true },
        { "169.254.255.255", false, false, false },
        { "fe80::", false, false, false },
        { "febf::ffff", false, false, false },
        { "fec0::", false, false, true },
        { "100.100.100.200", false, false, false },
        { "100.100.100.199", false, false, true },
        { "100.100.100.201", false, false, true },
        { "fd00:ec2::254", false, false, false },
        { "fd00:ec2::253", false, false, true },
        { "fd00:ec2::255", false, false, true },
        { "0.0.0.0", false, false, false },
        { "0.255.255.255", false, false, false },
        { "1.0.0.0", false, false, true },
        { "::", false, false, false },
        { "::1", false, false, true },
        { "::2", false, false, true },
        { "224.0.0.0", false, false, false },
        { "239.255.255.255", false, false, false },
        { "223.255.255.255", false, false, true },
        { "240.0.0.0", false, false, true },
        { "ff00::", false, false, false },
        { "ffff::ffff", false, false, false },
        { "feff::", false, false, true },
        { "255.255.255.255", false, false, false },
        { "255.255.255.254", false, false, true },
        { "::1", true, false, false },
        { "127.0.0.0", true, false, false },
        { "127.255.255.255", true, false, false },
        { "126.255.255.255", true, false, true },
        { "128.0.0.0", true, false, true },
        { "10.0.0.0", true, false, false },
        { "10.255.255.255", true, false, false },
        { "9.255.255.255", true, false, true },
        { "11.0.0.0", true, false, true },
        { "172.16.0.0", true, false, false },
        { "172.31.255.255", true, false, false },
        { "172.15.255.255", true, false, true },
        { "172.32.0.0", true, false, true },
        { "192.168.0.0", true, false, false },
        { "192.168.255.255", true, false, false },
        { "192.167.255.255", true, false, true },
        { "192.169.0.0", true, false, true },
        { "100.64.0.0", true, false, false },
        { "100.127.255.255", true, false, false },
        { "100.63.255.255", true, false, true },
        { "100.128.0.0", true, false, true },
        { "fc00::", true, false, false },
        { "fdff::ffff", true, false, false },
        { "fbff::", true, false, true },
        { "fe00::", true, false, true },
        { "198.18.0.0", true, false, false },
        { "198.19.255.255", true, false, false },
        { "198.17.255.255", true, false, true },
        { "198.20.0.0", true, false, true },
        { "::ffff:169.254.169.254", false, false, false },
        { "::ffff:100.100.100.200", false, false, false },
        { "::ffff:10.1.2.3", true, false, false },
        { "::ffff:10.1.2.3", true, true, true },
        { "::ffff:8.8.8.8", true, false, true },
    };

    [Theory]
    [MemberData(nameof(AddressCases))]
    public void Policy_IndependentBoundaryExamples_ClassifyAsExpected(
        string address,
        bool applyStricterSet,
        bool relaxStricterSet,
        bool expected)
    {
        // act
        var allowed = OutboundConnectAddressPolicy.IsAllowed(
            IPAddress.Parse(address),
            applyStricterSet,
            relaxStricterSet);

        // assert
        allowed.ShouldBe(expected);
    }

    [Fact]
    public async Task GuardedClient_MandatoryDeniedResolution_RefusesBeforeConnectAndLogsRedactedReason()
    {
        // arrange
        var logs = new MetadataProviderProbe.RecordingLoggerFactory();
        var guard = new OutboundHttpGuardOptions { ResolveAddresses = (_, _) => Task.FromResult<IPAddress[]?>([MetadataAddress]) };
        var dialed = new ConcurrentBag<IPEndPoint>();
        guard.Connect = (endpoint, _) => Record(dialed, endpoint);
        await using var provider = BuildSimpleServices(guard, logs);
        using var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient(ClientName);

        // act
        var failure = await Should.ThrowAsync<Exception>(() => Send(client, $"http://{GuardedHost}/latest/meta-data?{SecretQuery}"));

        // assert
        failure.ToString().ShouldContain("Outbound connection refused by address policy.");
        dialed.ShouldBeEmpty();
        var guardEntries = logs.Entries
            .Where(entry => entry.CategoryName.EndsWith("OutboundHttpGuard", StringComparison.Ordinal))
            .ToArray();
        guardEntries.ShouldContain(entry => entry.Message.Contains("AddressDenied", StringComparison.Ordinal));
        guardEntries.ShouldAllBe(entry =>
            !entry.Message.Contains(SecretQuery, StringComparison.Ordinal)
            && !entry.Message.Contains(SecretValue, StringComparison.Ordinal)
            && !entry.Message.Contains(GuardedHost, StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(DiscoveredClientNames))]
    public async Task EveryDiscoveredClient_MandatoryDeniedResolution_RefusesBeforeConnect(string clientName)
    {
        // arrange
        var logs = new MetadataProviderProbe.RecordingLoggerFactory();
        var guard = new OutboundHttpGuardOptions { ResolveAddresses = (_, _) => Task.FromResult<IPAddress[]?>([MetadataAddress]) };
        var dialed = new ConcurrentBag<IPEndPoint>();
        guard.Connect = (endpoint, _) => Record(dialed, endpoint);
        await using var provider = BuildProviderServices(guard, logs);
        using var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient(clientName);

        // act
        var failure = await Should.ThrowAsync<Exception>(() => Send(client, $"http://{GuardedHost}/latest/meta-data"));

        // assert
        failure.ToString().ShouldContain("Outbound connection refused by address policy.");
        dialed.ShouldBeEmpty();
    }

    public static TheoryData<string> DiscoveredClientNames()
    {
        var guard = new OutboundHttpGuardOptions();
        using var provider = BuildProviderServices(guard, new MetadataProviderProbe.RecordingLoggerFactory());
        var data = new TheoryData<string>();
        foreach (var name in DiscoverNames(provider))
        {
            data.Add(name);
        }

        return data;
    }

    private static string[] DiscoverNames(IServiceProvider provider) =>
        [.. provider.GetServices<IConfigureOptions<HttpClientFactoryOptions>>()
            .Select(configuration => configuration.GetType().GetProperty("Name")?.GetValue(configuration) as string)
            .OfType<string>()
            .Where(name => name.Length > 0)
            .Distinct(StringComparer.Ordinal)];

    [Fact]
    public async Task SubtitleClient_PrivateResolution_RefusesBeforeConnect()
    {
        // arrange
        var guard = new OutboundHttpGuardOptions { ResolveAddresses = (_, _) => Task.FromResult<IPAddress[]?>([PrivateAddress]) };
        var dialed = new ConcurrentBag<IPEndPoint>();
        guard.Connect = (endpoint, _) => Record(dialed, endpoint);
        await using var provider = BuildProviderServices(guard, new MetadataProviderProbe.RecordingLoggerFactory());
        using var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient(SubtitleName);

        // act
        var failure = await Should.ThrowAsync<Exception>(() => Send(client, $"http://{GuardedHost}/api/v1/download"));

        // assert
        failure.ToString().ShouldContain("Outbound connection refused by address policy.");
        dialed.ShouldBeEmpty();
    }

    [Fact]
    public async Task SubtitleClient_AllowedPublicResolution_DialsTheValidatedExactEndpointOnce()
    {
        // arrange
        var resolutions = 0;
        var guard = new OutboundHttpGuardOptions
        {
            ResolveAddresses = (_, _) =>
            {
                Interlocked.Increment(ref resolutions);
                return Task.FromResult<IPAddress[]?>([PublicAddress]);
            },
        };
        var dialed = new ConcurrentBag<IPEndPoint>();
        guard.Connect = (endpoint, _) => Record(dialed, endpoint);
        await using var provider = BuildProviderServices(guard, new MetadataProviderProbe.RecordingLoggerFactory());
        using var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient(SubtitleName);

        // act
        using var response = await Send(client, $"http://{GuardedHost}/api/v1/subtitles");

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        resolutions.ShouldBe(1);
        dialed.ShouldBe([new IPEndPoint(PublicAddress, 80)], ignoreOrder: true);
    }

    [Theory]
    [InlineData("OmdbMetadataProvider")]
    [InlineData("TmdbMetadataProvider")]
    public async Task ConfiguredProvider_LoopbackResolution_RemainsReachable(string clientName)
    {
        // arrange
        var guard = new OutboundHttpGuardOptions
        {
            ResolveAddresses = (_, _) => Task.FromResult<IPAddress[]?>([IPAddress.Loopback]),
        };
        var dialed = new ConcurrentBag<IPEndPoint>();
        guard.Connect = (endpoint, _) => Record(dialed, endpoint);
        await using var provider = BuildProviderServices(guard, new MetadataProviderProbe.RecordingLoggerFactory());
        using var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient(clientName);

        // act
        using var response = await Send(client, $"http://{GuardedHost}/");

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        dialed.ShouldContain(new IPEndPoint(IPAddress.Loopback, 80));
    }

    [Fact]
    public async Task OllamaClient_PrivateResolution_RemainsReachable()
    {
        // arrange
        var guard = new OutboundHttpGuardOptions
        {
            ResolveAddresses = (_, _) => Task.FromResult<IPAddress[]?>([PrivateAddress]),
        };
        var dialed = new ConcurrentBag<IPEndPoint>();
        guard.Connect = (endpoint, _) => Record(dialed, endpoint);
        await using var provider = BuildProviderServices(guard, new MetadataProviderProbe.RecordingLoggerFactory());
        var name = DiscoverNames(provider)
            .Single(candidate => candidate.Contains("IEmbeddingGenerator", StringComparison.Ordinal));
        using var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient(name);

        // act
        using var response = await Send(client, $"http://{GuardedHost}/");

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        dialed.ShouldContain(new IPEndPoint(PrivateAddress, 80));
    }

    [Fact]
    public async Task TestFlag_RelaxesOnlyTheStricterSet()
    {
        // arrange
        var guard = new OutboundHttpGuardOptions
        {
            RelaxSubtitlePrivateAddressDenials = true,
            ResolveAddresses = (_, _) => Task.FromResult<IPAddress[]?>([PrivateAddress, MetadataAddress]),
        };
        var dialed = new ConcurrentBag<IPEndPoint>();
        guard.Connect = (endpoint, _) => Record(dialed, endpoint);
        await using var provider = BuildProviderServices(guard, new MetadataProviderProbe.RecordingLoggerFactory());
        using var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient(SubtitleName);

        // act
        using var response = await Send(client, $"http://{GuardedHost}/api/v1/subtitles");

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        dialed.ShouldBe([new IPEndPoint(PrivateAddress, 80)], ignoreOrder: true);
        dialed.ShouldNotContain(new IPEndPoint(MetadataAddress, 80));
        OutboundConnectAddressPolicy.IsAllowed(MetadataAddress, true, true).ShouldBeFalse();
    }

    [Fact]
    public async Task GuardedClient_MappedAndMixedCandidates_DialsOnlyValidatedAllowedEndpoints()
    {
        // arrange
        var mappedDenied = IPAddress.Parse("::ffff:169.254.169.254");
        var mappedAllowed = IPAddress.Parse("::ffff:8.8.4.4");
        var guard = new OutboundHttpGuardOptions
        {
            ResolveAddresses = (_, _) => Task.FromResult<IPAddress[]?>(
                [mappedDenied, MetadataAddress, mappedAllowed, PublicAddress]),
        };
        var dialed = new ConcurrentBag<IPEndPoint>();
        guard.Connect = (endpoint, _) => Record(dialed, endpoint);
        await using var provider = BuildSimpleServices(guard, new MetadataProviderProbe.RecordingLoggerFactory());
        using var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient(ClientName);

        // act
        using var response = await Send(client, $"http://{GuardedHost}/mixed");

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        dialed.ShouldBe([new IPEndPoint(mappedAllowed, 80)], ignoreOrder: true);
        dialed.ShouldNotContain(new IPEndPoint(mappedDenied, 80));
        dialed.ShouldNotContain(new IPEndPoint(MetadataAddress, 80));
    }

    [Fact]
    public async Task GuardedClient_FirstAllowedDialFails_FallsBackWithinTheSameResolution()
    {
        // arrange
        var second = IPAddress.Parse("8.8.4.4");
        var resolutions = 0;
        var guard = new OutboundHttpGuardOptions
        {
            ResolveAddresses = (_, _) =>
            {
                Interlocked.Increment(ref resolutions);
                return Task.FromResult<IPAddress[]?>([PublicAddress, second]);
            },
        };
        var dialed = new ConcurrentBag<IPEndPoint>();
        guard.Connect = (endpoint, _) =>
        {
            dialed.Add(endpoint);
            return endpoint.Address.Equals(PublicAddress)
                ? ValueTask.FromException<Stream>(new IOException("first dial failed"))
                : new ValueTask<Stream>(OkResponse());
        };
        await using var provider = BuildSimpleServices(guard, new MetadataProviderProbe.RecordingLoggerFactory());
        using var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient(ClientName);

        // act
        using var response = await Send(client, $"http://{GuardedHost}/fallback");

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        resolutions.ShouldBe(1);
        dialed.ShouldBe(
            [new IPEndPoint(PublicAddress, 80), new IPEndPoint(second, 80)],
            ignoreOrder: true);
    }

    [Theory]
    [InlineData("exception")]
    [InlineData("empty")]
    [InlineData("null")]
    public async Task GuardedClient_FailClosedResolutions_RefuseWithoutDialing(string scenario)
    {
        // arrange
        var guard = new OutboundHttpGuardOptions
        {
            ResolveAddresses = (_, _) => scenario switch
            {
                "exception" => Task.FromException<IPAddress[]?>(new InvalidOperationException("dns failed")),
                "empty" => Task.FromResult<IPAddress[]?>([]),
                _ => Task.FromResult<IPAddress[]?>(null),
            },
        };
        var dialed = new ConcurrentBag<IPEndPoint>();
        guard.Connect = (endpoint, _) => Record(dialed, endpoint);
        await using var provider = BuildSimpleServices(guard, new MetadataProviderProbe.RecordingLoggerFactory());
        using var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient(ClientName);

        // act
        var failure = await Should.ThrowAsync<HttpRequestException>(
            () => Send(client, $"http://{GuardedHost}/fail-closed"));

        // assert
        failure.Message.ShouldNotContain(SecretQuery);
        dialed.ShouldBeEmpty();
    }

    [Fact]
    public async Task GuardedRedirectingClient_DeniedNextHop_RefusesTheFollowedConnection()
    {
        // arrange
        var resolvedHosts = new ConcurrentBag<string>();
        var guard = new OutboundHttpGuardOptions
        {
            ResolveAddresses = (host, _) =>
            {
                resolvedHosts.Add(host);
                return Task.FromResult<IPAddress[]?>(
                    [string.Equals(host, RedirectHost, StringComparison.Ordinal) ? MetadataAddress : PublicAddress]);
            },
        };
        var dialed = new ConcurrentBag<IPEndPoint>();
        guard.Connect = (endpoint, _) => Record(dialed, endpoint, RedirectResponse());
        await using var provider = BuildSimpleServices(guard, new MetadataProviderProbe.RecordingLoggerFactory());
        using var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient(ClientName);

        // act
        HttpResponseMessage? response = null;
        try
        {
            response = await Send(client, $"http://{GuardedHost}/redirect");
        }
        catch (HttpRequestException)
        {
        }

        // assert
        response?.Dispose();
        resolvedHosts.ShouldContain(RedirectHost);
        dialed.ShouldBe([new IPEndPoint(PublicAddress, 80)], ignoreOrder: true);
        dialed.ShouldNotContain(new IPEndPoint(MetadataAddress, 80));
    }

    [Fact]
    public void SubtitleClient_ExplicitFollowPath_UsesTheGuardedTypedClient()
    {
        // arrange
        var guard = new OutboundHttpGuardOptions();
        using var provider = BuildProviderServices(guard, new MetadataProviderProbe.RecordingLoggerFactory());
        using var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient(SubtitleName);

        // act
        var handlers = new HttpMessageHandlerInspector(client).Chain;

        // assert
        handlers.ShouldContain(handler => handler.GetType().Name.Contains("OutboundSubtitleRequestMarkerHandler", StringComparison.Ordinal));
        handlers.Last().ShouldBeOfType<SocketsHttpHandler>().ConnectCallback.ShouldNotBeNull();
    }

    [Fact]
    public void GuardedClient_UsesDirectHttp2OrLowerTransport()
    {
        // arrange
        var guard = new OutboundHttpGuardOptions();
        using var provider = BuildSimpleServices(guard, new MetadataProviderProbe.RecordingLoggerFactory());
        var factory = provider.GetRequiredService<IHttpClientFactory>();

        // act
        using var client = factory.CreateClient(ClientName);
        var handler = new HttpMessageHandlerInspector(client).Primary;

        // assert
        handler.ShouldBeOfType<SocketsHttpHandler>().UseProxy.ShouldBeFalse();
        client.DefaultRequestVersion.ShouldBe(HttpVersion.Version20);
        client.DefaultVersionPolicy.ShouldBe(HttpVersionPolicy.RequestVersionOrLower);
    }

    private static ServiceProvider BuildSimpleServices(
        OutboundHttpGuardOptions guard,
        MetadataProviderProbe.RecordingLoggerFactory logs)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<ILoggerFactory>(logs);
        services.AddSingleton(guard);
        services.AddOutboundHttpClientGuard();
        services.AddHttpClient(ClientName);
        return services.BuildServiceProvider();
    }

    private static ServiceProvider BuildProviderServices(
        OutboundHttpGuardOptions guard,
        MetadataProviderProbe.RecordingLoggerFactory logs)
    {
        var settings = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            [$"{LibraryOptions.SectionName}:{nameof(LibraryOptions.RootPath)}"] = "C:/library",
            [$"{OmdbOptions.SectionName}:{nameof(OmdbOptions.ApiKey)}"] = "sentinel",
            [$"{OmdbOptions.SectionName}:{nameof(OmdbOptions.BaseUrl)}"] = "https://omdb.invalid/",
            [$"{OmdbQuotaOptions.SectionName}:{nameof(OmdbQuotaOptions.DailyLimit)}"] = "1000",
            [$"{TmdbOptions.SectionName}:{nameof(TmdbOptions.Enabled)}"] = "true",
            [$"{TmdbOptions.SectionName}:{nameof(TmdbOptions.ApiKey)}"] = "sentinel",
            [$"{TmdbOptions.SectionName}:{nameof(TmdbOptions.BaseUrl)}"] = "https://tmdb.invalid/3/",
            [$"{OllamaOptions.SectionName}:{nameof(OllamaOptions.Endpoint)}"] = "http://ollama.invalid/",
            [$"{MetadataProviderResilienceOptions.SectionName}:{nameof(MetadataProviderResilienceOptions.MaxRetryAttempts)}"] = "1",
            [$"{MetadataProviderResilienceOptions.SectionName}:{nameof(MetadataProviderResilienceOptions.BaseDelay)}"] = "00:00:00",
            [$"{MetadataProviderResilienceOptions.SectionName}:{nameof(MetadataProviderResilienceOptions.AttemptTimeout)}"] = "00:00:00.500",
            [$"{MetadataProviderResilienceOptions.SectionName}:{nameof(MetadataProviderResilienceOptions.TotalTimeout)}"] = "00:00:03",
            [$"{MetadataProviderResilienceOptions.SectionName}:{nameof(MetadataProviderResilienceOptions.SamplingDuration)}"] = "00:00:01.500",
            [$"{OllamaResilienceOptions.SectionName}:{nameof(OllamaResilienceOptions.MaxRetryAttempts)}"] = "1",
            [$"{OllamaResilienceOptions.SectionName}:{nameof(OllamaResilienceOptions.BaseDelay)}"] = "00:00:00",
            [$"{OllamaResilienceOptions.SectionName}:{nameof(OllamaResilienceOptions.AttemptTimeout)}"] = "00:00:00.500",
            [$"{OllamaResilienceOptions.SectionName}:{nameof(OllamaResilienceOptions.TotalTimeout)}"] = "00:00:03",
            [$"{OllamaResilienceOptions.SectionName}:{nameof(OllamaResilienceOptions.SamplingDuration)}"] = "00:00:01.500",
            [$"{RabbitMqOptions.SectionName}:{nameof(RabbitMqOptions.HostName)}"] = "localhost",
            [$"{EnrichmentOptions.SectionName}:{nameof(EnrichmentOptions.ClaimLease)}"] = "00:05:00",
            [$"{EnrichmentOptions.SectionName}:{nameof(EnrichmentOptions.SweepInterval)}"] = "00:01:00",
            [$"{FeatureOptions.SectionName}:{nameof(FeatureOptions.LocalPlay)}"] = "false",
        };
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<ILoggerFactory>(logs);
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
        services.AddLamuFlixOptions();
        services.AddSingleton<IOmdbRequestGate>(MetadataProviderProbe.RecordingRequestGate.Admitting());
        services.AddSingleton(guard);
        services.AddMetadataProvider();
        services.AddOllamaEmbeddingGenerator();
        services.AddSubtitleProvider();
        return services.BuildServiceProvider();
    }

    private static ValueTask<Stream> Record(
        ConcurrentBag<IPEndPoint> dialed,
        IPEndPoint endpoint,
        Stream? response = null)
    {
        dialed.Add(endpoint);
        return new ValueTask<Stream>(response ?? OkResponse());
    }

    private static Stream OkResponse(string body = "OK") => Response("200 OK", "Content-Length: " + Encoding.ASCII.GetByteCount(body), body);

    private static Stream RedirectResponse() => Response(
        "302 Found",
        $"Location: http://{RedirectHost}/latest/meta-data/\r\nContent-Length: 0",
        string.Empty);

    private static Stream Response(string status, string headers, string body) =>
        new CannedResponseStream(string.Concat(
            $"HTTP/1.1 {status}\r\n{headers}\r\n",
            "Connection: close\r\n\r\n",
            body));

    private static Task<HttpResponseMessage> Send(HttpClient client, string url)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.TryAddWithoutValidation("X-Secret", SecretValue);
        return client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, TestContext.Current.CancellationToken);
    }

    private sealed class CannedResponseStream : Stream
    {
        private readonly MemoryStream response;

        internal CannedResponseStream(string responseText) =>
            response = new MemoryStream(Encoding.ASCII.GetBytes(responseText));

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => response.Length;
        public override long Position
        {
            get => response.Position;
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) =>
            response.Read(buffer, offset, count);

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            response.ReadAsync(buffer, cancellationToken);

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count)
        {
        }

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
            ValueTask.CompletedTask;
    }

    private sealed class HttpMessageHandlerInspector(HttpClient client)
    {
        internal HttpMessageHandler Primary => Chain.Last();

        internal IReadOnlyList<HttpMessageHandler> Chain { get; } = Build(client);

        private static IReadOnlyList<HttpMessageHandler> Build(HttpClient client)
        {
            for (var type = client.GetType(); type is not null; type = type.BaseType)
            {
                var field = type
                    .GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                    .FirstOrDefault(candidate => typeof(HttpMessageHandler).IsAssignableFrom(candidate.FieldType));
                if (field?.GetValue(client) is not HttpMessageHandler first)
                {
                    continue;
                }

                var chain = new List<HttpMessageHandler> { first };
                while (chain[^1] is DelegatingHandler delegating && delegating.InnerHandler is not null)
                {
                    chain.Add(delegating.InnerHandler);
                }

                return chain;
            }

            throw new InvalidOperationException("HttpClient handler not found.");
        }
    }
}
