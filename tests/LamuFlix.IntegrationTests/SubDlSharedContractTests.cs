using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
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
using WireMock.Matchers;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;
using Xunit;

namespace LamuFlix.IntegrationTests;

[Collection(SubtitleProviderCollection.Name)]
public sealed class SubDlSharedContractTests : SubtitleProviderContractSuite
{
    private const string SubDlDownloadPath = "/api/v2/subtitles/nhIYTuZnXf/download";
    private const string FileReference = "SubDL:nid:nhIYTuZnXf";

    protected override string ExpectedProviderId => SubDlSubtitleProvider.ProviderName;

    protected override string SearchPath => "/api/v2/subtitles/search";

    protected override string DownloadPath => SubDlDownloadPath;

    protected override string SearchPattern => "^/api/v2/subtitles/search/?$";

    protected override string ApiKeyHeader => "X-API-Key";

    protected override IReadOnlyList<SubtitleSearchInputKind> ExpectedCapabilities =>
        [SubtitleSearchInputKind.ImdbId, SubtitleSearchInputKind.TmdbId, SubtitleSearchInputKind.TitleAndYear];

    protected override void ConfigureApiStubs()
    {
        Api.Given(Request.Create().WithPath("/api/v2/movies/search").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200)
                .WithBody(LoopbackWireMock.Body("subdl", "movies-search-about-time")));
        Api.Given(Request.Create().WithPath(new RegexMatcher(SearchPattern)).UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200)
                .WithBody(LoopbackWireMock.Body("subdl", "subtitles-search-sdid")));
        Api.Given(Request.Create().WithPath(SubDlDownloadPath).UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(Archive("ok.srt", SrtValue())));
    }

    protected override IReadOnlyList<SubtitleSearch> DeclaredKindSearches() =>
    [
        new SubtitleSearch(null, 4_000_000, null, ["ko"]) { ImdbId = "tt2194499" },
        new SubtitleSearch(null, 900, "About Time", ["ko"]) { Year = 2013 },
    ];

    protected override SubtitleCandidate Candidate() => new(101, "en", 7, MatchesMovieHash: true)
    {
        ProviderId = ExpectedProviderId,
        FileReference = FileReference,
    };

    protected override ISubtitleProvider CreateProvider(ProviderConfiguration configuration)
    {
        var client = Track(new HttpClient(new HttpClientHandler
        {
            AllowAutoRedirect = false,
            ServerCertificateCustomValidationCallback =
                HttpClientHandler.DangerousAcceptAnyServerCertificateValidator,
        })
        {
            Timeout = Timeout.InfiniteTimeSpan,
        });
        return new SubDlSubtitleProvider(
            client,
            Options.Create(new ArchiveSubtitleProviderOptions
            {
                ApiKey = "contract-key",
                BaseUrl = configuration.BaseUrl,
                SearchAllowedHosts = configuration.AllowedHosts,
                DownloadAllowedHosts = configuration.AllowedHosts,
                MaxCompressedArchiveBytes = configuration.MaxBytes,
                MaxExpandedArchiveBytes = configuration.MaxBytes,
                MaxArchiveEntries = 128,
                RequestTimeout = configuration.Timeout,
            }),
            TimeProvider.System,
            NullLogger<SubDlSubtitleProvider>.Instance);
    }

    public override async Task Download_in_cap_srt_succeeds_and_carries_provider_identity()
    {
        // arrange
        var provider = CreateProvider(Configuration());

        // act
        var result = await provider.DownloadAsync(Candidate(), TestContext.Current.CancellationToken);

        // assert
        Encoding.UTF8.GetString(result.Content).ShouldContain("hello");
        result.ProviderId.ShouldBe(ExpectedProviderId);
        Api.LogEntries.ShouldHaveSingleItem().RequestMessage.ShouldNotBeNull().Path.ShouldBe(SubDlDownloadPath);
    }

    public override async Task Download_oversize_body_is_rejected()
    {
        // arrange
        Api.Given(Request.Create().WithPath(SubDlDownloadPath).UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200)
                .WithBody(Archive("large.srt", new string('x', 5000))));
        var provider = CreateProvider(Configuration());

        // act
        var act = () => provider.DownloadAsync(Candidate(), TestContext.Current.CancellationToken);

        // assert
        await Should.ThrowAsync<SubtitleProviderFailureException>(act);
    }

    public override async Task Download_non_srt_body_is_rejected()
    {
        // arrange
        Api.Given(Request.Create().WithPath(SubDlDownloadPath).UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200)
                .WithBody(Archive("payload.bin", "<html>not a subtitle</html>")));
        var provider = CreateProvider(Configuration());

        // act
        var act = () => provider.DownloadAsync(Candidate(), TestContext.Current.CancellationToken);

        // assert
        await Should.ThrowAsync<SubtitleProviderFailureException>(act);
    }

    [Fact]
    public override async Task Initial_destination_outside_the_allow_list_is_refused_before_any_contact()
    {
        // arrange
        var provider = CreateProvider(Configuration() with
        {
            BaseUrl = "https://api.example.invalid",
            AllowedHosts = ["127.0.0.1"],
        });

        // act
        var act = () => provider.SearchAsync(
            DeclaredKindSearches()[0], TestContext.Current.CancellationToken);

        // assert
        await Should.ThrowAsync<SubtitleProviderNotConfiguredException>(act);
        Api.LogEntries.ShouldBeEmpty();
    }

    public override async Task Credential_headers_never_reach_the_download_host()
    {
        // arrange
        var mirror = StartMirror();
        mirror.Given(Request.Create().WithPath(SubDlDownloadPath).UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(Archive("ok.srt", SrtValue())));
        Api.Given(Request.Create().WithPath(SubDlDownloadPath).UsingGet())
            .RespondWith(Response.Create().WithStatusCode(302)
                .WithHeader("Location", mirror.Urls[0] + DownloadPath));
        var provider = CreateProvider(Configuration());

        // act
        await provider.DownloadAsync(Candidate(), TestContext.Current.CancellationToken);

        // assert
        foreach (var entry in mirror.LogEntries)
        {
            var headers = entry.RequestMessage?.Headers;
            if (headers is not null)
            {
                headers.ContainsKey(ApiKeyHeader).ShouldBeFalse();
                headers.ContainsKey("Authorization").ShouldBeFalse();
            }
        }
    }

    private WireMock.Server.WireMockServer StartMirror()
    {
        var mirror = LoopbackWireMock.StartHttps();
        Track(mirror);
        return mirror;
    }

    private static string SrtValue() => "1\n00:00:01,000 --> 00:00:03,000\nhello\n";

    private static byte[] Archive(string entryName, string content)
    {
        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var writer = new StreamWriter(archive.CreateEntry(entryName).Open(), Encoding.UTF8);
            writer.Write(content);
        }

        return buffer.ToArray();
    }
}
