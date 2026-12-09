using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Subtitles;
using LamuFlix.Core.Options;
using LamuFlix.Core.Ports;
using LamuFlix.Infrastructure.Adapters;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using NSubstitute;
using Shouldly;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;
using WireMock.Server;
using Xunit;

namespace LamuFlix.IntegrationTests;

[Collection(SubtitleProviderCollection.Name)]
public sealed class SubDlProviderRegistrationAndCompositionTests : IDisposable
{
    private const int KnownId = 21;
    private const string MovieFolder = "About Time (2013)";
    private const string PrimaryFileName = "About.Time.2013.1080p.mkv";
    private const string ApiKey = "sentinel-subdl-key";
    private const string SelectedNId = "nhIYTuZnXf";
    private const string SelectedReleaseName = "About.Time.2013.1080p.BluRay.x264.YIFY";
    private const string ArchivePath = "/api/v2/subtitles/" + SelectedNId + "/download";
    private const string SubtitleSearchPath = "/api/v2/subtitles/search";
    private const string MovieSearchPath = "/api/v2/movies/search";
    private const string BrazilianPortugueseCode = "pt-BR";
    private const string BrazilianPortugueseWireCode = "BR_PT";
    private const string BrazilianPortugueseLabel = "Portuguese (BR)";
    private const string BrazilianPortugueseSidecar = "About.Time.2013.1080p-pt-BR.srt";
    private const string ArchiveSrtEntry = "About.Time.2013.1080p.BluRay.x264.YIFY.srt";
    private const string AboutTimeImdbId = "tt2194499";
    private const string AboutTimeSdId = "2567";
    private const string SiblingProviderId = "SiblingSubs";
    private const string SiblingApiKey = "sentinel-sibling-provider-key";
    private const string SiblingReleaseName = "About.Time.2013.1080p.es-GROUP";
    private const string UnmappedSiblingReleaseName = "About.Time.2013.1080p.de-GROUP";
    private const int IdentifiedId = 22;
    private const int BrazilianPortugueseRowCount = 3;

    private readonly ApiHostFactory factory = new(retainSweeper: false, retainHealthChecks: true);
    private readonly WireMockServer api = LoopbackWireMock.StartHttps();
    private readonly IMovieCatalog catalog = Substitute.For<IMovieCatalog>();
    private readonly TemporaryLibrary library = new();

    public SubDlProviderRegistrationAndCompositionTests()
    {
        foreach (var mapping in LoopbackWireMock.ReadMappings("subdl"))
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
            api.Given(request).RespondWith(response);
        }

        catalog.GetDetailsAsync(Arg.Any<MovieId>(), Arg.Any<CancellationToken>())
            .Returns(new MovieDetails(
                new MovieId(KnownId),
                "About Time",
                new LibraryPath(Path.Combine(library.Root, MovieFolder)),
                new MediaFormat("mkv"),
                new MovieMetadata(
                    "About Time",
                    releaseYear: new ReleaseYear(2013, TimeProvider.System.GetUtcNow())),
                false,
                false,
                Review.None,
                EnrichmentStatus.Enriched));
    }

    public void Dispose()
    {
        api.Stop();
        api.Dispose();
        library.Dispose();
        factory.Dispose();
    }

    [Fact]
    public void ComposedLookup_RegistersSubDLWithRuntimeIdentityAndOpenSubtitlesStaysBlank()
    {
        // arrange
        using var host = CreateHost();

        // act
        var lookup = host.Services.GetRequiredService<SubtitleProviderLookup>();
        var providers = host.Services.GetServices<ISubtitleProvider>().ToArray();

        // assert
        providers.Select(provider => provider.ProviderId).ShouldContain(SubDlSubtitleProvider.ProviderName);
        providers.Select(provider => provider.ProviderId).ShouldContain(OpenSubtitlesSubtitleProvider.ProviderName);
        lookup.TryGet(SubDlSubtitleProvider.ProviderName, out var subdl).ShouldBeTrue();
        lookup.TryGet(OpenSubtitlesSubtitleProvider.ProviderName, out var openSubtitles).ShouldBeTrue();
        subdl.Availability.State.ShouldBe(SubtitleProviderState.Ok);
        subdl.Availability.Reason.ShouldBe(SubtitleProviderReason.Ok);
        openSubtitles.Availability.State.ShouldBe(SubtitleProviderState.Off);
    }

    [Fact]
    public async Task Search_with_blank_OpenSubtitles_and_valid_SubDL_returns200_without409()
    {
        // arrange
        await using var host = CreateHost();
        using var client = host.CreateClient();

        // act
        using var document = await SearchAsync(client);

        // assert
        document.RootElement.GetProperty("candidates").GetArrayLength().ShouldBe(3);
        var providers = document.RootElement.GetProperty("providers").EnumerateArray().ToArray();
        providers.ShouldContain(row =>
            row.GetProperty("providerId").GetString() == SubDlSubtitleProvider.ProviderName
            && row.GetProperty("state").GetString() == "ok");
        providers.ShouldContain(row =>
            row.GetProperty("providerId").GetString() == OpenSubtitlesSubtitleProvider.ProviderName
            && row.GetProperty("state").GetString() == "off");
    }

    [Theory]
    [InlineData("", "false", SubtitleProviderState.Off, SubtitleProviderReason.Off)]
    [InlineData("   ", "true", SubtitleProviderState.Off, SubtitleProviderReason.Off)]
    [InlineData("", "true", SubtitleProviderState.Off, SubtitleProviderReason.Off)]
    public async Task Disabled_or_blank_key_keeps_SubDL_out_of_the_effective_set(
        string apiKey,
        string enabled,
        SubtitleProviderState state,
        SubtitleProviderReason reason)
    {
        // arrange
        await using var host = CreateHost(new Dictionary<string, string?>
        {
            [$"{ArchiveSubtitleProviderOptions.SectionName}:{nameof(ArchiveSubtitleProviderOptions.ApiKey)}"] = apiKey,
            [$"{ArchiveSubtitleProviderOptions.SectionName}:{nameof(ArchiveSubtitleProviderOptions.Enabled)}"] = enabled,
        });
        using var client = host.CreateClient();

        // act
        var lookup = host.Services.GetRequiredService<SubtitleProviderLookup>();
        using var response = await client.GetAsync(SearchRoute(), TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var live = await client.GetAsync("/health/live", TestContext.Current.CancellationToken);
        var ready = await client.GetAsync("/health/ready", TestContext.Current.CancellationToken);
        var health = await CheckSubtitleHealthAsync(host);

        // assert
        lookup.TryGet(SubDlSubtitleProvider.ProviderName, out var registration).ShouldBeTrue();
        (registration.Availability.State, registration.Availability.Reason).ShouldBe((state, reason));
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict, body);
        body.ShouldNotContain(ApiKey);
        api.LogEntries.ShouldBeEmpty();
        live.StatusCode.ShouldBe(HttpStatusCode.OK);
        ready.StatusCode.ShouldNotBe(HttpStatusCode.Unauthorized);
        ready.StatusCode.ShouldNotBe(HttpStatusCode.Forbidden);
        health.Status.ShouldBe(HealthStatus.Healthy);
        health.Data.Values.ShouldNotContain(value => (value.ToString() ?? string.Empty).Contains(ApiKey, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Keyed_invalid_SubDL_is_unusable_redacted_and_keeps_health_probes_reachable()
    {
        // arrange
        await using var host = CreateHost(new Dictionary<string, string?>
        {
            [$"{ArchiveSubtitleProviderOptions.SectionName}:{nameof(ArchiveSubtitleProviderOptions.MaxArchiveEntries)}"] = "0",
        });
        using var client = host.CreateClient();

        // act
        var lookup = host.Services.GetRequiredService<SubtitleProviderLookup>();
        using var response = await client.GetAsync(SearchRoute(), TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var ready = await client.GetAsync("/health/ready", TestContext.Current.CancellationToken);
        var health = await CheckSubtitleHealthAsync(host);

        // assert
        lookup.TryGet(SubDlSubtitleProvider.ProviderName, out var registration).ShouldBeTrue();
        (registration.Availability.State, registration.Availability.Reason).ShouldBe(
            (SubtitleProviderState.Unusable, SubtitleProviderReason.ProviderNotConfigured));
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict, body);
        body.ShouldNotContain(ApiKey);
        ready.StatusCode.ShouldNotBe(HttpStatusCode.Unauthorized);
        ready.StatusCode.ShouldNotBe(HttpStatusCode.Forbidden);
        health.Status.ShouldBe(HealthStatus.Healthy);
        health.Data.Values.ShouldNotContain(value => (value.ToString() ?? string.Empty).Contains(ApiKey, StringComparison.Ordinal));
        api.LogEntries.ShouldBeEmpty();
    }

    [Fact]
    public async Task Download_with_a_chosen_invalid_provider_returns409_after_read_only_precedence()
    {
        // arrange
        await using var host = CreateHost(new Dictionary<string, string?>
        {
            [$"{ArchiveSubtitleProviderOptions.SectionName}:{nameof(ArchiveSubtitleProviderOptions.ApiKey)}"] = string.Empty,
        });
        using var client = host.CreateClient();
        var binder = host.Services.GetRequiredService<SubtitleCandidateBinder>();
        var candidateId = binder.Issue(
            new MovieId(KnownId),
            "en",
            new SubtitleCandidate(101, "en", 1, false, SelectedReleaseName)
            {
                ProviderId = SubDlSubtitleProvider.ProviderName,
                FileReference = "SubDL:nid:" + SelectedNId,
            },
            SelectedReleaseName,
            SubtitleQuota.Unknown);

        // act
        using var response = await client.PostAsync(
            DownloadRoute(),
            JsonContent.Create(new { candidateId }),
            TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict, body);
        body.ShouldContain("provider_not_configured");
    }

    [Fact]
    public async Task Composition_publishes_a_valid_selected_srt_and_reports_unknown_quota()
    {
        // arrange
        await using var host = CreateHost();
        using var client = host.CreateClient();
        var candidateId = await SearchCandidateIdAsync(client);

        // act
        using var response = await client.PostAsync(
            DownloadRoute(),
            JsonContent.Create(new { candidateId }),
            TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created, body);
        using var document = JsonDocument.Parse(body);
        document.RootElement.GetProperty("quota").GetProperty("remainingDownloads").ValueKind
            .ShouldBe(JsonValueKind.Null);
        var published = Directory.GetFiles(library.Root, "*", SearchOption.AllDirectories)
            .Where(path => path.EndsWith(".srt", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        published.ShouldHaveSingleItem();
        (await File.ReadAllTextAsync(published[0], TestContext.Current.CancellationToken))
            .ShouldContain("About Time subtitle fixture");
    }

    [Fact]
    public async Task Composition_rejects_an_invalid_selected_srt_through_the_handler()
    {
        // arrange
        api.Given(Request.Create().WithPath(ArchivePath).UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(Zip("invalid-subtitle.txt", "not a subtitle")));
        await using var host = CreateHost();
        using var client = host.CreateClient();
        var candidateId = await SearchCandidateIdAsync(client);

        // act
        using var response = await client.PostAsync(
            DownloadRoute(),
            JsonContent.Create(new { candidateId }),
            TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadGateway, body);
        body.ShouldContain("provider_unavailable");
        Directory.GetFiles(library.Root, "*.srt", SearchOption.AllDirectories).ShouldBeEmpty();
    }

    // T022 + T023: one execution proves the search route group and the download that follows it.
    [Fact]
    public async Task RouteToSidecar_BrazilianPortugueseGroupCarriesTheRowsOwnLanguageEndToEnd()
    {
        // arrange
        await using var host = CreateHost();
        using var client = host.CreateClient();

        // act
        string searchBody;
        using (var search = await client.GetAsync(SearchRoute(), TestContext.Current.CancellationToken))
        {
            searchBody = await search.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            search.StatusCode.ShouldBe(HttpStatusCode.OK, searchBody);
        }

        using var searchDocument = JsonDocument.Parse(searchBody);
        var candidates = searchDocument.RootElement.GetProperty("candidates").EnumerateArray().ToArray();
        var selectedCandidateId = candidates
            .Single(candidate => candidate.GetProperty("releaseName").GetString() == SelectedReleaseName)
            .GetProperty("candidateId")
            .GetString()
            .ShouldNotBeNull();

        using var download = await client.PostAsync(
            DownloadRoute(),
            JsonContent.Create(new { candidateId = selectedCandidateId }),
            TestContext.Current.CancellationToken);
        var downloadBody = await download.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // assert - the mapped fake response is the filtered Brazilian Portuguese one
        var searchRequests = SubDlRequests(SubtitleSearchPath);
        searchRequests.Length.ShouldBe(1);
        QueryValues(searchRequests[0].RequestMessage.ShouldNotBeNull().RawQuery, "languages")
            .ShouldBe([BrazilianPortugueseWireCode]);
        candidates.Length.ShouldBe(BrazilianPortugueseRowCount);

        // assert - the group holds only Brazilian Portuguese rows, including the returned SubDL row
        candidates.Select(candidate => candidate.GetProperty("language").GetString())
            .ShouldBe([BrazilianPortugueseCode, BrazilianPortugueseCode, BrazilianPortugueseCode]);
        candidates.Select(candidate => candidate.GetProperty("providerId").GetString())
            .Distinct(StringComparer.Ordinal)
            .ShouldBe([SubDlSubtitleProvider.ProviderName]);
        candidates.Select(candidate => candidate.GetProperty("releaseName").GetString())
            .ShouldContain(SelectedReleaseName);

        // assert - the download files the row under its own language and holds its bytes
        download.StatusCode.ShouldBe(HttpStatusCode.Created, downloadBody);
        using var downloadDocument = JsonDocument.Parse(downloadBody);
        var track = downloadDocument.RootElement.GetProperty("track");
        track.GetProperty("language").GetString().ShouldBe(BrazilianPortugueseCode);
        track.GetProperty("label").GetString().ShouldBe(BrazilianPortugueseLabel);
        downloadDocument.RootElement.GetProperty("quota").GetProperty("remainingDownloads").ValueKind
            .ShouldBe(JsonValueKind.Null);
        var published = Path.Combine(library.Root, MovieFolder, "Subs", BrazilianPortugueseSidecar);
        File.Exists(published).ShouldBeTrue();
        (await File.ReadAllBytesAsync(published, TestContext.Current.CancellationToken))
            .ShouldBe(ArchiveSrtBytes());

        // assert - the subtitle surface names that language too
        using var list = await client.GetAsync(
            string.Create(CultureInfo.InvariantCulture, $"/api/movies/{KnownId}/subtitles"),
            TestContext.Current.CancellationToken);
        var listBody = await list.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        list.StatusCode.ShouldBe(HttpStatusCode.OK, listBody);
        using var listDocument = JsonDocument.Parse(listBody);
        var listed = listDocument.RootElement.EnumerateArray()
            .Single(row => row.GetProperty("language").GetString() == BrazilianPortugueseCode);
        listed.GetProperty("label").GetString().ShouldBe(BrazilianPortugueseLabel);
        listed.GetProperty("provider").GetString().ShouldBe(SubDlSubtitleProvider.ProviderName);
        listed.GetProperty("releaseName").GetString().ShouldBe(SelectedReleaseName);
    }

    // T042 mapped-empty: a valid mapped filter that yields no row in that language settles at one subtitle search.
    [Fact]
    public async Task RouteRequestBudget_MappedEmptySettlesAtOneSubtitleSearchAndKeepsTheSiblingRow()
    {
        // arrange
        var sibling = new SiblingProvider("SiblingSubs", "es", SiblingReleaseName);
        await using var host = CreateHost(SiblingSettings(), sibling);
        using var client = host.CreateClient();
        UseIdentifiedDetails();

        // act
        using var document = await SearchDocumentAsync(client, IdentifiedId, "es");

        // assert - exactly one SubDL subtitle search, carrying the mapped code, and no other SubDL request
        var subdlRequests = SubDlRequests(SubtitleSearchPath);
        subdlRequests.Length.ShouldBe(1);
        QueryValues(subdlRequests[0].RequestMessage.ShouldNotBeNull().RawQuery, "languages").ShouldBe(["ES"]);
        QueryValues(subdlRequests[0].RequestMessage.ShouldNotBeNull().RawQuery, "imdb_id")
            .ShouldBe([AboutTimeImdbId]);
        api.LogEntries.Count(entry => entry.RequestMessage is not null).ShouldBe(1);

        // assert - the sibling row is returned, no SubDL row is, and the quota stays unknown
        var candidates = document.RootElement.GetProperty("candidates").EnumerateArray().ToArray();
        candidates.ShouldHaveSingleItem();
        candidates[0].GetProperty("providerId").GetString().ShouldBe("SiblingSubs");
        candidates[0].GetProperty("releaseName").GetString().ShouldBe(SiblingReleaseName);
        candidates[0].GetProperty("language").GetString().ShouldBe("es");
        document.RootElement.GetProperty("quota").GetProperty("remainingDownloads").ValueKind
            .ShouldBe(JsonValueKind.Null);
        AssertProviderRow(document.RootElement, SubDlSubtitleProvider.ProviderName, "ok", "ok");
    }

    // T042 unmapped: a language with no verified SubDL mapping costs zero SubDL HTTP calls of any kind.
    [Fact]
    public async Task RouteRequestBudget_UnmappedLanguageMakesNoSubDLCallAtAll()
    {
        // arrange
        var sibling = new SiblingProvider("SiblingSubs", "de", UnmappedSiblingReleaseName);
        await using var host = CreateHost(SiblingSettings(), sibling);
        using var client = host.CreateClient();
        UseIdentifiedDetails();

        // act
        using var document = await SearchDocumentAsync(client, IdentifiedId, "de");

        // assert - no SubDL subtitle search and no prerequisite movie lookup
        api.LogEntries.ShouldBeEmpty();

        // assert - the sibling row is returned, no SubDL row is, and the quota stays unknown
        var candidates = document.RootElement.GetProperty("candidates").EnumerateArray().ToArray();
        candidates.ShouldHaveSingleItem();
        candidates[0].GetProperty("providerId").GetString().ShouldBe("SiblingSubs");
        candidates[0].GetProperty("releaseName").GetString().ShouldBe(UnmappedSiblingReleaseName);
        candidates[0].GetProperty("language").GetString().ShouldBe("de");
        document.RootElement.GetProperty("quota").GetProperty("remainingDownloads").ValueKind
            .ShouldBe(JsonValueKind.Null);
        AssertProviderRow(document.RootElement, SubDlSubtitleProvider.ProviderName, "ok", "language_not_offered");
    }

    // T042: the prerequisite movie lookup is proven on the input branch that needs it, not folded into mapped-empty.
    [Fact]
    public async Task RouteRequestBudget_PrerequisiteMovieLookupRunsOnTheTitleAndYearBranch()
    {
        // arrange
        await using var host = CreateHost();
        using var client = host.CreateClient();

        // act
        using var document = await SearchDocumentAsync(client, KnownId, "es");

        // assert - one prerequisite lookup, then exactly one subtitle search carrying the mapped code
        var requests = api.LogEntries
            .Select(entry => entry.RequestMessage)
            .Where(message => message is not null)
            .ToArray();
        requests.Length.ShouldBe(2);
        requests[0].ShouldNotBeNull().Path.ShouldBe(MovieSearchPath);
        requests[1].ShouldNotBeNull().Path.ShouldBe(SubtitleSearchPath);
        QueryValues(requests[1].ShouldNotBeNull().RawQuery, "sd_id").ShouldBe([AboutTimeSdId]);
        QueryValues(requests[1].ShouldNotBeNull().RawQuery, "languages").ShouldBe(["ES"]);

        // assert - the mapped-empty settlement is the same terminal ok
        document.RootElement.GetProperty("candidates").GetArrayLength().ShouldBe(0);
        AssertProviderRow(document.RootElement, SubDlSubtitleProvider.ProviderName, "ok", "ok");
    }

    private WireMock.Logging.ILogEntry[] SubDlRequests(string path) =>
        [.. api.LogEntries.Where(entry => entry.RequestMessage?.Path == path)];

    private static async Task<JsonDocument> SearchDocumentAsync(HttpClient client, int movieId, string language)
    {
        using var response = await client.GetAsync(
            string.Create(CultureInfo.InvariantCulture, $"/api/movies/{movieId}/subtitles/search?language={language}"),
            TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, body);
        return JsonDocument.Parse(body);
    }

    private static void AssertProviderRow(
        JsonElement root,
        string providerId,
        string state,
        string reason)
    {
        var row = root.GetProperty("providers").EnumerateArray()
            .Single(candidate => candidate.GetProperty("providerId").GetString() == providerId);
        row.GetProperty("state").GetString().ShouldBe(state);
        row.GetProperty("reason").GetString().ShouldBe(reason);
        row.GetProperty("quota").GetProperty("remainingDownloads").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    private static string[] QueryValues(string rawQuery, string name) =>
    [
        .. rawQuery.TrimStart('?')
            .Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Where(pair => pair.StartsWith(string.Concat(name, "="), StringComparison.Ordinal))
            .Select(pair => pair[(name.Length + 1)..]),
    ];

    private static byte[] ArchiveSrtBytes()
    {
        using var archive = new ZipArchive(
            new MemoryStream(Convert.FromBase64String(LoopbackWireMock.Body("subdl", "download-archive"))),
            ZipArchiveMode.Read);
        using var entry = archive.GetEntry(ArchiveSrtEntry).ShouldNotBeNull().Open();
        using var buffer = new MemoryStream();
        entry.CopyTo(buffer);
        return buffer.ToArray();
    }

    private static Dictionary<string, string?> SiblingSettings()
    {
        var section = $"{SubtitlesOptions.SectionName}:{SiblingProviderId}";
        return new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            [$"{SubtitlesOptions.SectionName}:{nameof(SubtitlesOptions.ProviderOrder)}:0"] =
                SubDlSubtitleProvider.ProviderName,
            [$"{SubtitlesOptions.SectionName}:{nameof(SubtitlesOptions.ProviderOrder)}:1"] = SiblingProviderId,
            [$"{section}:{nameof(SubtitleProviderOptions.Enabled)}"] = "true",
            [$"{section}:{nameof(SubtitleProviderOptions.ApiKey)}"] = SiblingApiKey,
            [$"{section}:{nameof(SubtitleProviderOptions.UserAgent)}"] = "LamuFlix/test",
            [$"{section}:{nameof(SubtitleProviderOptions.BaseUrl)}"] = "https://api.invalid/",
            [$"{section}:{nameof(SubtitleProviderOptions.DownloadAllowedHosts)}:0"] = "dl.invalid",
            [$"{section}:{nameof(SubtitleProviderOptions.DownloadLinkHost)}"] = "dl.invalid",
            [$"{section}:{nameof(SubtitleProviderOptions.MaxDownloadBytes)}"] = "65536",
            [$"{section}:{nameof(SubtitleProviderOptions.RequestTimeout)}"] = "00:00:05",
        };
    }

    private sealed class SiblingProvider : ISubtitleProvider
    {
        private readonly SubtitleCandidate candidate;

        public SiblingProvider(string providerId, string language, string releaseName)
        {
            ProviderId = providerId;
            candidate = new SubtitleCandidate(8801, language, 7, false, releaseName);
        }

        public string ProviderId { get; }

        public IReadOnlyList<SubtitleSearchInputKind> DeclaredCapabilities => SubtitleSearchCapabilities.All;

        public Task<SubtitleSearchResult> SearchAsync(
            SubtitleSearch search,
            CancellationToken cancellationToken) =>
            Task.FromResult(new SubtitleSearchResult([candidate], SubtitleQuota.Unknown));

        public Task<SubtitleDownload> DownloadAsync(
            SubtitleCandidate selected,
            CancellationToken cancellationToken) =>
            Task.FromResult(new SubtitleDownload([], SubtitleQuota.Unknown));
    }

    private void UseIdentifiedDetails() =>
        catalog.GetDetailsAsync(
                Arg.Is<MovieId>(movieId => movieId.Value == IdentifiedId),
                Arg.Any<CancellationToken>())
            .Returns(new MovieDetails(
                new MovieId(IdentifiedId),
                "About Time",
                new LibraryPath(Path.Combine(library.Root, MovieFolder)),
                new MediaFormat("mkv"),
                new MovieMetadata(
                    "About Time",
                    releaseYear: new ReleaseYear(2013, TimeProvider.System.GetUtcNow()),
                    imdbId: new ImdbId(AboutTimeImdbId),
                    tmdbId: 122906),
                false,
                false,
                Review.None,
                EnrichmentStatus.Enriched));

    private static async Task<HealthReportEntry> CheckSubtitleHealthAsync(WebApplicationFactory<Program> host)
    {
        var service = host.Services.GetRequiredService<HealthCheckService>();
        var report = await service.CheckHealthAsync(
            registration => registration.Name == "subtitle-provider",
            TestContext.Current.CancellationToken);
        return report.Entries["subtitle-provider"];
    }

    private WebApplicationFactory<Program> CreateHost(
        Dictionary<string, string?>? overrides = null,
        ISubtitleProvider? sibling = null) =>
        factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(Settings(overrides)));
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton(catalog);
                if (sibling is not null)
                {
                    services.AddSingleton(sibling);
                }

                services.AddHttpClient(SubDlSubtitleProvider.HttpClientName)
                    .ConfigurePrimaryHttpMessageHandler(static () => new HttpClientHandler
                    {
                        AllowAutoRedirect = false,
                        ServerCertificateCustomValidationCallback =
                            HttpClientHandler.DangerousAcceptAnyServerCertificateValidator,
                    });
            });
        });

    private IEnumerable<KeyValuePair<string, string?>> Settings(Dictionary<string, string?>? overrides)
    {
        var settings = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            [$"{LibraryOptions.SectionName}:{nameof(LibraryOptions.RootPath)}"] = library.Root,
            [$"{SubtitlesOptions.SectionName}:{nameof(SubtitlesOptions.SaveEnabled)}"] = "true",
            [$"{SubtitlesOptions.SectionName}:{nameof(SubtitlesOptions.PreferredLanguages)}:0"] = "en",
            [$"{ArchiveSubtitleProviderOptions.SectionName}:{nameof(ArchiveSubtitleProviderOptions.ApiKey)}"] = ApiKey,
            [$"{ArchiveSubtitleProviderOptions.SectionName}:{nameof(ArchiveSubtitleProviderOptions.BaseUrl)}"] = api.Urls[0],
            [$"{ArchiveSubtitleProviderOptions.SectionName}:{nameof(ArchiveSubtitleProviderOptions.SearchAllowedHosts)}:0"] = "127.0.0.1",
            [$"{ArchiveSubtitleProviderOptions.SectionName}:{nameof(ArchiveSubtitleProviderOptions.DownloadAllowedHosts)}:0"] = "127.0.0.1",
            [$"{ArchiveSubtitleProviderOptions.SectionName}:{nameof(ArchiveSubtitleProviderOptions.MaxCompressedArchiveBytes)}"] = "1048576",
            [$"{ArchiveSubtitleProviderOptions.SectionName}:{nameof(ArchiveSubtitleProviderOptions.MaxExpandedArchiveBytes)}"] = "8388608",
            [$"{ArchiveSubtitleProviderOptions.SectionName}:{nameof(ArchiveSubtitleProviderOptions.MaxArchiveEntries)}"] = "128",
            [$"{ArchiveSubtitleProviderOptions.SectionName}:{nameof(ArchiveSubtitleProviderOptions.RequestTimeout)}"] = "00:00:05",
        };
        if (overrides is not null)
        {
            foreach (var (key, value) in overrides)
            {
                settings[key] = value;
            }
        }

        return settings;
    }

    private static async Task<JsonDocument> SearchAsync(HttpClient client)
    {
        var response = await client.GetAsync(SearchRoute(), TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, body);
        return JsonDocument.Parse(body);
    }

    private static async Task<string> SearchCandidateIdAsync(HttpClient client)
    {
        using var document = await SearchAsync(client);
        var selected = document.RootElement.GetProperty("candidates").EnumerateArray()
            .Single(row => row.GetProperty("releaseName").GetString() == SelectedReleaseName);
        return selected.GetProperty("candidateId").GetString().ShouldNotBeNull();
    }

    private static string SearchRoute() => $"/api/movies/{KnownId}/subtitles/search?language=pt-BR";

    private static string DownloadRoute() => $"/api/movies/{KnownId}/subtitles/download";

    private static byte[] Zip(string entryName, string content)
    {
        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var writer = new StreamWriter(archive.CreateEntry(entryName).Open(), Encoding.UTF8);
            writer.Write(content);
        }

        return buffer.ToArray();
    }

    private sealed class TemporaryLibrary : IDisposable
    {
        public TemporaryLibrary()
        {
            Root = Path.Combine(
                Path.GetTempPath(),
                "lamuflix-subdl-composition-" + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture));
            Directory.CreateDirectory(Path.Combine(Root, MovieFolder));
            File.WriteAllBytes(
                Path.Combine(Root, MovieFolder, PrimaryFileName),
                new byte[1024 * 1024]);
        }

        public string Root { get; }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Root, recursive: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
            }
        }
    }
}
