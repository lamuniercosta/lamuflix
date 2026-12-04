using System;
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
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Shouldly;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;
using WireMock.Server;
using Xunit;

namespace LamuFlix.IntegrationTests;

[Collection(SubtitleProviderCollection.Name)]
public sealed class SubDlSubtitleProviderTests : IDisposable
{
    private const string ApiKeyHeader = "X-API-Key";
    private const string SentinelKey = "sentinel-subdl-key";
    private const string ArchivePath = "/api/v2/subtitles/nAbc-123/download";

    private readonly WireMockServer api = LoopbackWireMock.StartHttps();
    private readonly List<WireMockServer> servers = [];

    public SubDlSubtitleProviderTests()
    {
        foreach (var mapping in LoopbackWireMock.ReadMappings("subdl"))
        {
            Apply(api, mapping);
        }
    }

    public void Dispose()
    {
        api.Stop();
        api.Dispose();
        foreach (var server in servers)
        {
            server.Stop();
            server.Dispose();
        }
    }

    [Fact]
    public async Task Search_by_imdb_id_uses_v2_header_auth_and_returns_candidates()
    {
        // arrange
        var provider = CreateProvider(api);

        // act
        var result = await provider.SearchAsync(
            new SubtitleSearch(null, 4_000_000, null, ["en"]) { ImdbId = "tt15239678" },
            TestContext.Current.CancellationToken);

        // assert
        result.Candidates.Count.ShouldBe(1);
        result.Candidates[0].ProviderId.ShouldBe(SubDlSubtitleProvider.ProviderName);
        result.Candidates[0].FileReference.ShouldStartWith("SubDL:nid:nAbc-123");
        result.ProviderId.ShouldBe(SubDlSubtitleProvider.ProviderName);
        result.ProviderOutcomes.ShouldContain(outcome =>
            outcome.ProviderId == SubDlSubtitleProvider.ProviderName
            && outcome.Reason == SubtitleProviderReason.Ok);
        var entry = api.LogEntries.ShouldHaveSingleItem();
        var request = entry.RequestMessage.ShouldNotBeNull();
        (request.Headers?.ContainsKey(ApiKeyHeader) ?? false).ShouldBeTrue();
        request.Path.ShouldBe("/api/v2/subtitles/search");
        request.RawQuery.ShouldContain("imdb_id=tt15239678");
        request.RawQuery.ShouldContain("type=movie");
    }

    [Fact]
    public async Task Search_by_tmdb_id_sends_movie_type()
    {
        // arrange
        var provider = CreateProvider(api);

        // act
        var result = await provider.SearchAsync(
            new SubtitleSearch(null, 4_000_000, null, ["en"]) { TmdbId = 438631 },
            TestContext.Current.CancellationToken);

        // assert
        result.Candidates.Count.ShouldBe(1);
        var entry = api.LogEntries.ShouldHaveSingleItem();
        var request = entry.RequestMessage.ShouldNotBeNull();
        request.RawQuery.ShouldContain("tmdb_id=438631");
        request.RawQuery.ShouldContain("type=movie");
    }

    [Fact]
    public async Task Search_by_title_and_year_filters_results_before_candidates()
    {
        // arrange
        var provider = CreateProvider(api);

        // act
        var matching = await provider.SearchAsync(
            new SubtitleSearch(null, 900, "Dune", ["en"]) { Year = 2024 },
            TestContext.Current.CancellationToken);
        var otherYear = await provider.SearchAsync(
            new SubtitleSearch(null, 900, "Dune", ["en"]) { Year = 1984 },
            TestContext.Current.CancellationToken);

        // assert
        matching.Candidates.Count.ShouldBe(1);
        otherYear.Candidates.ShouldBeEmpty();
        api.LogEntries.Count(entry => entry.RequestMessage != null && entry.RequestMessage.Path == "/api/v2/movies/search").ShouldBe(2);
        api.LogEntries.Count(entry => entry.RequestMessage != null && entry.RequestMessage.Path == "/api/v2/subtitles/search").ShouldBe(1);
    }

    [Fact]
    public async Task Search_with_metacharacters_encodes_the_query_value()
    {
        // arrange
        api.Given(Request.Create().WithPath("/api/v2/movies/search")
                .WithParam("q", "Dune & Sons").WithParam("type", "movie").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200)
                .WithBody(LoopbackWireMock.Body("subdl", "movies-search-dune")));
        var provider = CreateProvider(api);

        // act
        var result = await provider.SearchAsync(
            new SubtitleSearch(null, 900, "Dune & Sons", ["en"]) { Year = 2024 },
            TestContext.Current.CancellationToken);

        // assert
        result.Candidates.Count.ShouldBe(1);
        api.LogEntries.Count(entry => entry.RequestMessage != null && entry.RequestMessage.Path == "/api/v2/movies/search").ShouldBe(1);
    }

    [Fact]
    public async Task Download_unpacks_the_zip_through_the_archive_reader()
    {
        // arrange
        var provider = CreateProvider(api);
        var candidate = await CandidateAsync(provider);

        // act
        var download = await provider.DownloadAsync(candidate, TestContext.Current.CancellationToken);

        // assert
        Encoding.UTF8.GetString(download.Content).ShouldContain("Dune subtitle fixture");
        download.ProviderId.ShouldBe(SubDlSubtitleProvider.ProviderName);
        download.Quota.ShouldBe(SubtitleQuota.Unknown);
    }

    [Fact]
    public async Task Download_keeps_header_quota_unknown_and_makes_no_me_call()
    {
        // arrange
        var provider = CreateProvider(api);
        var candidate = await CandidateAsync(provider);

        // act
        var download = await provider.DownloadAsync(candidate, TestContext.Current.CancellationToken);
        var partial = await provider.DownloadAsync(
            candidate with { FileReference = "SubDL:nid:nPartial" },
            TestContext.Current.CancellationToken);

        // assert
        download.Quota.ShouldBe(SubtitleQuota.Unknown);
        partial.Quota.ShouldBe(SubtitleQuota.Unknown);
        api.LogEntries.ShouldNotContain(entry =>
            entry.RequestMessage != null && entry.RequestMessage.Path.Contains("/me", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Search_counters_do_not_populate_download_quota()
    {
        // arrange
        api.Given(Request.Create().WithPath("/api/v2/subtitles/search").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200)
                .WithHeader("X-RateLimit-Limit", "100")
                .WithHeader("X-RateLimit-Remaining", "3")
                .WithHeader("X-RateLimit-Reset", "1700000000")
                .WithBody(LoopbackWireMock.Body("subdl", "subtitles-search-sdid")));
        var provider = CreateProvider(api);

        // act
        var result = await provider.SearchAsync(
            new SubtitleSearch(null, 900, null, ["en"]) { ImdbId = "tt15239678" },
            TestContext.Current.CancellationToken);

        // assert
        result.Quota.ShouldBe(SubtitleQuota.Unknown);
        api.LogEntries.ShouldNotContain(entry =>
            entry.RequestMessage != null && entry.RequestMessage.Path.Contains("/me", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Download_follows_an_allowed_second_hop_without_credentials()
    {
        // arrange
        var mirror = StartServer();
        mirror.Given(Request.Create().WithPath(ArchivePath).UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(ArchiveBytes()));
        api.Given(Request.Create().WithPath(ArchivePath).UsingGet())
            .RespondWith(Response.Create().WithStatusCode(302)
                .WithHeader("Location", mirror.Urls[0] + ArchivePath));
        var provider = CreateProvider(api);
        var candidate = new SubtitleCandidate(1, "en", 1, false, "Dune.2024")
        {
            FileReference = "SubDL:nid:nAbc-123",
        };

        // act
        var download = await provider.DownloadAsync(candidate, TestContext.Current.CancellationToken);

        // assert
        Encoding.UTF8.GetString(download.Content).ShouldContain("Dune subtitle fixture");
        (mirror.LogEntries.ShouldHaveSingleItem().RequestMessage?.Headers?.ContainsKey(ApiKeyHeader) ?? false)
            .ShouldBeFalse();
    }

    [Fact]
    public async Task Download_refuses_a_disallowed_host_before_any_outbound_request()
    {
        // arrange
        var disallowed = StartServer();
        api.Given(Request.Create().WithPath(ArchivePath).UsingGet())
            .RespondWith(Response.Create().WithStatusCode(302)
                .WithHeader("Location", disallowed.Urls[0].Replace("127.0.0.1", "localhost", StringComparison.Ordinal) + ArchivePath));
        var provider = CreateProvider(api);

        // act
        var act = () => provider.DownloadAsync(Candidate(), TestContext.Current.CancellationToken);

        // assert
        await Should.ThrowAsync<SubtitleProviderFailureException>(act);
        disallowed.LogEntries.ShouldBeEmpty();
    }

    [Fact]
    public async Task Download_stops_at_the_redirect_limit()
    {
        // arrange
        api.Given(Request.Create().WithPath(ArchivePath).UsingGet())
            .RespondWith(Response.Create().WithStatusCode(302).WithHeader("Location", api.Urls[0] + ArchivePath));
        var provider = CreateProvider(api);

        // act
        var act = () => provider.DownloadAsync(Candidate(), TestContext.Current.CancellationToken);

        // assert
        await Should.ThrowAsync<SubtitleProviderFailureException>(act);
        api.LogEntries.Count.ShouldBe(4);
    }

    [Theory]
    [InlineData("../evil")]
    [InlineData("a/b")]
    [InlineData("a%2Fb")]
    [InlineData("a b")]
    [InlineData("..")]
    public async Task Download_rejects_an_invalid_single_segment_identifier(string nId)
    {
        // arrange
        var provider = CreateProvider(api);
        var candidate = Candidate() with { FileReference = "SubDL:nid:" + nId };

        // act
        var act = () => provider.DownloadAsync(candidate, TestContext.Current.CancellationToken);

        // assert
        await Should.ThrowAsync<SubtitleProviderFailureException>(act);
        api.LogEntries.ShouldBeEmpty();
    }

    [Fact]
    public async Task Download_enforces_the_actual_byte_bound_without_a_length_header()
    {
        // arrange
        var stream = new EndlessStream();
        var handler = new StreamHandler(stream);
        using var client = new HttpClient(handler);
        client.Timeout = Timeout.InfiniteTimeSpan;
        var options = OptionsFor("https://provider.invalid") with
        {
            MaxCompressedArchiveBytes = 8,
            SearchAllowedHosts = ["provider.invalid"],
            DownloadAllowedHosts = ["provider.invalid"],
        };
        var provider = new SubDlSubtitleProvider(
            client,
            Options.Create(options),
            TimeProvider.System,
            NullLogger<SubDlSubtitleProvider>.Instance);

        // act
        var act = () => provider.DownloadAsync(Candidate(), TestContext.Current.CancellationToken);

        // assert
        await Should.ThrowAsync<SubtitleProviderFailureException>(act);
        stream.BytesRead.ShouldBeLessThan(4096);
        stream.Disposed.ShouldBeTrue();
    }

    [Theory]
    [InlineData(false, "sentinel-subdl-key")]
    [InlineData(true, "")]
    [InlineData(true, "   ")]
    public async Task Effective_disabled_options_make_no_outbound_calls(bool enabled, string apiKey)
    {
        // arrange
        var provider = CreateProvider(api, OptionsFor(api.Urls[0]) with { Enabled = enabled, ApiKey = apiKey });

        // act
        var search = () => provider.SearchAsync(
            new SubtitleSearch(null, 900, "Dune", ["en"]) { ImdbId = "tt15239678" },
            TestContext.Current.CancellationToken);
        var download = () => provider.DownloadAsync(Candidate(), TestContext.Current.CancellationToken);

        // assert
        await Should.ThrowAsync<SubtitleProviderNotConfiguredException>(search);
        await Should.ThrowAsync<SubtitleProviderNotConfiguredException>(download);
        api.LogEntries.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("http://provider.invalid", 1024, 4096, 8)]
    [InlineData("https://provider.invalid", 0, 4096, 8)]
    [InlineData("https://provider.invalid", 1024, -1, 8)]
    [InlineData("https://provider.invalid", 1024, 4096, 0)]
    public async Task Keyed_invalid_options_make_no_outbound_calls(
        string baseUrl,
        long compressed,
        long expanded,
        int entries)
    {
        // arrange
        var options = OptionsFor(baseUrl) with
        {
            MaxCompressedArchiveBytes = compressed,
            MaxExpandedArchiveBytes = expanded,
            MaxArchiveEntries = entries,
            SearchAllowedHosts = ["provider.invalid"],
            DownloadAllowedHosts = ["provider.invalid"],
        };
        var provider = CreateProvider(api, options);

        // act
        var act = () => provider.SearchAsync(
            new SubtitleSearch(null, 900, null, ["en"]) { ImdbId = "tt15239678" },
            TestContext.Current.CancellationToken);

        // assert
        await Should.ThrowAsync<SubtitleProviderNotConfiguredException>(act);
        api.LogEntries.ShouldBeEmpty();
    }

    [Fact]
    public void Validator_requires_positive_caps_and_https_without_supplying_defaults()
    {
        // arrange
        var options = OptionsFor("http://provider.invalid") with
        {
            MaxCompressedArchiveBytes = 0,
            MaxExpandedArchiveBytes = 0,
            MaxArchiveEntries = 0,
            RequestTimeout = TimeSpan.Zero,
            SearchAllowedHosts = [],
            DownloadAllowedHosts = [],
        };

        // act
        var result = new ArchiveSubtitleProviderOptionsValidator().Validate(null, options);

        // assert
        result.Succeeded.ShouldBeFalse();
        result.FailureMessage.ShouldNotBeNull()
            .ShouldContain(nameof(ArchiveSubtitleProviderOptions.BaseUrl));
        result.FailureMessage.ShouldContain(nameof(ArchiveSubtitleProviderOptions.MaxCompressedArchiveBytes));
        result.FailureMessage.ShouldContain(nameof(ArchiveSubtitleProviderOptions.MaxExpandedArchiveBytes));
        result.FailureMessage.ShouldContain(nameof(ArchiveSubtitleProviderOptions.MaxArchiveEntries));
        result.FailureMessage.ShouldNotContain(SentinelKey);
    }

    private static ArchiveSubtitleProviderOptions OptionsFor(string baseUrl) => new()
    {
        ApiKey = SentinelKey,
        BaseUrl = baseUrl,
        SearchAllowedHosts = ["127.0.0.1"],
        DownloadAllowedHosts = ["127.0.0.1"],
        MaxCompressedArchiveBytes = 1024 * 1024,
        MaxExpandedArchiveBytes = 8 * 1024 * 1024,
        MaxArchiveEntries = 128,
        RequestTimeout = TimeSpan.FromSeconds(5),
    };

    private static SubDlSubtitleProvider CreateProvider(
        WireMockServer server,
        ArchiveSubtitleProviderOptions? options = null)
    {
        var handler = new HttpClientHandler
        {
            AllowAutoRedirect = false,
            ServerCertificateCustomValidationCallback =
                HttpClientHandler.DangerousAcceptAnyServerCertificateValidator,
        };
        var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        return new SubDlSubtitleProvider(
            client,
            Options.Create(options ?? OptionsFor(server.Urls[0])),
            TimeProvider.System,
            NullLogger<SubDlSubtitleProvider>.Instance);
    }

    private static SubtitleCandidate Candidate() => new(1, "en", 1, false, "Dune.2024")
    {
        FileReference = "SubDL:nid:nAbc-123",
    };

    private static async Task<SubtitleCandidate> CandidateAsync(SubDlSubtitleProvider provider)
    {
        var result = await provider.SearchAsync(
            new SubtitleSearch(null, 900, null, ["en"]) { ImdbId = "tt15239678" },
            TestContext.Current.CancellationToken);
        return result.Candidates.ShouldHaveSingleItem();
    }

    private WireMockServer StartServer()
    {
        var server = LoopbackWireMock.StartHttps();
        servers.Add(server);
        return server;
    }

    private static void Apply(WireMockServer server, LoopbackWireMock.SharedMapping mapping)
    {
        var request = Request.Create().WithPath(mapping.Path).UsingMethod(mapping.Method);
        foreach (var (name, value) in mapping.Query)
        {
            request = request.WithParam(name, value);
        }

        var response = Response.Create().WithStatusCode(mapping.Status);
        foreach (var (name, value) in mapping.Headers)
        {
            response = response.WithHeader(name, value);
        }

        response = mapping.Path.Contains("/download", StringComparison.Ordinal)
            ? response.WithBody(Convert.FromBase64String(mapping.Content))
            : response.WithBody(mapping.Content);
        server.Given(request).RespondWith(response);
    }

    private static byte[] ArchiveBytes() => Convert.FromBase64String(LoopbackWireMock.Body("subdl", "download-archive"));

    private sealed class StreamHandler(Stream stream) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StreamContent(stream),
            });
    }

    private sealed class EndlessStream : Stream
    {
        private bool disposed;

        public long BytesRead { get; private set; }

        public bool Disposed => disposed;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) => Fill(buffer.AsSpan(offset, count));

        public override ValueTask<int> ReadAsync(
            Memory<byte> buffer,
            CancellationToken cancellationToken = default) => new(Fill(buffer.Span));

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            disposed = true;
            base.Dispose(disposing);
        }

        private int Fill(Span<byte> buffer)
        {
            buffer.Fill((byte)'x');
            BytesRead += buffer.Length;
            return buffer.Length;
        }
    }
}
