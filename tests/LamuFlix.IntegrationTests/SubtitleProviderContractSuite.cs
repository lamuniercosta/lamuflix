using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Features.Subtitles;
using LamuFlix.Core.Options;
using LamuFlix.Core.Ports;
using LamuFlix.Infrastructure.Adapters;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Shouldly;
using WireMock.Matchers;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;
using WireMock.Server;
using Xunit;

namespace LamuFlix.IntegrationTests;

public abstract class SubtitleProviderContractSuite : IDisposable
{
    protected virtual string SearchPath => "/api/v1/subtitles";

    protected virtual string DownloadPath => "/api/v1/download";
    private const string Srt = "1\n00:00:01,000 --> 00:00:03,000\nhello\n";
    protected static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(5);
    protected const long MaxDownloadBytes = 4096;
    protected virtual string ApiKeyHeader => "Api-Key";

    protected virtual IReadOnlyList<SubtitleSearchInputKind> ExpectedCapabilities =>
        [SubtitleSearchInputKind.MovieHash, SubtitleSearchInputKind.TitleAndYear];

    protected virtual string SearchPattern => "^/api/v1/subtitles/?$";

    private const string LinkPattern = "^/download/.+";

    private readonly WireMockServer api = LoopbackWireMock.StartHttps();
    private readonly WireMockServer links = LoopbackWireMock.StartHttps();
    private readonly List<IDisposable> disposables = [];

    protected SubtitleProviderContractSuite()
    {
        // ReSharper disable once VirtualMemberCallInConstructor // Test-suite template method: Api is assigned before this call and overrides only add stubs.
        ConfigureApiStubs();
        links.Given(Request.Create().WithPath(new RegexMatcher(LinkPattern)).UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(Srt));
    }

    protected abstract string ExpectedProviderId { get; }

    protected virtual void ConfigureApiStubs()
    {
        api.Given(Request.Create().WithPath(new RegexMatcher(SearchPattern)).UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(SearchBody()));
        api.Given(Request.Create().WithPath(DownloadPath).UsingPost())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(DownloadBody()));
    }

    protected WireMockServer Api => api;

    protected WireMockServer Links => links;

    private string ApiBaseUrl => api.Urls[0];

    private string LinkBaseUrl => links.Urls[0];

    public void Dispose()
    {
        foreach (var disposable in disposables)
        {
            disposable.Dispose();
        }

        api.Stop();
        api.Dispose();
        links.Stop();
        links.Dispose();
    }

    [Fact]
    public virtual void Provider_declares_identity_and_search_kinds()
    {
        // act
        var provider = CreateProvider(Configuration());

        // assert
        provider.ProviderId.ShouldBe(ExpectedProviderId);
        foreach (var capability in ExpectedCapabilities)
        {
            provider.DeclaredCapabilities.ShouldContain(capability);
        }
    }

    [Fact]
    public virtual async Task Search_by_declared_kinds_returns_candidates_with_provider_identity_and_outcome()
    {
        // arrange
        var provider = CreateProvider(Configuration());

        // act
        var searches = DeclaredKindSearches();
        var byHash = await provider.SearchAsync(searches[0], TestContext.Current.CancellationToken);
        var byTitle = await provider.SearchAsync(searches[1], TestContext.Current.CancellationToken);

        // assert
        byHash.Candidates.Count.ShouldBe(1);
        byHash.Candidates[0].ProviderId.ShouldBe(ExpectedProviderId);
        byHash.Candidates[0].FileReference.ShouldNotBeEmpty();
        byHash.ProviderId.ShouldBe(ExpectedProviderId);
        byHash.ProviderOutcomes.ShouldContain(outcome =>
            outcome.ProviderId == ExpectedProviderId && outcome.Reason == SubtitleProviderReason.Ok);
        byTitle.Candidates.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Search_429_maps_to_quota_without_a_download_quota_claim()
    {
        // arrange
        OverrideSearch(Response.Create()
            .WithStatusCode(429)
            .WithHeader("Retry-After", "3")
            .WithBody("{}"));
        var provider = CreateProvider(Configuration());

        // act
        var act = () => provider.SearchAsync(
            DeclaredKindSearches()[0],
            TestContext.Current.CancellationToken);

        // assert
        await Should.ThrowAsync<SubtitleQuotaExceededException>(act);
    }

    [Fact]
    public async Task Search_timeout_maps_to_provider_timeout()
    {
        // arrange
        OverrideSearch(Response.Create()
            .WithStatusCode(200)
            .WithBody(SearchBody())
            .WithDelay(TimeSpan.FromSeconds(2)));
        var provider = CreateProvider(Configuration() with { Timeout = TimeSpan.FromMilliseconds(300) });

        // act
        var act = () => provider.SearchAsync(
            DeclaredKindSearches()[0],
            TestContext.Current.CancellationToken);

        // assert
        await Should.ThrowAsync<SubtitleProviderTimeoutException>(act);
    }

    [Fact]
    public async Task Search_5xx_maps_to_provider_failure()
    {
        // arrange
        OverrideSearch(Response.Create().WithStatusCode(503).WithBody("unavailable"));
        var provider = CreateProvider(Configuration());

        // act
        var act = () => provider.SearchAsync(
            DeclaredKindSearches()[0],
            TestContext.Current.CancellationToken);

        // assert
        await Should.ThrowAsync<SubtitleProviderFailureException>(act);
    }

    [Fact]
    public virtual async Task Download_in_cap_srt_succeeds_and_carries_provider_identity()
    {
        // arrange
        var provider = CreateProvider(Configuration());
        var candidate = Candidate();

        // act
        var result = await provider.DownloadAsync(candidate, TestContext.Current.CancellationToken);

        // assert
        Encoding.UTF8.GetString(result.Content).ShouldContain("hello");
        result.ProviderId.ShouldBe(ExpectedProviderId);
        links.LogEntries.Count(entry => entry.RequestMessage.ShouldNotBeNull() is { Path: { } path }
            && path.StartsWith("/download/", StringComparison.Ordinal))
            .ShouldBe(1);
    }

    [Fact]
    public virtual async Task Download_oversize_body_is_rejected()
    {
        // arrange
        OverrideLink(Response.Create()
            .WithStatusCode(200)
            .WithBody("1\n00:00:01,000 --> 00:00:03,000\n" + new string('x', 5000) + "\n"));
        var provider = CreateProvider(Configuration());

        // act
        var act = () => provider.DownloadAsync(Candidate(), TestContext.Current.CancellationToken);

        // assert
        await Should.ThrowAsync<SubtitleProviderFailureException>(act);
    }

    [Fact]
    public virtual async Task Download_non_srt_body_is_rejected()
    {
        // arrange
        OverrideLink(Response.Create().WithStatusCode(200).WithBody("<html><body>not a subtitle</body></html>"));
        var provider = CreateProvider(Configuration());

        // act
        var act = () => provider.DownloadAsync(Candidate(), TestContext.Current.CancellationToken);

        // assert
        await Should.ThrowAsync<SubtitleProviderFailureException>(act);
    }

    [Fact]
    public async Task Cross_host_redirect_is_refused_before_the_destination_is_contacted()
    {
        // arrange
        OverrideSearch(Response.Create().WithStatusCode(302).WithHeader("Location", LinkBaseUrl + "/download/a/subfile/101"));
        var provider = CreateProvider(Configuration());

        // act
        var act = () => provider.SearchAsync(
            DeclaredKindSearches()[0],
            TestContext.Current.CancellationToken);

        // assert
        await Should.ThrowAsync<SubtitleProviderFailureException>(act);
        links.LogEntries.ShouldBeEmpty();
    }

    [Fact]
    public async Task Https_to_http_downgrade_is_refused_before_a_second_request()
    {
        // arrange
        OverrideSearch(Response.Create()
            .WithStatusCode(302)
            .WithHeader("Location", "http://127.0.0.1:" + PortOf(api) + SearchPath));
        var provider = CreateProvider(Configuration());

        // act
        var act = () => provider.SearchAsync(
            DeclaredKindSearches()[0],
            TestContext.Current.CancellationToken);

        // assert
        await Should.ThrowAsync<SubtitleProviderFailureException>(act);
        api.LogEntries.Count.ShouldBe(1);
    }

    [Fact]
    public virtual async Task Initial_destination_outside_the_allow_list_is_refused_before_any_contact()
    {
        // arrange
        var provider = CreateProvider(Configuration() with
        {
            BaseUrl = "https://api.example.invalid",
            AllowedHosts = ["127.0.0.1"],
        });

        // act
        var act = () => provider.SearchAsync(
            DeclaredKindSearches()[0],
            TestContext.Current.CancellationToken);

        // assert
        await Should.ThrowAsync<SubtitleProviderFailureException>(act);
        api.LogEntries.ShouldBeEmpty();
    }

    [Fact]
    public virtual async Task Credential_headers_never_reach_the_download_host()
    {
        // arrange
        var provider = CreateProvider(Configuration());

        // act
        await provider.DownloadAsync(Candidate(), TestContext.Current.CancellationToken);

        // assert
        foreach (var entry in links.LogEntries)
        {
            var headers = entry.RequestMessage.ShouldNotBeNull().Headers;
            if (headers is not null)
            {
                headers.ContainsKey(ApiKeyHeader).ShouldBeFalse();
                headers.ContainsKey("Authorization").ShouldBeFalse();
            }
        }
    }

    protected virtual IReadOnlyList<SubtitleSearch> DeclaredKindSearches() =>
    [
        new SubtitleSearch("a1b2c3d4e5f60718", 4_000_000, null, ["en"]),
        new SubtitleSearch(null, 900, "Thing", ["en"]),
    ];

    protected sealed record ProviderConfiguration(
        string BaseUrl,
        string[] AllowedHosts,
        TimeSpan Timeout,
        long MaxBytes,
        bool AllowPlainHttp);

    protected ProviderConfiguration Configuration() =>
        new(ApiBaseUrl, ["127.0.0.1"], RequestTimeout, MaxDownloadBytes, AllowPlainHttp: false);

    protected abstract ISubtitleProvider CreateProvider(ProviderConfiguration configuration);

    protected virtual SubtitleCandidate Candidate() => new(101, "en", 7, MatchesMovieHash: true)
    {
        FileReference = "contract:file:101",
    };

    protected virtual string SearchBody() =>
        """
        {"data":[{"attributes":{"language":"en","download_count":7,"moviehash_match":true,"release":"Thing.2021.1080p","files":[{"file_id":101,"file_name":"thing.srt"}]}}]}
        """;

    protected virtual string DownloadBody() =>
        $"{{\"link\":\"{LinkBaseUrl}/download/a/subfile/101\",\"remaining\":3,\"reset_time_utc\":\"2026-03-04T23:59:59Z\"}}";

    protected void OverrideSearch(IResponseBuilder response)
    {
        api.ResetMappings();
        api.Given(Request.Create().WithPath(new RegexMatcher(SearchPattern)).UsingGet())
            .RespondWith(response);
    }

    protected void OverrideLink(IResponseBuilder response)
    {
        links.ResetMappings();
        links.Given(Request.Create().WithPath(new RegexMatcher(LinkPattern)).UsingGet())
            .RespondWith(response);
    }

    protected T Track<T>(T disposable) where T : IDisposable
    {
        disposables.Add(disposable);
        return disposable;
    }

    private static int PortOf(WireMockServer server)
    {
        var uri = new Uri(server.Urls[0]);
        return uri.Port;
    }
}

[Collection(SubtitleProviderCollection.Name)]
public sealed class OpenSubtitlesContractTests : SubtitleProviderContractSuite
{
    protected override string ExpectedProviderId => OpenSubtitlesSubtitleProvider.ProviderName;

    protected override ISubtitleProvider CreateProvider(ProviderConfiguration configuration)
    {
        var client = Track(new HttpClient(new HttpClientHandler
        {
            AllowAutoRedirect = false,
            ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator,
        })
        {
            Timeout = Timeout.InfiniteTimeSpan,
        });

        return new OpenSubtitlesSubtitleProvider(
            client,
            Options.Create(new SubtitleProviderOptions
            {
                ApiKey = "contract-key",
                BaseUrl = configuration.BaseUrl,
                UserAgent = "LamuFlix contract",
                DownloadAllowedHosts = configuration.AllowedHosts,
                DownloadLinkHost = "127.0.0.1",
                MaxDownloadBytes = configuration.MaxBytes,
                RequestTimeout = configuration.Timeout,
                AllowPlainHttp = configuration.AllowPlainHttp,
            }),
            Options.Create(new SubtitlesOptions { MaxSubtitleDownloadBytes = configuration.MaxBytes }),
            TimeProvider.System,
            new SubtitleLinkHostRefusals(),
            NullLogger<OpenSubtitlesSubtitleProvider>.Instance);
    }

    [Fact]
    public async Task OpenSubtitles_refuses_plain_http_even_with_the_typed_opt_in()
    {
        // arrange
        using var server = LoopbackWireMock.Start();
        server.Given(Request.Create().WithPath(new RegexMatcher("^/api/v1/subtitles/?$")).UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(SearchBody()));
        var provider = CreateProvider(Configuration() with
        {
            BaseUrl = server.Urls[0],
            AllowPlainHttp = true,
        });

        // act
        var act = () => provider.SearchAsync(
            DeclaredKindSearches()[0],
            TestContext.Current.CancellationToken);

        // assert
        await Should.ThrowAsync<SubtitleProviderFailureException>(act);
        server.LogEntries.ShouldBeEmpty();
    }
}

[Collection(SubtitleProviderCollection.Name)]
public sealed class CredentialFreeSubtitleContractTests : SubtitleProviderContractSuite
{
    protected override string ExpectedProviderId => CredentialFreeSubtitleProvider.ProviderName;

    protected override ISubtitleProvider CreateProvider(ProviderConfiguration configuration)
    {
        var policy = new SubtitleRequestPolicy(
            ExpectedProviderId,
            configuration.AllowedHosts,
            AllowsPlainHttp: true,
            configuration.AllowPlainHttp,
            UsesCredentials: false,
            HasCredentialConfiguration: false,
            IsHttpsOnly: false);
        return Track(CredentialFreeSubtitleProvider.Create(
            new Uri(configuration.BaseUrl),
            policy,
            configuration.Timeout,
            configuration.MaxBytes));
    }

    [Fact]
    public async Task Plain_http_is_permitted_only_when_declaration_and_opt_in_both_hold()
    {
        // arrange
        using var server = LoopbackWireMock.Start();
        server.Given(Request.Create().WithPath(new RegexMatcher("^/api/v1/subtitles/?$")).UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(SearchBody()));

        // act
        var provider = CreateProvider(Configuration() with
        {
            BaseUrl = server.Urls[0],
            AllowPlainHttp = true,
        });
        var result = await provider.SearchAsync(
            DeclaredKindSearches()[0],
            TestContext.Current.CancellationToken);

        // assert
        result.Candidates.Count.ShouldBe(1);
        server.LogEntries.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Plain_http_is_refused_without_the_explicit_typed_opt_in()
    {
        // arrange
        using var server = LoopbackWireMock.Start();
        var provider = CreateProvider(Configuration() with { BaseUrl = server.Urls[0] });

        // act
        var act = () => provider.SearchAsync(
            DeclaredKindSearches()[0],
            TestContext.Current.CancellationToken);

        // assert
        await Should.ThrowAsync<SubtitleProviderFailureException>(act);
        server.LogEntries.ShouldBeEmpty();
    }

    [Fact]
    public async Task Plain_http_is_refused_when_the_adapter_is_not_declared_credential_free()
    {
        // arrange
        using var server = LoopbackWireMock.Start();
        var provider = CredentialFreeSubtitleProvider.Create(
            new Uri(server.Urls[0]),
            new SubtitleRequestPolicy(
                CredentialFreeSubtitleProvider.ProviderName,
                ["127.0.0.1"],
                AllowsPlainHttp: false,
                PlainHttpOptIn: true,
                UsesCredentials: false,
                HasCredentialConfiguration: false,
                IsHttpsOnly: false),
            RequestTimeout,
            MaxDownloadBytes);
        Track(provider);

        // act
        var act = () => provider.SearchAsync(
            DeclaredKindSearches()[0],
            TestContext.Current.CancellationToken);

        // assert
        await Should.ThrowAsync<SubtitleProviderFailureException>(act);
        server.LogEntries.ShouldBeEmpty();
    }

    [Fact]
    public async Task Plain_http_is_refused_when_credentials_are_configured_despite_both_opt_ins()
    {
        // arrange
        using var server = LoopbackWireMock.Start();
        var provider = CredentialFreeSubtitleProvider.Create(
            new Uri(server.Urls[0]),
            new SubtitleRequestPolicy(
                CredentialFreeSubtitleProvider.ProviderName,
                ["127.0.0.1"],
                AllowsPlainHttp: true,
                PlainHttpOptIn: true,
                UsesCredentials: true,
                HasCredentialConfiguration: true,
                IsHttpsOnly: false),
            RequestTimeout,
            MaxDownloadBytes);
        Track(provider);

        // act
        var act = () => provider.SearchAsync(
            DeclaredKindSearches()[0],
            TestContext.Current.CancellationToken);

        // assert
        await Should.ThrowAsync<SubtitleProviderFailureException>(act);
        server.LogEntries.ShouldBeEmpty();
    }
}

internal sealed class CredentialFreeSubtitleProvider : ISubtitleProvider, IDisposable
{
    public const string ProviderName = "credential-free";

    private readonly HttpClient httpClient;
    private readonly Uri searchUri;
    private readonly Uri downloadUri;
    private readonly long maxDownloadBytes;

    private CredentialFreeSubtitleProvider(
        HttpClient httpClient,
        Uri baseUrl,
        TimeSpan requestTimeout,
        long maxDownloadBytes)
    {
        this.httpClient = httpClient;
        this.maxDownloadBytes = maxDownloadBytes;
        searchUri = new Uri(baseUrl, "api/v1/subtitles");
        downloadUri = new Uri(baseUrl, "api/v1/download");
        this.requestTimeout = requestTimeout;
    }

    private readonly TimeSpan requestTimeout;

    public string ProviderId => ProviderName;

    public IReadOnlyList<SubtitleSearchInputKind> DeclaredCapabilities =>
        [SubtitleSearchInputKind.MovieHash, SubtitleSearchInputKind.TitleAndYear];

    public bool IsCredentialFree => true;

    public static CredentialFreeSubtitleProvider Create(
        Uri baseUrl,
        SubtitleRequestPolicy policy,
        TimeSpan requestTimeout,
        long maxDownloadBytes)
    {
        var handler = new HttpClientHandler
        {
            AllowAutoRedirect = false,
            ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator,
        };
        var policyHandler = new SubtitleRequestPolicyHandler(policy) { InnerHandler = handler };
        var client = new HttpClient(policyHandler) { Timeout = Timeout.InfiniteTimeSpan };
        return new CredentialFreeSubtitleProvider(client, baseUrl, requestTimeout, maxDownloadBytes);
    }

    public async Task<SubtitleSearchResult> SearchAsync(SubtitleSearch search, CancellationToken cancellationToken)
    {
        using var timeout = new CancellationTokenSource(requestTimeout);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        using var response = await SendAsync(() => new HttpRequestMessage(HttpMethod.Get, searchUri), linked.Token, cancellationToken);
        EnsureAccepted(response);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(linked.Token));
        var attributes = body.RootElement.GetProperty("data")[0].GetProperty("attributes");
        var fileId = attributes.GetProperty("files")[0].GetProperty("file_id").GetInt64();
        var candidate = new SubtitleCandidate(fileId, "en", 7, MatchesMovieHash: true)
        {
            ProviderId = ProviderName,
            FileReference = string.Concat(ProviderName, ":file:", fileId),
        };
        var result = new SubtitleSearchResult([candidate], SubtitleQuota.Unknown) { ProviderId = ProviderName };
        return result with { ProviderOutcomes = [result.Outcome] };
    }

    public async Task<SubtitleDownload> DownloadAsync(SubtitleCandidate candidate, CancellationToken cancellationToken)
    {
        using var timeout = new CancellationTokenSource(requestTimeout);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        using var response = await SendAsync(
            () => new HttpRequestMessage(HttpMethod.Post, downloadUri)
            {
                Content = new StringContent($"{{\"file_id\":{candidate.FileId}}}", Encoding.UTF8, "application/json"),
            },
            linked.Token,
            cancellationToken);
        EnsureAccepted(response);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(linked.Token));
        var link = new Uri(body.RootElement.GetProperty("link").GetString().ShouldNotBeNull());
        using var payload = await SendAsync(() => new HttpRequestMessage(HttpMethod.Get, link), linked.Token, cancellationToken);
        EnsureAccepted(payload);
        var content = await payload.Content.ReadAsByteArrayAsync(linked.Token);
        if (!SubtitlePayloadValidator.IsAcceptable(content, maxDownloadBytes))
        {
            throw new SubtitleProviderFailureException("The stand-in provider returned an unusable subtitle.");
        }

        return new SubtitleDownload(content, SubtitleQuota.Unknown) { ProviderId = ProviderName };
    }

    public void Dispose() => httpClient.Dispose();

    private async Task<HttpResponseMessage> SendAsync(
        Func<HttpRequestMessage> requestFactory,
        CancellationToken linkedToken,
        CancellationToken callerToken)
    {
        using var request = requestFactory();
        try
        {
            return await httpClient.SendAsync(request, linkedToken);
        }
        catch (OperationCanceledException) when (!callerToken.IsCancellationRequested)
        {
            throw new SubtitleProviderTimeoutException();
        }
    }

    private static void EnsureAccepted(HttpResponseMessage response)
    {
        if (response.StatusCode == HttpStatusCode.TooManyRequests)
        {
            throw new SubtitleQuotaExceededException(TimeSpan.Zero);
        }

        if (!response.IsSuccessStatusCode)
        {
            throw new SubtitleProviderFailureException("The stand-in provider refused the request.");
        }
    }
}
