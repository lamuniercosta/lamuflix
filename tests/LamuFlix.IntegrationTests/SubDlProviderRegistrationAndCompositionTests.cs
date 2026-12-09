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

    private static async Task<HealthReportEntry> CheckSubtitleHealthAsync(WebApplicationFactory<Program> host)
    {
        var service = host.Services.GetRequiredService<HealthCheckService>();
        var report = await service.CheckHealthAsync(
            registration => registration.Name == "subtitle-provider",
            TestContext.Current.CancellationToken);
        return report.Entries["subtitle-provider"];
    }

    private WebApplicationFactory<Program> CreateHost(Dictionary<string, string?>? overrides = null) =>
        factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(Settings(overrides)));
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton(catalog);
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
