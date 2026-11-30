using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Ports;
using LamuFlix.Infrastructure.Adapters;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace LamuFlix.IntegrationTests;

public sealed class TestEgressGuardTests
{
    private const string RealHost = "www.example.com";
    private const string RealUrl = "https://www.example.com/steal";
    private const string Token = "Bearer test-token";

    public static TheoryData<RedirectCase> RedirectCases => new()
    {
        new RedirectCase(
            Name: "relative Location",
            StartUrl: "http://127.0.0.1:5000/start",
            Method: "GET",
            Status: 302,
            Location: "/done",
            ExpectedTarget: "http://127.0.0.1:5000/done",
            ExpectedMethod: "GET",
            KeepAuthorization: true,
            ExpectedSends: 2),
        new RedirectCase(
            Name: "absolute Location",
            StartUrl: "http://127.0.0.1:5000/start",
            Method: "GET",
            Status: 301,
            Location: "http://127.0.0.1:5000/absolute",
            ExpectedTarget: "http://127.0.0.1:5000/absolute",
            ExpectedMethod: "GET",
            KeepAuthorization: true,
            ExpectedSends: 2),
        new RedirectCase(
            Name: "allowed hops",
            StartUrl: "http://127.0.0.1:5000/start",
            Method: "GET",
            Status: 302,
            Location: "/hop",
            ExpectedTarget: "http://127.0.0.1:5000/finish",
            ExpectedMethod: "GET",
            KeepAuthorization: true,
            ExpectedSends: 3,
            Mode: "chain"),
        new RedirectCase(
            Name: "301 POST becomes GET",
            StartUrl: "http://127.0.0.1:5000/start",
            Method: "POST",
            Status: 301,
            Location: "/after-301",
            ExpectedTarget: "http://127.0.0.1:5000/after-301",
            ExpectedMethod: "GET",
            KeepAuthorization: true,
            ExpectedSends: 2),
        new RedirectCase(
            Name: "302 POST becomes GET",
            StartUrl: "http://127.0.0.1:5000/start",
            Method: "POST",
            Status: 302,
            Location: "/after-302",
            ExpectedTarget: "http://127.0.0.1:5000/after-302",
            ExpectedMethod: "GET",
            KeepAuthorization: true,
            ExpectedSends: 2),
        new RedirectCase(
            Name: "303 POST becomes GET",
            StartUrl: "http://127.0.0.1:5000/start",
            Method: "POST",
            Status: 303,
            Location: "/after-303",
            ExpectedTarget: "http://127.0.0.1:5000/after-303",
            ExpectedMethod: "GET",
            KeepAuthorization: true,
            ExpectedSends: 2),
        new RedirectCase(
            Name: "307 preserves POST",
            StartUrl: "http://127.0.0.1:5000/start",
            Method: "POST",
            Status: 307,
            Location: "/after-307",
            ExpectedTarget: "http://127.0.0.1:5000/after-307",
            ExpectedMethod: "POST",
            KeepAuthorization: true,
            ExpectedSends: 2),
        new RedirectCase(
            Name: "308 preserves POST",
            StartUrl: "http://127.0.0.1:5000/start",
            Method: "POST",
            Status: 308,
            Location: "/after-308",
            ExpectedTarget: "http://127.0.0.1:5000/after-308",
            ExpectedMethod: "POST",
            KeepAuthorization: true,
            ExpectedSends: 2),
        new RedirectCase(
            Name: "same origin with explicit default port retains Authorization",
            StartUrl: "http://localhost/start",
            Method: "GET",
            Status: 302,
            Location: "http://localhost:80/same-origin",
            ExpectedTarget: "http://localhost:80/same-origin",
            ExpectedMethod: "GET",
            KeepAuthorization: true,
            ExpectedSends: 2),
        new RedirectCase(
            Name: "same host different effective port removes Authorization",
            StartUrl: "https://localhost/start",
            Method: "GET",
            Status: 302,
            Location: "https://localhost:8443/changed-port",
            ExpectedTarget: "https://localhost:8443/changed-port",
            ExpectedMethod: "GET",
            KeepAuthorization: false,
            ExpectedSends: 2),
        new RedirectCase(
            Name: "permitted HTTP to HTTPS removes Authorization",
            StartUrl: "http://127.0.0.1:5000/start",
            Method: "GET",
            Status: 302,
            Location: "https://127.0.0.1:5000/upgraded",
            ExpectedTarget: "https://127.0.0.1:5000/upgraded",
            ExpectedMethod: "GET",
            KeepAuthorization: false,
            ExpectedSends: 2),
        new RedirectCase(
            Name: "HTTPS downgrade is refused",
            StartUrl: "https://127.0.0.1:5000/start",
            Method: "GET",
            Status: 302,
            Location: "http://127.0.0.1:5000/downgrade",
            ExpectedTarget: string.Empty,
            ExpectedMethod: "GET",
            KeepAuthorization: false,
            ExpectedSends: 1,
            FailureFragment: "HTTPS downgrade"),
        new RedirectCase(
            Name: "hop limit fails",
            StartUrl: "http://127.0.0.1:5000/start",
            Method: "GET",
            Status: 302,
            Location: "/hop",
            ExpectedTarget: string.Empty,
            ExpectedMethod: "GET",
            KeepAuthorization: false,
            ExpectedSends: TestEgressGuardHandler.MaxRedirectHops + 1,
            FailureFragment: nameof(TestEgressGuardHandler.MaxRedirectHops),
            Mode: "always"),
        new RedirectCase(
            Name: "302 changed origin then 307 keeps downgraded method without auth",
            StartUrl: "http://127.0.0.1:5000/start",
            Method: "POST",
            Status: 302,
            Location: "http://127.0.0.1:5001/moved",
            ExpectedTarget: "http://127.0.0.1:5001/final",
            ExpectedMethod: "GET",
            KeepAuthorization: false,
            ExpectedSends: 3,
            Mode: "mixed-chain",
            SecondStatus: 307,
            SecondLocation: "/final"),
        new RedirectCase(
            Name: "redirect to real host sends nothing to that host",
            StartUrl: "http://127.0.0.1:5000/start",
            Method: "GET",
            Status: 302,
            Location: RealUrl,
            ExpectedTarget: string.Empty,
            ExpectedMethod: "GET",
            KeepAuthorization: false,
            ExpectedSends: 1,
            FailureFragment: RealHost),
    };

    public sealed record RedirectCase(
        string Name,
        string StartUrl,
        string Method,
        int Status,
        string Location,
        string ExpectedTarget,
        string ExpectedMethod,
        bool KeepAuthorization,
        int ExpectedSends,
        string? FailureFragment = null,
        string Mode = "once",
        int? SecondStatus = null,
        string? SecondLocation = null);

    [Theory]
    [InlineData("https://api.themoviedb.org/3/configuration")]
    [InlineData(RealUrl)]
    public async Task Guard_FailsBeforeSendingToANonLoopbackHost(string url)
    {
        // arrange
        var transport = new RecordingHandler();
        using var client = GuardedHttpClientFactory.Create(transport);
        var host = new Uri(url).Host;

        // act
        var failure = await Should.ThrowAsync<HttpRequestException>(
            () => client.GetAsync(url, TestContext.Current.CancellationToken));

        // assert
        failure.Message.ShouldBe(TestEgressGuardHandler.BlockedRequestMessagePrefix + host);
        transport.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("http://127.0.0.1:5000/ok")]
    [InlineData("http://localhost:5000/ok")]
    [InlineData("http://[::1]:5000/ok")]
    public async Task Guard_AllowsLoopbackLiterals(string url)
    {
        // arrange
        var transport = new RecordingHandler();
        using var client = GuardedHttpClientFactory.Create(transport);

        // act
        using var response = await client.GetAsync(url, TestContext.Current.CancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        transport.Requests.Count.ShouldBe(1);
    }

    [Theory]
    [MemberData(nameof(RedirectCases))]
    public async Task RedirectProofTable_AppliesTheBoundedRules(RedirectCase proof)
    {
        // arrange
        proof.Name.ShouldNotBeNullOrWhiteSpace();
        var transport = new RecordingHandler(proof);
        using var client = GuardedHttpClientFactory.Create(transport);
        using var request = new HttpRequestMessage(new HttpMethod(proof.Method), proof.StartUrl);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "test-token");
        if (proof.Method == HttpMethod.Post.Method)
        {
            request.Content = new StringContent("payload");
        }

        // act
        if (proof.FailureFragment is { } fragment)
        {
            var failure = await Should.ThrowAsync<HttpRequestException>(
                () => client.SendAsync(request, TestContext.Current.CancellationToken));

            // assert
            failure.Message.ShouldContain(fragment);
            transport.Requests.Count.ShouldBe(proof.ExpectedSends);
            transport.Requests.ShouldAllBe(entry => IsLoopback(entry.Uri));
        }
        else
        {
            using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

            // assert
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            transport.Requests.Count.ShouldBe(proof.ExpectedSends);
            var final = transport.Requests.Last();
            final.Uri.ShouldBe(new Uri(proof.ExpectedTarget));
            final.Method.ShouldBe(new HttpMethod(proof.ExpectedMethod));
            final.Authorization.ShouldBe(proof.KeepAuthorization ? Token : null);
            if (proof.ExpectedMethod == HttpMethod.Post.Method)
            {
                final.Body.ShouldBe("payload");
            }
            else
            {
                final.Body.ShouldBeNull();
            }
        }
    }

    [Fact]
    public async Task RegisteredFactoryClients_EnterTheGuard()
    {
        // arrange
        await using var host = new ApiHostFactory();
        var factory = host.Services.GetRequiredService<IHttpClientFactory>();

        // act
        await AssertGuardedClientAsync(factory, nameof(OmdbMetadataProvider), TestContext.Current.CancellationToken);
        await AssertGuardedClientAsync(factory, nameof(TmdbMetadataProvider), TestContext.Current.CancellationToken);
        await AssertGuardedClientAsync(factory, nameof(ISubtitleProvider), TestContext.Current.CancellationToken);
        var embeddingName = new[]
        {
            "IEmbeddingGenerator",
            "IEmbeddingGenerator<string, Embedding<float>>",
            nameof(OllamaSharpEmbeddingGenerator),
            typeof(IEmbeddingGenerator<string, Embedding<float>>).FullName ?? string.Empty,
        }.First(name => factory.CreateClient(name).BaseAddress is not null);
        await AssertGuardedClientAsync(factory, embeddingName, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task DirectClientHelper_WiresTheSameGuard()
    {
        // arrange
        var transport = new RecordingHandler();
        using var client = GuardedHttpClientFactory.Create(transport, followRedirects: false);

        // act
        var failure = await Should.ThrowAsync<HttpRequestException>(
            () => client.GetAsync(RealUrl, TestContext.Current.CancellationToken));

        // assert
        failure.Message.ShouldBe(TestEgressGuardHandler.BlockedRequestMessagePrefix + RealHost);
        transport.Requests.ShouldBeEmpty();
        HandlerChain(client).ShouldContain(handler => handler is TestEgressGuardHandler);
    }

    [Fact]
    public async Task Guard_CancelDuringContentCapture_ReleasesSend()
    {
        // arrange
        using var gate = new CancellationTokenSource();
        var transport = new RecordingHandler();
        using var client = GuardedHttpClientFactory.Create(transport);
        using var request = new HttpRequestMessage(HttpMethod.Post, "http://127.0.0.1:5000/upload");
        request.Content = new PendingContent();

        // act
        var send = client.SendAsync(request, gate.Token);
        await gate.CancelAsync();

        // assert
        await Should.ThrowAsync<OperationCanceledException>(() => send);
        transport.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("EfMetadataRequestGateTests.cs")]
    [InlineData("EfRecommendationCandidateSourceBudgetTests.cs")]
    [InlineData("MetadataProviderLookupTests.cs")]
    [InlineData("MetadataProviderTelemetryTests.cs")]
    [InlineData("SecondaryMetadataProviderTelemetryTests.cs")]
    [InlineData("OmdbQuotaDeferralCompositionTests.cs")]
    [InlineData("OpenSubtitlesSubtitleProviderTests.cs")]
    [InlineData("SubtitleSearchDownloadEndpointTests.cs")]
    [InlineData("OllamaEmbeddingCompositionTests.cs")]
    [InlineData("OllamaEmbeddingGeneratorTests.cs")]
    [InlineData("OpenSubtitlesEmulatorTests.cs")]
    [InlineData("ServiceDefaultsTelemetryTests.cs")]
    public void InventoriedDirectClientSite_UsesTheSharedGuardHelper(string fileName)
    {
        // arrange
        var path = Path.Combine(RepositoryRoot(), "tests", "LamuFlix.IntegrationTests", fileName);

        // act
        var source = File.ReadAllText(path);

        // assert
        source.ShouldContain("GuardedHttpClientFactory.Create(");
        source.ShouldNotContain("new HttpClient(");
    }

    [Fact]
    public void GuardTypes_StayInsideTheIntegrationTestProject()
    {
        // arrange
        var sourceRoot = Path.Combine(RepositoryRoot(), "src");

        // act
        var sources = Directory.GetFiles(sourceRoot, "*.cs", SearchOption.AllDirectories)
            .Select(File.ReadAllText)
            .ToArray();

        // assert
        sources.ShouldAllBe(source => !source.Contains("TestEgressGuardHandler", StringComparison.Ordinal));
        sources.ShouldAllBe(source => !source.Contains("GuardedHttpClientFactory", StringComparison.Ordinal));
    }

    private static async Task AssertGuardedClientAsync(
        IHttpClientFactory factory,
        string clientName,
        CancellationToken cancellationToken)
    {
        using var client = factory.CreateClient(clientName);
        HandlerChain(client).ShouldContain(handler => handler is TestEgressGuardHandler);
        var failure = await Should.ThrowAsync<HttpRequestException>(
            () => client.GetAsync(RealUrl, cancellationToken));
        failure.Message.ShouldBe(TestEgressGuardHandler.BlockedRequestMessagePrefix + RealHost);
    }

    private static IEnumerable<HttpMessageHandler> HandlerChain(HttpClient client)
    {
        var field = typeof(HttpMessageInvoker).GetField("_handler", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("The HttpClient handler field was not found.");
        var handler = (HttpMessageHandler?)field.GetValue(client);
        while (handler is not null)
        {
            yield return handler;
            handler = handler is DelegatingHandler delegating ? delegating.InnerHandler : null;
        }
    }

    private static bool IsLoopback(Uri uri)
    {
        var host = uri.Host.Trim('[', ']');
        return host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
            || (IPAddress.TryParse(host, out var address) && IPAddress.IsLoopback(address));
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "LamuFlix.sln")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Repository root was not found.");
    }

    private sealed class RecordingHandler(RedirectCase? proof = null) : HttpMessageHandler
    {
        public List<RecordedRequest> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var body = request.Content is null
                ? null
                : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add(new RecordedRequest(
                request.Method,
                request.RequestUri ?? throw new InvalidOperationException("The request URI was not set."),
                request.Headers.Authorization?.ToString(),
                body));

            if (proof is null)
            {
                return new HttpResponseMessage(HttpStatusCode.OK);
            }

            var shouldRedirect = proof.Mode switch
            {
                "always" => true,
                "chain" => Requests.Count < 3,
                "mixed-chain" => Requests.Count <= 2,
                _ => Requests.Count == 1,
            };
            return shouldRedirect
                ? Redirect(proof)
                : new HttpResponseMessage(HttpStatusCode.OK);
        }

        private HttpResponseMessage Redirect(RedirectCase redirect)
        {
            var location = redirect.Mode switch
            {
                "chain" when Requests.Count == 2 => "/finish",
                "mixed-chain" when Requests.Count == 2 => redirect.SecondLocation ?? "/final",
                _ => redirect.Location,
            };
            var status = redirect.Mode == "mixed-chain" && Requests.Count == 2
                ? redirect.SecondStatus ?? redirect.Status
                : redirect.Status;
            var response = new HttpResponseMessage((HttpStatusCode)status)
            {
                Headers = { Location = new Uri(location, UriKind.RelativeOrAbsolute) },
            };
            return response;
        }
    }

    private sealed record RecordedRequest(
        HttpMethod Method,
        Uri Uri,
        string? Authorization,
        string? Body);

    private sealed class PendingContent : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
            Task.Delay(Timeout.InfiniteTimeSpan);

        protected override async Task SerializeToStreamAsync(
            Stream stream,
            TransportContext? context,
            CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
        }

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }
}
