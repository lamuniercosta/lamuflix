using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Subtitles;
using LamuFlix.Core.Options;
using LamuFlix.Core.Ports;
using LamuFlix.Infrastructure.Adapters;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Shouldly;
using WireMock.ResponseBuilders;
using WireMock.Server;
using Xunit;

namespace LamuFlix.IntegrationTests;

[Collection(nameof(SubtitleEndpointCollection))]
public sealed class SubtitleSearchDownloadEndpointTests(ApiHostFactory factory)
{
    private const int KnownId = 11;
    private const string MovieFolder = "Heat (1995)";
    private const string PrimaryFileName = "Heat.1995.1080p.mkv";
    private const string ProblemDetailsJson = "application/problem+json";
    private const string CacheControlHeader = "Cache-Control";
    private const string PrivateDirective = "private";
    private const string NoStoreDirective = "no-store";
    private const string ReasonExtension = "reason";
    private const string SentinelKey = "sentinel-subtitle-key";

    private readonly IMovieCatalog catalog = Substitute.For<IMovieCatalog>();
    private readonly ISubtitleProvider provider = CreateProviderStub();

    private static ISubtitleProvider CreateProviderStub()
    {
        var stub = Substitute.For<ISubtitleProvider>();
        stub.ProviderId.Returns(OpenSubtitlesSubtitleProvider.ProviderName);
        stub.DeclaredCapabilities.Returns(SubtitleSearchCapabilities.All);
        return stub;
    }

    private static string SearchRoute(int id, string language) =>
        string.Create(CultureInfo.InvariantCulture, $"/api/movies/{id}/subtitles/search?language={language}");

    [Fact]
    public async Task GetLanguages_ConfiguredPreferences_ReturnTheOrderedCatalogWithPrivateNoStore()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var library = new TemporaryLibrary();
        await using var host = CreateHost(
            library.Root,
            PreferenceSettings("pt-BR", "en"),
            providerStub: false);
        using var client = host.CreateClient();

        // act
        var response = await client.GetAsync("/api/subtitles/languages", ct);
        var body = await response.Content.ReadAsStringAsync(ct);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        AssertFrozenNoStore(response);
        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        root.GetProperty("defaultLanguage").GetString().ShouldBe("pt-BR");
        root.GetProperty("preferredLanguageCodes").EnumerateArray()
            .Select(code => code.GetString()).ShouldBe(["pt-BR", "en"]);
        var languages = root.GetProperty("languages").EnumerateArray().ToArray();
        languages[0].GetProperty("code").GetString().ShouldBe("pt-BR");
        languages[0].GetProperty("englishName").GetString().ShouldBe("Portuguese (BR)");
        languages[0].GetProperty("nativeName").GetString().ShouldBe("Português (BR)");
        languages[1].GetProperty("code").GetString().ShouldBe("en");
        languages.Select(language => language.GetProperty("code").GetString()).Distinct().Count()
            .ShouldBe(languages.Length);
        var remaining = languages
            .Skip(2)
            .Select(language => language.GetProperty("englishName").GetString().ShouldNotBeNull())
            .ToArray();
        remaining.ShouldBe([.. remaining.OrderBy(name => name, StringComparer.Ordinal)]);
        await provider.DidNotReceiveWithAnyArgs().SearchAsync(
            Arg.Any<SubtitleSearch>(), TestContext.Current.CancellationToken);
        body.ShouldNotContain(SentinelKey);
    }

    [Fact]
    public async Task GetLanguages_EmptyPreferences_DefaultIsNullAndCatalogStaysComplete()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var library = new TemporaryLibrary();
        await using var host = CreateHost(library.Root, ProviderSettings(), providerStub: false);
        using var client = host.CreateClient();

        // act
        var response = await client.GetAsync("/api/subtitles/languages", ct);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        AssertFrozenNoStore(response);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        document.RootElement.GetProperty("defaultLanguage").ValueKind.ShouldBe(JsonValueKind.Null);
        document.RootElement.GetProperty("preferredLanguageCodes").GetArrayLength().ShouldBe(0);
        document.RootElement.GetProperty("languages").GetArrayLength().ShouldBeGreaterThan(20);
    }

    [Fact]
    public async Task GetSearch_RankedCandidates_ReturnTheFrozenEnvelopeWithPrivateNoStore()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var library = new TemporaryLibrary();
        library.WriteMoviePrimary(MovieFolder, PrimaryFileName);
        DetailsReturning(KnownDetails(MovieFolder));
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleSearchResult(
                [
                    new SubtitleCandidate(303, "en", 4, false, "Unrelated.Release-GROUP"),
                    new SubtitleCandidate(101, "en", 4, false, "Heat.1995.1080p.BluRay-GROUP"),
                    new SubtitleCandidate(202, "en", 41, true, "Heat.1995.1080p.WEB-GROUP")
                    {
                        ExplicitHashMatch = true,
                    },
                ],
                new SubtitleQuota(17, new DateTimeOffset(2026, 3, 4, 5, 6, 7, TimeSpan.Zero)))));
        await using var host = CreateHost(library.Root, WritableProviderSettings());
        using var client = host.CreateClient();

        // act
        var response = await client.GetAsync(SearchRoute(KnownId, "en"), ct);
        var body = await response.Content.ReadAsStringAsync(ct);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        AssertFrozenNoStore(response);
        response.Headers.GetValues("Vary").ShouldContain("Accept");
        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        root.EnumerateObject().Select(property => property.Name)
            .ShouldBe(["candidates", "quota", "downloadAvailability", "providers"], ignoreOrder: true);
        var candidates = root.GetProperty("candidates").EnumerateArray().ToArray();
        candidates.Select(candidate => candidate.GetProperty("releaseName").GetString()).ShouldBe(
        [
            "Heat.1995.1080p.WEB-GROUP",
            "Heat.1995.1080p.BluRay-GROUP",
            "Unrelated.Release-GROUP",
        ]);
        candidates[0].EnumerateObject().Select(property => property.Name).ShouldBe(
            ["candidateId", "language", "releaseName", "matchPercent", "downloadCount", "providerId", "hashMatch"],
            ignoreOrder: true);
        candidates.Select(candidate => candidate.GetProperty("hashMatch").GetBoolean())
            .ShouldBe([true, false, false]);
        candidates.ShouldAllBe(candidate =>
            candidate.GetProperty("providerId").GetString() == OpenSubtitlesSubtitleProvider.ProviderName);
        var providerRows = root.GetProperty("providers").EnumerateArray().ToArray();
        providerRows.ShouldContain(row =>
            row.GetProperty("providerId").GetString() == OpenSubtitlesSubtitleProvider.ProviderName
            && row.GetProperty("state").GetString() == "ok");
        providerRows.ShouldContain(row =>
            row.GetProperty("providerId").GetString() == SubDlSubtitleProvider.ProviderName
            && row.GetProperty("state").GetString() == "off");
        candidates[0].GetProperty("matchPercent").GetInt32().ShouldBe(100);
        candidates[0].GetProperty("language").GetString().ShouldBe("en");
        candidates[0].GetProperty("downloadCount").GetInt32().ShouldBe(41);
        var candidateIds = candidates
            .Select(candidate => candidate.GetProperty("candidateId").GetString().ShouldNotBeNull())
            .ToArray();
        candidateIds.Distinct(StringComparer.Ordinal).Count().ShouldBe(3);
        candidateIds.ShouldAllBe(candidateId => candidateId.Length == 32);
        var quota = root.GetProperty("quota");
        quota.GetProperty("remainingDownloads").GetInt32().ShouldBe(17);
        quota.GetProperty("resetAtUtc").ValueKind.ShouldBe(JsonValueKind.String);
        var availability = root.GetProperty("downloadAvailability");
        availability.GetProperty("enabled").GetBoolean().ShouldBeTrue();
        availability.GetProperty("reason").GetString().ShouldBeEmpty();
        body.ShouldNotContain(SentinelKey);
        body.ShouldNotContain(library.Root);
        body.ShouldNotContain("file_id");
    }

    [Fact]
    public async Task GetSearch_UnknownQuota_KeepsTheQuotaObjectWithNullFields()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var library = new TemporaryLibrary();
        library.WriteMoviePrimary(MovieFolder, PrimaryFileName);
        DetailsReturning(KnownDetails(MovieFolder));
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleSearchResult([], SubtitleQuota.Unknown)));
        await using var host = CreateHost(library.Root, WritableProviderSettings());
        using var client = host.CreateClient();

        // act
        var response = await client.GetAsync(SearchRoute(KnownId, "en"), ct);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        AssertFrozenNoStore(response);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        document.RootElement.GetProperty("candidates").GetArrayLength().ShouldBe(0);
        var quota = document.RootElement.GetProperty("quota");
        quota.GetProperty("remainingDownloads").ValueKind.ShouldBe(JsonValueKind.Null);
        quota.GetProperty("resetAtUtc").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task GetSearch_ReadOnlyLibrary_StillSearchesAndReportsDisabledDownloadAvailability()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var library = new TemporaryLibrary();
        library.WriteMoviePrimary(MovieFolder, PrimaryFileName);
        DetailsReturning(KnownDetails(MovieFolder));
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleSearchResult(
                [new SubtitleCandidate(101, "en", 3, false, "Heat.1995.1080p-GROUP")],
                SubtitleQuota.Unknown)));
        var settings = WritableProviderSettings();
        settings[$"{SubtitlesOptions.SectionName}:{nameof(SubtitlesOptions.SaveEnabled)}"] = "false";
        await using var host = CreateHost(library.Root, settings);
        using var client = host.CreateClient();

        // act
        var response = await client.GetAsync(SearchRoute(KnownId, "en"), ct);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        AssertFrozenNoStore(response);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        document.RootElement.GetProperty("candidates").GetArrayLength().ShouldBe(1);
        var availability = document.RootElement.GetProperty("downloadAvailability");
        availability.GetProperty("enabled").GetBoolean().ShouldBeFalse();
        availability.GetProperty("reason").GetString().ShouldBe("read_only_library");
    }

    [Fact]
    public async Task GetSearch_EmptyPreferencesWithExplicitLanguage_ReturnsCandidatesWithoutAConflict()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var library = new TemporaryLibrary();
        library.WriteMoviePrimary(MovieFolder, PrimaryFileName);
        DetailsReturning(KnownDetails(MovieFolder));
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleSearchResult([], SubtitleQuota.Unknown)));
        await using var host = CreateHost(library.Root, WritableProviderSettings(preferences: []));
        using var client = host.CreateClient();

        // act
        var response = await client.GetAsync(SearchRoute(KnownId, "pt-BR"), ct);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        await provider.ReceivedWithAnyArgs(1).SearchAsync(
            Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetSearch_MissingLanguageParameter_Returns400FromQueryBinding()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var library = new TemporaryLibrary();
        library.WriteMoviePrimary(MovieFolder, PrimaryFileName);
        DetailsReturning(KnownDetails(MovieFolder));
        await using var host = CreateHost(library.Root, WritableProviderSettings());
        using var client = host.CreateClient();

        // act
        var response = await client.GetAsync(
            string.Create(CultureInfo.InvariantCulture, $"/api/movies/{KnownId}/subtitles/search"),
            ct);

        // assert
        var body = await response.Content.ReadAsStringAsync(ct);
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe(ProblemDetailsJson);
        using var document = JsonDocument.Parse(body);
        document.RootElement.GetProperty("status").GetInt32().ShouldBe((int)HttpStatusCode.BadRequest);
        document.RootElement.GetProperty("traceId").GetString().ShouldNotBeNullOrWhiteSpace();
        body.ShouldNotContain(library.Root);
        await provider.DidNotReceiveWithAnyArgs().SearchAsync(
            Arg.Any<SubtitleSearch>(), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task GetSearch_EmptyLanguage_Returns422FromTheValidationDecorator()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var library = new TemporaryLibrary();
        library.WriteMoviePrimary(MovieFolder, PrimaryFileName);
        DetailsReturning(KnownDetails(MovieFolder));
        await using var host = CreateHost(library.Root, WritableProviderSettings());
        using var client = host.CreateClient();

        // act
        var response = await client.GetAsync(
            string.Create(CultureInfo.InvariantCulture, $"/api/movies/{KnownId}/subtitles/search?language="),
            ct);

        // assert
        await AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, "invalid_request", library.Root);
        await provider.DidNotReceiveWithAnyArgs().SearchAsync(
            Arg.Any<SubtitleSearch>(), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task GetSearch_UnsupportedLanguage_Returns400FromTheDomainPrecheck()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var library = new TemporaryLibrary();
        library.WriteMoviePrimary(MovieFolder, PrimaryFileName);
        DetailsReturning(KnownDetails(MovieFolder));
        await using var host = CreateHost(library.Root, WritableProviderSettings());
        using var client = host.CreateClient();

        // act
        var response = await client.GetAsync(SearchRoute(KnownId, "xx-YY"), ct);

        // assert
        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "invalid_request", library.Root);
        await provider.DidNotReceiveWithAnyArgs().SearchAsync(
            Arg.Any<SubtitleSearch>(), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task GetSearch_MissingMovie_Returns404MovieNotFound()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var library = new TemporaryLibrary();
        catalog.GetDetailsAsync(Arg.Any<MovieId>(), Arg.Any<CancellationToken>()).Returns((MovieDetails?)null);
        await using var host = CreateHost(library.Root, WritableProviderSettings());
        using var client = host.CreateClient();

        // act
        var response = await client.GetAsync(SearchRoute(KnownId, "en"), ct);

        // assert
        await AssertProblemAsync(response, HttpStatusCode.NotFound, "movie_not_found", library.Root);
    }

    [Fact]
    public async Task GetSearch_MissingProviderConfiguration_Returns409ProviderNotConfigured()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var library = new TemporaryLibrary();
        library.WriteMoviePrimary(MovieFolder, PrimaryFileName);
        DetailsReturning(KnownDetails(MovieFolder));
        await using var host = CreateHost(library.Root, providerSettings: null);
        using var client = host.CreateClient();

        // act
        var response = await client.GetAsync(SearchRoute(KnownId, "en"), ct);

        // assert
        await AssertProblemAsync(response, HttpStatusCode.Conflict, "provider_not_configured", library.Root);
        await provider.DidNotReceiveWithAnyArgs().SearchAsync(
            Arg.Any<SubtitleSearch>(), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task GetSearch_ProviderRateLimit_Returns429SearchRateLimitedRatherThanQuotaCopy()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var library = new TemporaryLibrary();
        library.WriteMoviePrimary(MovieFolder, PrimaryFileName);
        DetailsReturning(KnownDetails(MovieFolder));
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<SubtitleSearchResult>(
                new SubtitleQuotaExceededException(TimeSpan.FromSeconds(30))));
        await using var host = CreateHost(library.Root, WritableProviderSettings());
        using var client = host.CreateClient();

        // act
        var response = await client.GetAsync(SearchRoute(KnownId, "en"), ct);

        // assert
        await AssertProblemAsync(response, HttpStatusCode.TooManyRequests, "search_rate_limited", library.Root);
        response.Headers.RetryAfter.ShouldNotBeNull().Delta.ShouldBe(TimeSpan.FromSeconds(30));
    }

    [Fact]
    public async Task GetSearch_ProviderFailure_Returns502ProviderUnavailable()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var library = new TemporaryLibrary();
        library.WriteMoviePrimary(MovieFolder, PrimaryFileName);
        DetailsReturning(KnownDetails(MovieFolder));
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<SubtitleSearchResult>(
                new SubtitleProviderFailureException("The subtitle provider returned an unusable search response.")));
        await using var host = CreateHost(library.Root, WritableProviderSettings());
        using var client = host.CreateClient();

        // act
        var response = await client.GetAsync(SearchRoute(KnownId, "en"), ct);

        // assert
        await AssertProblemAsync(response, HttpStatusCode.BadGateway, "provider_unavailable", library.Root);
    }

    [Fact]
    public async Task GetSearch_ProviderTimeout_Returns504ProviderTimeout()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var library = new TemporaryLibrary();
        library.WriteMoviePrimary(MovieFolder, PrimaryFileName);
        DetailsReturning(KnownDetails(MovieFolder));
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<SubtitleSearchResult>(new SubtitleProviderTimeoutException()));
        await using var host = CreateHost(library.Root, WritableProviderSettings());
        using var client = host.CreateClient();

        // act
        var response = await client.GetAsync(SearchRoute(KnownId, "en"), ct);

        // assert
        await AssertProblemAsync(response, HttpStatusCode.GatewayTimeout, "provider_timeout", library.Root);
    }

    [Fact]
    public async Task GetSearch_HashStageRowsLeadEachLanguageGroupAndADuplicateAppearsOnce()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var library = new TemporaryLibrary();
        library.WriteMoviePrimary(MovieFolder, PrimaryFileName);
        await File.WriteAllBytesAsync(
            Path.Combine(library.Root, MovieFolder, PrimaryFileName),
            new byte[MovieHash.MinimumEligibleLength],
            ct);
        DetailsReturning(KnownDetails(MovieFolder));
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => Task.FromResult(
                callInfo.Arg<SubtitleSearch>().MovieHash is not null
                    ? new SubtitleSearchResult(
                        [
                            new SubtitleCandidate(501, "en", 3, true, "Heat.1995.1080p.REMUX-EXACT")
                            {
                                ExplicitHashMatch = true,
                            },
                            new SubtitleCandidate(601, "pt-BR", 2, true, "Heat.1995.720p.REMUX-EXATO")
                            {
                                ExplicitHashMatch = true,
                            },
                        ],
                        SubtitleQuota.Unknown)
                    : new SubtitleSearchResult(
                        [
                            new SubtitleCandidate(501, "en", 900, false, "Heat.1995.1080p.WEB-BROAD"),
                            new SubtitleCandidate(502, "en", 40, false, "Heat.1995.1080p.HDTV-BROAD"),
                            new SubtitleCandidate(601, "pt-BR", 800, false, "Heat.1995.720p.WEB-AMPLO"),
                            new SubtitleCandidate(602, "pt-BR", 30, false, "Heat.1995.720p.HDTV-AMPLO"),
                        ],
                        SubtitleQuota.Unknown)));
        await using var host = CreateHost(library.Root, WritableProviderSettings(["en", "pt-BR"]));
        using var client = host.CreateClient();

        // act
        var english = await ReadCandidatesAsync(client, "en", ct);
        var portuguese = await ReadCandidatesAsync(client, "pt-BR", ct);

        // assert
        english.Select(candidate => candidate.GetProperty("releaseName").GetString()).ShouldBe(
        [
            "Heat.1995.1080p.REMUX-EXACT",
            "Heat.1995.1080p.HDTV-BROAD",
        ]);
        portuguese.Select(candidate => candidate.GetProperty("releaseName").GetString()).ShouldBe(
        [
            "Heat.1995.720p.REMUX-EXATO",
            "Heat.1995.720p.HDTV-AMPLO",
        ]);
        english.Select(candidate => candidate.GetProperty("hashMatch").GetBoolean())
            .ShouldBe([true, false]);
        portuguese.Select(candidate => candidate.GetProperty("hashMatch").GetBoolean())
            .ShouldBe([true, false]);
        english.ShouldAllBe(candidate =>
            candidate.GetProperty("providerId").GetString() == OpenSubtitlesSubtitleProvider.ProviderName);
        english.Select(candidate => candidate.GetProperty("candidateId").GetString())
            .Distinct(StringComparer.Ordinal)
            .Count()
            .ShouldBe(2);
    }

    [Fact]
    public async Task GetSearch_ExactStageTiesFollowTheExistingServerTieBreaks()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var library = new TemporaryLibrary();
        library.WriteMoviePrimary(MovieFolder, PrimaryFileName);
        await File.WriteAllBytesAsync(
            Path.Combine(library.Root, MovieFolder, PrimaryFileName),
            new byte[MovieHash.MinimumEligibleLength],
            ct);
        DetailsReturning(KnownDetails(MovieFolder));
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => Task.FromResult(
                callInfo.Arg<SubtitleSearch>().MovieHash is not null
                    ? new SubtitleSearchResult(
                        [
                            new SubtitleCandidate(701, "en", 12, true, "Heat.1995.TIE-SECOND")
                            {
                                ExplicitHashMatch = true,
                            },
                            new SubtitleCandidate(702, "en", 12, true, "Heat.1995.TIE-FIRST")
                            {
                                ExplicitHashMatch = true,
                            },
                        ],
                        SubtitleQuota.Unknown)
                    : new SubtitleSearchResult([], SubtitleQuota.Unknown)));
        await using var host = CreateHost(library.Root, WritableProviderSettings());
        using var client = host.CreateClient();

        // act
        var candidates = await ReadCandidatesAsync(client, "en", ct);

        // assert
        candidates.Select(candidate => candidate.GetProperty("releaseName").GetString()).ShouldBe(
        [
            "Heat.1995.TIE-FIRST",
            "Heat.1995.TIE-SECOND",
        ]);
    }

    [Fact]
    public async Task GetSearch_ProviderFailsAfterCollectingHashRows_KeepsTheRowsWithTheClassifiedFailure()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var library = new TemporaryLibrary();
        library.WriteMoviePrimary(MovieFolder, PrimaryFileName);
        await File.WriteAllBytesAsync(
            Path.Combine(library.Root, MovieFolder, PrimaryFileName),
            new byte[MovieHash.MinimumEligibleLength],
            ct);
        DetailsReturning(KnownDetails(MovieFolder));
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => callInfo.Arg<SubtitleSearch>().MovieHash is not null
                ? Task.FromResult(new SubtitleSearchResult(
                    [
                        new SubtitleCandidate(801, "en", 7, true, "Heat.1995.1080p.REMUX-EXACT")
                        {
                            ExplicitHashMatch = true,
                        },
                    ],
                    new SubtitleQuota(11, null)))
                : Task.FromException<SubtitleSearchResult>(
                    new SubtitleProviderFailureException("The subtitle provider returned an unusable search response.")));
        await using var host = CreateHost(library.Root, WritableProviderSettings());
        using var client = host.CreateClient();

        // act
        var response = await client.GetAsync(SearchRoute(KnownId, "en"), ct);
        var body = await response.Content.ReadAsStringAsync(ct);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK, body);
        AssertFrozenNoStore(response);
        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        var candidates = root.GetProperty("candidates").EnumerateArray().ToArray();
        candidates.Select(candidate => candidate.GetProperty("releaseName").GetString())
            .ShouldBe(["Heat.1995.1080p.REMUX-EXACT"]);
        candidates.ShouldAllBe(candidate => candidate.GetProperty("hashMatch").GetBoolean());
        var outcome = root.GetProperty("providers").EnumerateArray()
            .Single(item => item.GetProperty("providerId").GetString()
                == OpenSubtitlesSubtitleProvider.ProviderName);
        outcome.GetProperty("state").GetString().ShouldBe("failed");
        outcome.GetProperty("reason").GetString().ShouldBe("provider_unavailable");
        root.GetProperty("quota").GetProperty("remainingDownloads").ValueKind.ShouldBe(JsonValueKind.Null);
        body.ShouldNotContain(SentinelKey);
        body.ShouldNotContain(library.Root);
    }

    [Fact]
    public async Task GetSearch_NoRowsWithoutAFailure_SettlesEmptyInsteadOfTheLegacyError()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var library = new TemporaryLibrary();
        library.WriteMoviePrimary(MovieFolder, PrimaryFileName);
        DetailsReturning(KnownDetails(MovieFolder));
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleSearchResult([], SubtitleQuota.Unknown)));
        await using var host = CreateHost(library.Root, WritableProviderSettings());
        using var client = host.CreateClient();

        // act
        var response = await client.GetAsync(SearchRoute(KnownId, "en"), ct);
        var body = await response.Content.ReadAsStringAsync(ct);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK, body);
        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        root.GetProperty("candidates").GetArrayLength().ShouldBe(0);
        var outcome = root.GetProperty("providers").EnumerateArray()
            .Single(item => item.GetProperty("providerId").GetString()
                == OpenSubtitlesSubtitleProvider.ProviderName);
        outcome.GetProperty("state").GetString().ShouldBe("ok");
        outcome.GetProperty("reason").GetString().ShouldBe("empty");
    }

    [Fact]
    public async Task GetSearch_StreamProviderFailsAfterCollectingRows_KeepsTheRowsInItsSettledEvent()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var library = new TemporaryLibrary();
        library.WriteMoviePrimary(MovieFolder, PrimaryFileName);
        await File.WriteAllBytesAsync(
            Path.Combine(library.Root, MovieFolder, PrimaryFileName),
            new byte[MovieHash.MinimumEligibleLength],
            ct);
        DetailsReturning(KnownDetails(MovieFolder));
        var partial = CreateProviderStub();
        partial.ProviderId.Returns("partial-provider");
        partial.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => callInfo.Arg<SubtitleSearch>().MovieHash is not null
                ? Task.FromResult(new SubtitleSearchResult(
                    [
                        new SubtitleCandidate(901, "en", 5, true, "Heat.1995.1080p.REMUX-EXACT")
                        {
                            ExplicitHashMatch = true,
                        },
                    ],
                    SubtitleQuota.Unknown))
                : Task.FromException<SubtitleSearchResult>(new SubtitleProviderTimeoutException()));
        var other = SearchProvider("other-provider", 902, null);
        await using var host = CreateStreamHost(library.Root, Lookup(partial, other));
        using var client = host.CreateClient();
        using var request = StreamRequest(KnownId, "en");

        // act
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(ct));
        var events = new List<StreamEvent>();
        for (var index = 0; index < 2; index += 1)
        {
            events.Add(await ReadSseEventAsync(reader, ct));
        }

        var terminal = await ReadSseEventAsync(reader, ct);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        events.ShouldAllBe(item => item.Name == "providerSettled");
        terminal.Data.GetProperty("settledProviderCount").GetInt32().ShouldBe(2);
        var failed = events.Single(item => item.Data.GetProperty("provider")
            .GetProperty("providerId").GetString() == "partial-provider");
        failed.Data.GetProperty("provider").GetProperty("state").GetString().ShouldBe("timeout");
        failed.Data.GetProperty("provider").GetProperty("reason").GetString().ShouldBe("provider_timeout");
        var retained = failed.Data.GetProperty("candidates").EnumerateArray().ToArray();
        retained.Select(candidate => candidate.GetProperty("releaseName").GetString())
            .ShouldBe(["Heat.1995.1080p.REMUX-EXACT"]);
        retained.ShouldAllBe(candidate => candidate.GetProperty("hashMatch").GetBoolean());
        events.Single(item => item.Data.GetProperty("provider")
                .GetProperty("providerId").GetString() == "other-provider")
            .Data.GetProperty("provider").GetProperty("state").GetString().ShouldBe("ok");
    }

    [Fact]
    public async Task GetSearch_MergedCandidate_StaysSelectableByItsDisplayedId()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var library = new TemporaryLibrary();
        library.WriteMoviePrimary(MovieFolder, PrimaryFileName);
        await File.WriteAllBytesAsync(
            Path.Combine(library.Root, MovieFolder, PrimaryFileName),
            new byte[MovieHash.MinimumEligibleLength],
            ct);
        DetailsReturning(KnownDetails(MovieFolder));
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => Task.FromResult(
                callInfo.Arg<SubtitleSearch>().MovieHash is not null
                    ? new SubtitleSearchResult(
                        [
                            new SubtitleCandidate(1001, "en", 6, true, "Heat.1995.1080p.REMUX-EXACT")
                            {
                                ExplicitHashMatch = true,
                            },
                        ],
                        SubtitleQuota.Unknown)
                    : new SubtitleSearchResult(
                        [
                            new SubtitleCandidate(1001, "en", 800, false, "Heat.1995.1080p.WEB-BROAD"),
                            new SubtitleCandidate(1002, "en", 20, false, "Heat.1995.1080p.HDTV-BROAD"),
                        ],
                        SubtitleQuota.Unknown)));
        provider.DownloadAsync(Arg.Any<SubtitleCandidate>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleDownload(SidecarPayload(), SubtitleQuota.Unknown)));
        await using var host = CreateHost(library.Root, WritableProviderSettings());
        using var client = host.CreateClient();
        var candidates = await ReadCandidatesAsync(client, "en", ct);
        var displayed = candidates.Select(candidate => candidate.GetProperty("candidateId").GetString()
            .ShouldNotBeNull()).ToArray();

        // act
        var first = await client.PostAsync(DownloadRoute(KnownId), DownloadBody(displayed[0]), ct);
        var second = await client.PostAsync(DownloadRoute(KnownId), DownloadBody(displayed[1]), ct);

        // assert
        displayed.Length.ShouldBe(2);
        displayed.Distinct(StringComparer.Ordinal).Count().ShouldBe(2);
        first.StatusCode.ShouldBe(HttpStatusCode.Created);
        second.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task GetSearch_CallerCancellation_IsNotReportedAsAProviderTimeout()
    {
        // arrange
        using var library = new TemporaryLibrary();
        library.WriteMoviePrimary(MovieFolder, PrimaryFileName);
        DetailsReturning(KnownDetails(MovieFolder));
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(async callInfo =>
            {
                var cancellationToken = callInfo.Arg<CancellationToken>();
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                return new SubtitleSearchResult([], SubtitleQuota.Unknown);
            });
        await using var host = CreateHost(library.Root, WritableProviderSettings());
        using var client = host.CreateClient();
        using var cancellation = new CancellationTokenSource();

        // act
        var request = client.GetAsync(SearchRoute(KnownId, "en"), cancellation.Token);
        await cancellation.CancelAsync();
        var act = async () => await request;

        // assert
        await Should.ThrowAsync<OperationCanceledException>(act);
    }

    [Fact]
    public async Task GetSearch_ProviderHttpRateLimit_Returns429SearchRateLimitedEndToEnd()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var library = new TemporaryLibrary();
        library.WriteMoviePrimary(MovieFolder, PrimaryFileName);
        DetailsReturning(KnownDetails(MovieFolder));
        using var emulator = new OpenSubtitlesEmulator("unused-key");
        emulator.OverrideSearch(Response.Create().WithStatusCode(429).WithHeader("Retry-After", "12"));
        await using var host = CreateHost(
            library.Root,
            ProviderSettings(emulator.BaseUrl),
            providerStub: false);
        using var client = host.CreateClient();

        // act
        var response = await client.GetAsync(SearchRoute(KnownId, "en"), ct);

        // assert
        await AssertProblemAsync(response, HttpStatusCode.TooManyRequests, "search_rate_limited", library.Root);
        emulator.Api.LogEntries.Count.ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task PostDownload_SuccessfulCandidate_PublishesIntoSubsAndReturns201TrackAndQuota()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var library = new TemporaryLibrary();
        library.WriteMoviePrimary(MovieFolder, PrimaryFileName);
        DetailsReturning(KnownDetails(MovieFolder));
        var content = SidecarPayload();
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleSearchResult(
                [new SubtitleCandidate(101, "en", 4, false, "Heat.1995.1080p.BluRay-GROUP")],
                new SubtitleQuota(9, null))));
        provider.DownloadAsync(Arg.Any<SubtitleCandidate>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleDownload(content, new SubtitleQuota(8, null))));
        await using var host = CreateHost(library.Root, WritableProviderSettings());
        using var client = host.CreateClient();
        var candidateId = await IssueCandidateAsync(client);

        // act
        var response = await client.PostAsync(DownloadRoute(KnownId), DownloadBody(candidateId), ct);
        var body = await response.Content.ReadAsStringAsync(ct);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        AssertFrozenNoStore(response);
        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        root.EnumerateObject().Select(property => property.Name)
            .ShouldBe(["track", "quota"], ignoreOrder: true);
        var track = root.GetProperty("track");
        track.GetProperty("language").GetString().ShouldBe("en");
        track.GetProperty("label").GetString().ShouldBe("English");
        track.GetProperty("isDefault").GetBoolean().ShouldBeFalse();
        track.GetProperty("id").GetString().ShouldNotBeNullOrWhiteSpace();
        root.GetProperty("quota").GetProperty("remainingDownloads").GetInt32().ShouldBe(8);
        var published = Path.Combine(library.Root, MovieFolder, "Subs", "Heat.1995.1080p-en.srt");
        File.Exists(published).ShouldBeTrue();
        (await File.ReadAllBytesAsync(published, ct)).ShouldBe(DeclaredPayload(content));
        body.ShouldNotContain(library.Root);
        body.ShouldNotContain(SentinelKey);
    }

    [Fact]
    public async Task PostDownload_MalformedMovieId_Returns400FromBinding()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var library = new TemporaryLibrary();
        await using var host = CreateHost(library.Root, WritableProviderSettings());
        using var client = host.CreateClient();

        // act
        var response = await client.PostAsync(
            "/api/movies/0/subtitles/download",
            DownloadBody("0123456789abcdef0123456789abcdef"),
            ct);

        // assert
        var body = await response.Content.ReadAsStringAsync(ct);
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe(ProblemDetailsJson);
        using var document = JsonDocument.Parse(body);
        document.RootElement.GetProperty("traceId").GetString().ShouldNotBeNullOrWhiteSpace();
        body.ShouldNotContain(library.Root);
        await provider.DidNotReceiveWithAnyArgs().DownloadAsync(
            Arg.Any<SubtitleCandidate>(), TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task PostDownload_EmptyCandidateId_Returns422FromTheValidationDecorator(string candidateId)
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var library = new TemporaryLibrary();
        library.WriteMoviePrimary(MovieFolder, PrimaryFileName);
        DetailsReturning(KnownDetails(MovieFolder));
        await using var host = CreateHost(library.Root, WritableProviderSettings());
        using var client = host.CreateClient();

        // act
        var response = await client.PostAsync(DownloadRoute(KnownId), DownloadBody(candidateId), ct);

        // assert
        await AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, "invalid_request", library.Root);
        await provider.DidNotReceiveWithAnyArgs().DownloadAsync(
            Arg.Any<SubtitleCandidate>(), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task PostDownload_UnknownCandidateId_Returns400StaleCandidateBeforePaidCall()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var library = new TemporaryLibrary();
        library.WriteMoviePrimary(MovieFolder, PrimaryFileName);
        DetailsReturning(KnownDetails(MovieFolder));
        await using var host = CreateHost(library.Root, WritableProviderSettings());
        using var client = host.CreateClient();

        // act
        var response = await client.PostAsync(
            DownloadRoute(KnownId),
            DownloadBody("0123456789abcdef0123456789abcdef"),
            ct);

        // assert
        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "stale_candidate", library.Root);
        await provider.DidNotReceiveWithAnyArgs().DownloadAsync(
            Arg.Any<SubtitleCandidate>(), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task PostDownload_CandidateIssuedForAnotherMovie_Returns400StaleCandidate()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var library = new TemporaryLibrary();
        library.WriteMoviePrimary(MovieFolder, PrimaryFileName);
        DetailsReturning(KnownDetails(MovieFolder));
        await using var host = CreateHost(library.Root, WritableProviderSettings());
        using var client = host.CreateClient();
        var candidateId = IssueDirect(host, KnownId + 1);

        // act
        var response = await client.PostAsync(DownloadRoute(KnownId), DownloadBody(candidateId), ct);

        // assert
        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "stale_candidate", library.Root);
        await provider.DidNotReceiveWithAnyArgs().DownloadAsync(
            Arg.Any<SubtitleCandidate>(), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task PostDownload_MissingMovie_Returns404MovieNotFound()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var library = new TemporaryLibrary();
        catalog.GetDetailsAsync(Arg.Any<MovieId>(), Arg.Any<CancellationToken>()).Returns((MovieDetails?)null);
        await using var host = CreateHost(library.Root, WritableProviderSettings());
        using var client = host.CreateClient();

        // act
        var response = await client.PostAsync(DownloadRoute(KnownId), DownloadBody("0123456789abcdef0123456789abcdef"), ct);

        // assert
        await AssertProblemAsync(response, HttpStatusCode.NotFound, "movie_not_found", library.Root);
    }

    [Fact]
    public async Task PostDownload_ReadOnlyLibrary_Returns409ReadOnlyLibraryBeforeMissingProviderConfig()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var library = new TemporaryLibrary();
        library.WriteMoviePrimary(MovieFolder, PrimaryFileName);
        DetailsReturning(KnownDetails(MovieFolder));
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleSearchResult(
                [new SubtitleCandidate(101, "en", 4, false, "Heat.1995.1080p.BluRay-GROUP")],
                SubtitleQuota.Unknown)));
        var readOnlySettings = Preferences(ProviderSettings(), ["en"]);
        readOnlySettings[$"{SubtitlesOptions.SectionName}:{nameof(SubtitlesOptions.SaveEnabled)}"] = "false";
        await using var host = CreateHost(library.Root, readOnlySettings);
        using var client = host.CreateClient();
        var candidateId = await IssueCandidateAsync(client);

        // act
        var response = await client.PostAsync(DownloadRoute(KnownId), DownloadBody(candidateId), ct);

        // assert
        await AssertProblemAsync(response, HttpStatusCode.Conflict, "read_only_library", library.Root);
        await provider.DidNotReceiveWithAnyArgs().DownloadAsync(
            Arg.Any<SubtitleCandidate>(), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task PostDownload_MissingProviderConfiguration_Returns409ProviderNotConfigured()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var library = new TemporaryLibrary();
        library.WriteMoviePrimary(MovieFolder, PrimaryFileName);
        DetailsReturning(KnownDetails(MovieFolder));
        var writable = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            [$"{SubtitlesOptions.SectionName}:{nameof(SubtitlesOptions.SaveEnabled)}"] = "true",
            [$"{SubtitlesOptions.SectionName}:{nameof(SubtitlesOptions.PreferredLanguages)}:0"] = "en",
        };
        await using var host = CreateHost(library.Root, writable);
        using var client = host.CreateClient();
        var candidateId = IssueDirect(host);

        // act
        var response = await client.PostAsync(DownloadRoute(KnownId), DownloadBody(candidateId), ct);

        // assert
        await AssertProblemAsync(response, HttpStatusCode.Conflict, "provider_not_configured", library.Root);
        await provider.DidNotReceiveWithAnyArgs().DownloadAsync(
            Arg.Any<SubtitleCandidate>(), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task PostDownload_ContainmentRefusal_Returns403AccessDenied()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var library = new TemporaryLibrary();
        using var outside = new TemporaryLibrary();
        outside.WriteMoviePrimary(MovieFolder, PrimaryFileName);
        DetailsReturning(KnownDetails(outside.Root));
        await using var host = CreateHost(library.Root, WritableProviderSettings());
        using var client = host.CreateClient();
        var candidateId = IssueDirect(host);

        // act
        var response = await client.PostAsync(DownloadRoute(KnownId), DownloadBody(candidateId), ct);

        // assert
        await AssertProblemAsync(response, HttpStatusCode.Forbidden, "access_denied", outside.Root);
        await provider.DidNotReceiveWithAnyArgs().DownloadAsync(
            Arg.Any<SubtitleCandidate>(), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task PostDownload_KnownZeroQuota_Returns429DownloadQuotaExhaustedBeforePaidCall()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var library = new TemporaryLibrary();
        library.WriteMoviePrimary(MovieFolder, PrimaryFileName);
        DetailsReturning(KnownDetails(MovieFolder));
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleSearchResult(
                [new SubtitleCandidate(101, "en", 4, false, "Heat.1995.1080p.BluRay-GROUP")],
                new SubtitleQuota(0, new DateTimeOffset(2026, 3, 4, 5, 6, 7, TimeSpan.Zero)))));
        await using var host = CreateHost(library.Root, WritableProviderSettings());
        using var client = host.CreateClient();
        var candidateId = await IssueCandidateAsync(client);

        // act
        var response = await client.PostAsync(DownloadRoute(KnownId), DownloadBody(candidateId), ct);

        // assert
        await AssertProblemAsync(response, HttpStatusCode.TooManyRequests, "download_quota_exhausted", library.Root);
        var body = await response.Content.ReadAsStringAsync(ct);
        using var document = JsonDocument.Parse(body);
        var quota = document.RootElement.GetProperty("quota");
        quota.GetProperty("remainingDownloads").GetInt32().ShouldBe(0);
        quota.GetProperty("resetAtUtc").ValueKind.ShouldBe(JsonValueKind.String);
        await provider.DidNotReceiveWithAnyArgs().DownloadAsync(
            Arg.Any<SubtitleCandidate>(), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task PostDownload_ProviderFailure_Returns502ProviderUnavailable()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var library = new TemporaryLibrary();
        library.WriteMoviePrimary(MovieFolder, PrimaryFileName);
        DetailsReturning(KnownDetails(MovieFolder));
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleSearchResult(
                [new SubtitleCandidate(101, "en", 4, false, "Heat.1995.1080p.BluRay-GROUP")],
                SubtitleQuota.Unknown)));
        provider.DownloadAsync(Arg.Any<SubtitleCandidate>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<SubtitleDownload>(new SubtitleProviderFailureException("unusable download")));
        await using var host = CreateHost(library.Root, WritableProviderSettings());
        using var client = host.CreateClient();
        var candidateId = await IssueCandidateAsync(client);

        // act
        var response = await client.PostAsync(DownloadRoute(KnownId), DownloadBody(candidateId), ct);

        // assert
        await AssertProblemAsync(response, HttpStatusCode.BadGateway, "provider_unavailable", library.Root);
        SubsFiles(library.Root).ShouldBeEmpty();
    }

    [Fact]
    public async Task PostDownload_LinkHostOutsideTheAllowlist_Returns502ThenSearchReturns409ProviderNotConfigured()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var emulator = new OpenSubtitlesEmulator(
            SentinelKey,
            new OpenSubtitlesScenario
            {
                Subtitles = [new OpenSubtitlesSubtitle(101, "en", 4, "Heat.1995.1080p.BluRay-GROUP", "Movie", "Heat")],
            });
        using var library = new TemporaryLibrary();
        library.WriteMoviePrimary(MovieFolder, PrimaryFileName);
        DetailsReturning(KnownDetails(MovieFolder));
        emulator.OverrideDownload(Response.Create().WithStatusCode(200)
            .WithBody("{\"link\":\"https://localhost/download/token/subfile/101.srt\"}"));
        await using var isolatedFactory = new ApiHostFactory();
        await using var host = CreateHost(
            library.Root,
            WritableProviderSettings(baseUrl: emulator.BaseUrl),
            providerStub: false,
            hostFactory: isolatedFactory);
        using var client = host.CreateClient();
        var candidateId = await IssueCandidateAsync(client);
        var searchCallsBeforeDownload = CountPath(emulator.Api, OpenSubtitlesEmulator.SearchPath);

        // act
        var download = await client.PostAsync(DownloadRoute(KnownId), DownloadBody(candidateId), ct);
        var search = await client.GetAsync(SearchRoute(KnownId, "en"), ct);
        var repeatDownload = await client.PostAsync(DownloadRoute(KnownId), DownloadBody(candidateId), ct);

        // assert
        await AssertProblemAsync(download, HttpStatusCode.BadGateway, "provider_unavailable", library.Root);
        SubsFiles(library.Root).ShouldBeEmpty();
        await AssertProblemAsync(search, HttpStatusCode.Conflict, "provider_not_configured", library.Root);
        await AssertProblemAsync(repeatDownload, HttpStatusCode.Conflict, "provider_not_configured", library.Root);
        CountPath(emulator.Api, OpenSubtitlesEmulator.DownloadPath).ShouldBe(1);
        CountPath(emulator.Api, OpenSubtitlesEmulator.SearchPath).ShouldBe(searchCallsBeforeDownload);
        emulator.Links.LogEntries.Count.ShouldBe(0);
    }

    [Fact]
    public async Task Search_AfterARestartWithCorrectedSettings_ReturnsCandidates()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var emulator = new OpenSubtitlesEmulator(
            SentinelKey,
            new OpenSubtitlesScenario
            {
                Subtitles = [new OpenSubtitlesSubtitle(101, "en", 4, "Heat.1995.1080p.BluRay-GROUP", "Movie", "Heat")],
            });
        using var library = new TemporaryLibrary();
        library.WriteMoviePrimary(MovieFolder, PrimaryFileName);
        DetailsReturning(KnownDetails(MovieFolder));
        await using var restartedFactory = new ApiHostFactory();
        await using var host = CreateHost(
            library.Root,
            WritableProviderSettings(baseUrl: emulator.BaseUrl),
            providerStub: false,
            hostFactory: restartedFactory);
        using var client = host.CreateClient();

        // act
        var response = await client.GetAsync(SearchRoute(KnownId, "en"), ct);
        var body = await response.Content.ReadAsStringAsync(ct);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var document = JsonDocument.Parse(body);
        document.RootElement.GetProperty("candidates").GetArrayLength().ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task PostDownload_InvalidSrtPayload_Returns502AndWritesNothing()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var library = new TemporaryLibrary();
        library.WriteMoviePrimary(MovieFolder, PrimaryFileName);
        DetailsReturning(KnownDetails(MovieFolder));
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleSearchResult(
                [new SubtitleCandidate(101, "en", 4, false, "Heat.1995.1080p.BluRay-GROUP")],
                SubtitleQuota.Unknown)));
        provider.DownloadAsync(Arg.Any<SubtitleCandidate>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleDownload("<html>not a subtitle</html>"u8.ToArray(), SubtitleQuota.Unknown)));
        await using var host = CreateHost(library.Root, WritableProviderSettings());
        using var client = host.CreateClient();
        var candidateId = await IssueCandidateAsync(client);

        // act
        var response = await client.PostAsync(DownloadRoute(KnownId), DownloadBody(candidateId), ct);

        // assert
        await AssertProblemAsync(response, HttpStatusCode.BadGateway, "provider_unavailable", library.Root);
        SubsFiles(library.Root).ShouldBeEmpty();
    }

    [Fact]
    public async Task PostDownload_OversizePayload_Returns502BeforeStaging()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var library = new TemporaryLibrary();
        library.WriteMoviePrimary(MovieFolder, PrimaryFileName);
        DetailsReturning(KnownDetails(MovieFolder));
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleSearchResult(
                [new SubtitleCandidate(101, "en", 4, false, "Heat.1995.1080p.BluRay-GROUP")],
                SubtitleQuota.Unknown)));
        provider.DownloadAsync(Arg.Any<SubtitleCandidate>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleDownload(new byte[70000], SubtitleQuota.Unknown)));
        await using var host = CreateHost(library.Root, WritableProviderSettings());
        using var client = host.CreateClient();
        var candidateId = await IssueCandidateAsync(client);

        // act
        var response = await client.PostAsync(DownloadRoute(KnownId), DownloadBody(candidateId), ct);

        // assert
        await AssertProblemAsync(response, HttpStatusCode.BadGateway, "provider_unavailable", library.Root);
        SubsFiles(library.Root).ShouldBeEmpty();
    }

    [Fact]
    public async Task PostDownload_ProviderTimeout_Returns504ProviderTimeout()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var library = new TemporaryLibrary();
        library.WriteMoviePrimary(MovieFolder, PrimaryFileName);
        DetailsReturning(KnownDetails(MovieFolder));
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleSearchResult(
                [new SubtitleCandidate(101, "en", 4, false, "Heat.1995.1080p.BluRay-GROUP")],
                SubtitleQuota.Unknown)));
        provider.DownloadAsync(Arg.Any<SubtitleCandidate>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<SubtitleDownload>(new SubtitleProviderTimeoutException()));
        await using var host = CreateHost(library.Root, WritableProviderSettings());
        using var client = host.CreateClient();
        var candidateId = await IssueCandidateAsync(client);

        // act
        var response = await client.PostAsync(DownloadRoute(KnownId), DownloadBody(candidateId), ct);

        // assert
        await AssertProblemAsync(response, HttpStatusCode.GatewayTimeout, "provider_timeout", library.Root);
        SubsFiles(library.Root).ShouldBeEmpty();
    }

    [Fact]
    public async Task PostDownload_CollisionPublish_Returns201WithNextFreeParenFileName()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var library = new TemporaryLibrary();
        library.WriteMoviePrimary(MovieFolder, PrimaryFileName);
        var existing = SidecarPayload();
        library.WriteMovieFileForSubs(MovieFolder, "Heat.1995.1080p-en.srt", existing);
        DetailsReturning(KnownDetails(MovieFolder));
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleSearchResult(
                [new SubtitleCandidate(101, "en", 4, false, "Heat.1995.1080p.BluRay-GROUP")],
                SubtitleQuota.Unknown)));
        provider.DownloadAsync(Arg.Any<SubtitleCandidate>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleDownload(SidecarPayload(), SubtitleQuota.Unknown)));
        await using var host = CreateHost(library.Root, WritableProviderSettings());
        using var client = host.CreateClient();
        var candidateId = await IssueCandidateAsync(client);

        // act
        var response = await client.PostAsync(DownloadRoute(KnownId), DownloadBody(candidateId), ct);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var subs = Path.Combine(library.Root, MovieFolder, "Subs");
        Directory.GetFiles(subs, "*.srt").Select(Path.GetFileName).ShouldContain("Heat.1995.1080p-en(1).srt");
        (await File.ReadAllBytesAsync(Path.Combine(subs, "Heat.1995.1080p-en.srt"), ct)).ShouldBe(existing);
        Directory.GetFiles(subs, ".*").ShouldBeEmpty();
    }

    [Fact]
    public async Task PostDownload_SuccessfulTrack_IsPersistedInTheLocalTrackList()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var library = new TemporaryLibrary();
        library.WriteMoviePrimary(MovieFolder, PrimaryFileName);
        DetailsReturning(KnownDetails(MovieFolder));
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleSearchResult(
                [new SubtitleCandidate(101, "en", 4, false, "Heat.1995.1080p.BluRay-GROUP")],
                SubtitleQuota.Unknown)));
        provider.DownloadAsync(Arg.Any<SubtitleCandidate>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleDownload(SidecarPayload(), SubtitleQuota.Unknown)));
        await using var host = CreateHost(library.Root, WritableProviderSettings());
        using var client = host.CreateClient();
        var candidateId = await IssueCandidateAsync(client);

        // act
        var post = await client.PostAsync(DownloadRoute(KnownId), DownloadBody(candidateId), ct);
        var list = await client.GetAsync(
            string.Create(CultureInfo.InvariantCulture, $"/api/movies/{KnownId}/subtitles"),
            ct);

        // assert
        post.StatusCode.ShouldBe(HttpStatusCode.Created);
        list.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var posted = JsonDocument.Parse(await post.Content.ReadAsStringAsync(ct));
        var postedId = posted.RootElement.GetProperty("track").GetProperty("id").GetString()
            .ShouldNotBeNull();
        using var listed = JsonDocument.Parse(await list.Content.ReadAsStringAsync(ct));
        listed.RootElement.EnumerateArray()
            .Select(track => track.GetProperty("id").GetString())
            .ShouldContain(postedId);
    }

    [Fact]
    public async Task PostDownload_ThreeDownloadsForOneLanguage_PublishThreeDistinctFilesAndTracks()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var library = new TemporaryLibrary();
        library.WriteMoviePrimary(MovieFolder, PrimaryFileName);
        DetailsReturning(KnownDetails(MovieFolder));
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleSearchResult(
                [
                    new SubtitleCandidate(101, "en", 4, false, "Heat.1995.1080p.BluRay-GROUP"),
                    new SubtitleCandidate(202, "en", 4, false, "Heat.1995.1080p.WEB-GROUP"),
                    new SubtitleCandidate(303, "en", 4, false, "Heat.1995.1080p.HDTV-GROUP"),
                ],
                new SubtitleQuota(12, null))));
        provider.DownloadAsync(Arg.Any<SubtitleCandidate>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleDownload(SidecarPayload(), new SubtitleQuota(9, null))));
        await using var host = CreateHost(library.Root, WritableProviderSettings());
        using var client = host.CreateClient();
        using var search = await client.GetAsync(SearchRoute(KnownId, "en"), ct);
        search.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var searchDocument = JsonDocument.Parse(
            await search.Content.ReadAsStringAsync(ct));
        var candidateIds = searchDocument.RootElement.GetProperty("candidates").EnumerateArray()
            .Select(candidate => candidate.GetProperty("candidateId").GetString().ShouldNotBeNull())
            .ToArray();
        candidateIds.Distinct().Count().ShouldBe(3);

        // act
        var trackIds = new List<string>();
        foreach (var candidateId in candidateIds)
        {
            using var response = await client.PostAsync(
                DownloadRoute(KnownId), DownloadBody(candidateId), ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            response.StatusCode.ShouldBe(HttpStatusCode.Created, body);
            using var document = JsonDocument.Parse(body);
            var track = document.RootElement.GetProperty("track");
            track.GetProperty("language").GetString().ShouldBe("en");
            trackIds.Add(track.GetProperty("id").GetString().ShouldNotBeNull());
        }

        // assert
        trackIds.Distinct().Count().ShouldBe(3);
        var subs = Path.Combine(library.Root, MovieFolder, "Subs");
        var expectedFiles = new[]
        {
            "Heat.1995.1080p-en.srt",
            "Heat.1995.1080p-en(1).srt",
            "Heat.1995.1080p-en(2).srt",
        }.OrderBy(name => name, StringComparer.Ordinal).ToArray();
        var published = Directory.GetFiles(subs, "*.srt")
            .Select(path => Path.GetFileName(path).ShouldNotBeNull())
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();
        published.ShouldBe(expectedFiles);
        foreach (var file in published)
        {
            (await File.ReadAllBytesAsync(Path.Combine(subs, file), ct)).ShouldBe(DeclaredSidecarPayload());
        }

        using var list = await client.GetAsync(
            string.Create(CultureInfo.InvariantCulture, $"/api/movies/{KnownId}/subtitles"),
            ct);
        list.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var listDocument = JsonDocument.Parse(await list.Content.ReadAsStringAsync(ct));
        var listedIds = listDocument.RootElement.EnumerateArray()
            .Select(track => track.GetProperty("id").GetString())
            .ToArray();
        listedIds.Length.ShouldBe(3);
        listedIds.Distinct().Count().ShouldBe(3);
        trackIds.All(id => listedIds.Contains(id)).ShouldBeTrue();
    }

    [Fact]
    public async Task PostDownload_KnownProvenance_ProjectsProviderAndReleaseAndKeepsDiscoveryLabel()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        const int movieId = 55301;
        using var library = new TemporaryLibrary();
        library.WriteMoviePrimary(MovieFolder, PrimaryFileName);
        DetailsReturningFor(movieId, MovieFolder);
        StubSearchAndDownload("Heat.1995.1080p.BluRay-GROUP");
        await using var host = CreateHost(library.Root, WritableProviderSettings());
        using var client = host.CreateClient();
        var candidateId = await IssueCandidateAsync(client, movieId);

        // act
        using var posted = await client.PostAsync(DownloadRoute(movieId), DownloadBody(candidateId), ct);
        var postedBody = await posted.Content.ReadAsStringAsync(ct);
        using var listed = await client.GetAsync(ListRoute(movieId), ct);
        var listedBody = await listed.Content.ReadAsStringAsync(ct);

        // assert
        posted.StatusCode.ShouldBe(HttpStatusCode.Created, postedBody);
        using var postedDocument = JsonDocument.Parse(postedBody);
        var postedTrack = postedDocument.RootElement.GetProperty("track");
        AssertNullableString(postedTrack, "provider", OpenSubtitlesSubtitleProvider.ProviderName);
        AssertNullableString(postedTrack, "releaseName", "Heat.1995.1080p.BluRay-GROUP");
        postedTrack.GetProperty("label").GetString().ShouldBe("English");
        postedTrack.GetProperty("language").GetString().ShouldBe("en");
        listed.StatusCode.ShouldBe(HttpStatusCode.OK, listedBody);
        using var listedDocument = JsonDocument.Parse(listedBody);
        var listedTrack = TrackById(
            listedDocument.RootElement,
            postedTrack.GetProperty("id").GetString().ShouldNotBeNull());
        AssertNullableString(listedTrack, "provider", OpenSubtitlesSubtitleProvider.ProviderName);
        AssertNullableString(listedTrack, "releaseName", "Heat.1995.1080p.BluRay-GROUP");
        listedTrack.GetProperty("label").GetString().ShouldBe("English");
        listedTrack.GetProperty("language").GetString().ShouldBe("en");
    }

    [Fact]
    public async Task PostDownload_FailedProvenanceWrite_SerializesExplicitNullsOnDownloadAndList()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        const int movieId = 55302;
        using var library = new TemporaryLibrary();
        library.WriteMoviePrimary(MovieFolder, PrimaryFileName);
        DetailsReturningFor(movieId, MovieFolder);
        StubSearchAndDownload("Heat.1995.1080p.BluRay-GROUP");
        var brokenStore = Substitute.For<ISubtitleDownloadRecordStore>();
        brokenStore.UpsertAsync(Arg.Any<SubtitleDownloadProvenance>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new InvalidOperationException("provenance unavailable")));
        brokenStore.ReadByMovieAsync(Arg.Any<MovieId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<SubtitleDownloadProvenance>>([]));
        await using var host = CreateHost(
            library.Root,
            WritableProviderSettings(),
            downloadRecordStore: brokenStore);
        using var client = host.CreateClient();
        var candidateId = await IssueCandidateAsync(client, movieId);

        // act
        using var posted = await client.PostAsync(DownloadRoute(movieId), DownloadBody(candidateId), ct);
        var postedBody = await posted.Content.ReadAsStringAsync(ct);
        using var listed = await client.GetAsync(ListRoute(movieId), ct);
        var listedBody = await listed.Content.ReadAsStringAsync(ct);

        // assert
        posted.StatusCode.ShouldBe(HttpStatusCode.Created, postedBody);
        File.Exists(Path.Combine(library.Root, MovieFolder, "Subs", "Heat.1995.1080p-en.srt"))
            .ShouldBeTrue();
        using var postedDocument = JsonDocument.Parse(postedBody);
        var postedTrack = postedDocument.RootElement.GetProperty("track");
        AssertNullableString(postedTrack, "provider", null);
        AssertNullableString(postedTrack, "releaseName", null);
        postedTrack.GetProperty("label").GetString().ShouldBe("English");
        listed.StatusCode.ShouldBe(HttpStatusCode.OK, listedBody);
        using var listedDocument = JsonDocument.Parse(listedBody);
        var listedTrack = TrackById(
            listedDocument.RootElement,
            postedTrack.GetProperty("id").GetString().ShouldNotBeNull());
        AssertNullableString(listedTrack, "provider", null);
        AssertNullableString(listedTrack, "releaseName", null);
        listedTrack.GetProperty("label").GetString().ShouldBe("English");
    }

    [Fact]
    public async Task PostDownload_UnknownReleaseName_KeepsTheKnownProviderWithNullRelease()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        const int movieId = 55309;
        using var library = new TemporaryLibrary();
        library.WriteMoviePrimary(MovieFolder, PrimaryFileName);
        DetailsReturningFor(movieId, MovieFolder);
        StubSearchAndDownload(releaseName: null);
        await using var host = CreateHost(library.Root, WritableProviderSettings());
        using var client = host.CreateClient();
        var candidateId = await IssueCandidateAsync(client, movieId);

        // act
        using var posted = await client.PostAsync(DownloadRoute(movieId), DownloadBody(candidateId), ct);

        // assert
        var body = await posted.Content.ReadAsStringAsync(ct);
        posted.StatusCode.ShouldBe(HttpStatusCode.Created, body);
        using var document = JsonDocument.Parse(body);
        var track = document.RootElement.GetProperty("track");
        AssertNullableString(track, "provider", OpenSubtitlesSubtitleProvider.ProviderName);
        AssertNullableString(track, "releaseName", null);
    }

    [Fact]
    public async Task List_PartialProvenance_ProjectsProviderAndReleaseIndependently()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        const int movieId = 55303;
        using var library = new TemporaryLibrary();
        library.WriteMoviePrimary(MovieFolder, PrimaryFileName);
        library.WriteMovieFileForSubs(MovieFolder, "Heat.1995.1080p-en.srt", SidecarPayload());
        library.WriteMovieFileForSubs(MovieFolder, "Heat.1995.1080p-en(1).srt", SidecarPayload());
        DetailsReturningFor(movieId, MovieFolder);
        await using var host = CreateHost(library.Root, ProviderSettings());
        await SeedProvenanceAsync(
            host, movieId, "Subs/Heat.1995.1080p-en.srt", "known-provider", releaseName: null);
        await SeedProvenanceAsync(
            host, movieId, "Subs/Heat.1995.1080p-en(1).srt", "   ", "Known release");
        using var client = host.CreateClient();

        // act
        using var listed = await client.GetAsync(ListRoute(movieId), ct);

        // assert
        var body = await listed.Content.ReadAsStringAsync(ct);
        listed.StatusCode.ShouldBe(HttpStatusCode.OK, body);
        using var document = JsonDocument.Parse(body);
        var tracks = document.RootElement.EnumerateArray().ToArray();
        tracks.Length.ShouldBe(2);
        var withProviderOnly = TrackByPath(tracks, movieId, "Subs/Heat.1995.1080p-en.srt");
        AssertNullableString(withProviderOnly, "provider", "known-provider");
        AssertNullableString(withProviderOnly, "releaseName", null);
        var withReleaseOnly = TrackByPath(tracks, movieId, "Subs/Heat.1995.1080p-en(1).srt");
        AssertNullableString(withReleaseOnly, "provider", null);
        AssertNullableString(withReleaseOnly, "releaseName", "Known release");
    }

    [Fact]
    public async Task List_TwoProviderEnglishDownloads_KeepDistinctProviderAndRelease()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        const int movieId = 55304;
        using var library = new TemporaryLibrary();
        library.WriteMoviePrimary(MovieFolder, PrimaryFileName);
        library.WriteMovieFileForSubs(MovieFolder, "Heat.1995.1080p-en.srt", SidecarPayload());
        DetailsReturningFor(movieId, MovieFolder);
        var alpha = StubProvider("Alpha");
        var beta = StubProvider("Beta");
        await using var host = CreateHost(library.Root, TwoProviderSettings(), providers: [alpha, beta]);
        using var client = host.CreateClient();
        var binder = host.Services.GetRequiredService<SubtitleCandidateBinder>();
        var alphaToken = IssueForProvider(binder, movieId, "Alpha", "Heat.1995.1080p-Alpha-GROUP");
        var betaToken = IssueForProvider(binder, movieId, "Beta", "Heat.1995.1080p-Beta-GROUP");

        // act
        using var alphaDownload = await client.PostAsync(DownloadRoute(movieId), DownloadBody(alphaToken), ct);
        using var betaDownload = await client.PostAsync(DownloadRoute(movieId), DownloadBody(betaToken), ct);
        using var listed = await client.GetAsync(ListRoute(movieId), ct);

        // assert
        var alphaBody = await alphaDownload.Content.ReadAsStringAsync(ct);
        var betaBody = await betaDownload.Content.ReadAsStringAsync(ct);
        var listBody = await listed.Content.ReadAsStringAsync(ct);
        alphaDownload.StatusCode.ShouldBe(HttpStatusCode.Created, alphaBody);
        betaDownload.StatusCode.ShouldBe(HttpStatusCode.Created, betaBody);
        listed.StatusCode.ShouldBe(HttpStatusCode.OK, listBody);
        using var alphaDocument = JsonDocument.Parse(alphaBody);
        using var betaDocument = JsonDocument.Parse(betaBody);
        using var listDocument = JsonDocument.Parse(listBody);
        var alphaTrack = alphaDocument.RootElement.GetProperty("track");
        var betaTrack = betaDocument.RootElement.GetProperty("track");
        AssertNullableString(alphaTrack, "provider", "Alpha");
        AssertNullableString(alphaTrack, "releaseName", "Heat.1995.1080p-Alpha-GROUP");
        AssertNullableString(betaTrack, "provider", "Beta");
        AssertNullableString(betaTrack, "releaseName", "Heat.1995.1080p-Beta-GROUP");
        var tracks = listDocument.RootElement.EnumerateArray().ToArray();
        tracks.Length.ShouldBe(3);
        tracks.ShouldAllBe(track => track.GetProperty("language").GetString() == "en");
        var listedAlpha = TrackById(tracks, alphaTrack.GetProperty("id").GetString().ShouldNotBeNull());
        var listedBeta = TrackById(tracks, betaTrack.GetProperty("id").GetString().ShouldNotBeNull());
        AssertNullableString(listedAlpha, "provider", "Alpha");
        AssertNullableString(listedAlpha, "releaseName", "Heat.1995.1080p-Alpha-GROUP");
        AssertNullableString(listedBeta, "provider", "Beta");
        AssertNullableString(listedBeta, "releaseName", "Heat.1995.1080p-Beta-GROUP");
    }

    [Fact]
    public async Task List_HandAddedFilmEnSrt_KeepsTheDiscoveryLabelWithNullProvenance()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        const int movieId = 55305;
        using var library = new TemporaryLibrary();
        library.WriteMoviePrimary("Film (2024)", "Film.mkv");
        library.WriteMovieFileForSubs("Film (2024)", "Film.en.srt", SidecarPayload());
        DetailsReturningFor(movieId, "Film (2024)");
        await using var host = CreateHost(library.Root, ProviderSettings());
        using var client = host.CreateClient();

        // act
        using var listed = await client.GetAsync(ListRoute(movieId), ct);

        // assert
        var body = await listed.Content.ReadAsStringAsync(ct);
        listed.StatusCode.ShouldBe(HttpStatusCode.OK, body);
        using var document = JsonDocument.Parse(body);
        var tracks = document.RootElement.EnumerateArray().ToArray();
        tracks.Length.ShouldBe(1);
        tracks[0].GetProperty("label").GetString().ShouldBe("English");
        AssertNullableString(tracks[0], "provider", null);
        AssertNullableString(tracks[0], "releaseName", null);
    }

    [Fact]
    public async Task List_DeletedFile_IsOmittedWhileItsProvenanceRowRemains()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        const int movieId = 55306;
        using var library = new TemporaryLibrary();
        library.WriteMoviePrimary(MovieFolder, PrimaryFileName);
        DetailsReturningFor(movieId, MovieFolder);
        StubSearchAndDownload("Heat.1995.1080p.BluRay-GROUP");
        await using var host = CreateHost(library.Root, WritableProviderSettings());
        using var client = host.CreateClient();
        var candidateId = await IssueCandidateAsync(client, movieId);
        using var posted = await client.PostAsync(DownloadRoute(movieId), DownloadBody(candidateId), ct);
        var postedBody = await posted.Content.ReadAsStringAsync(ct);
        posted.StatusCode.ShouldBe(HttpStatusCode.Created, postedBody);
        using var postedDocument = JsonDocument.Parse(postedBody);
        var trackId = postedDocument.RootElement.GetProperty("track").GetProperty("id").GetString()
            .ShouldNotBeNull();
        File.Delete(Path.Combine(library.Root, MovieFolder, "Subs", "Heat.1995.1080p-en.srt"));

        // act
        using var listed = await client.GetAsync(ListRoute(movieId), ct);

        // assert
        var body = await listed.Content.ReadAsStringAsync(ct);
        listed.StatusCode.ShouldBe(HttpStatusCode.OK, body);
        using var document = JsonDocument.Parse(body);
        document.RootElement.EnumerateArray()
            .ShouldAllBe(track => track.GetProperty("id").GetString() != trackId);
        using var scope = host.Services.CreateScope();
        var rows = await scope.ServiceProvider.GetRequiredService<ISubtitleDownloadRecordStore>()
            .ReadByMovieAsync(new MovieId(movieId), ct);
        rows.Count.ShouldBe(1);
    }

    [Fact]
    public async Task PostDownload_ReusedPath_ReplacesTheProvenanceOnDownloadAndList()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        const int movieId = 55307;
        using var library = new TemporaryLibrary();
        library.WriteMoviePrimary(MovieFolder, PrimaryFileName);
        DetailsReturningFor(movieId, MovieFolder);
        await using var host = CreateHost(library.Root, WritableProviderSettings());
        using var client = host.CreateClient();

        StubSearchAndDownload("Heat.1995.1080p-Old-GROUP");
        var oldToken = await IssueCandidateAsync(client, movieId);
        using var oldDownload = await client.PostAsync(DownloadRoute(movieId), DownloadBody(oldToken), ct);
        var oldBody = await oldDownload.Content.ReadAsStringAsync(ct);
        oldDownload.StatusCode.ShouldBe(HttpStatusCode.Created, oldBody);
        using var oldDocument = JsonDocument.Parse(oldBody);
        var oldTrack = oldDocument.RootElement.GetProperty("track");
        AssertNullableString(oldTrack, "releaseName", "Heat.1995.1080p-Old-GROUP");
        File.Delete(Path.Combine(library.Root, MovieFolder, "Subs", "Heat.1995.1080p-en.srt"));

        StubSearchAndDownload("Heat.1995.1080p-New-GROUP");
        var newToken = await IssueCandidateAsync(client, movieId);

        // act
        using var newDownload = await client.PostAsync(DownloadRoute(movieId), DownloadBody(newToken), ct);
        using var listed = await client.GetAsync(ListRoute(movieId), ct);

        // assert
        var newBody = await newDownload.Content.ReadAsStringAsync(ct);
        var listBody = await listed.Content.ReadAsStringAsync(ct);
        newDownload.StatusCode.ShouldBe(HttpStatusCode.Created, newBody);
        listed.StatusCode.ShouldBe(HttpStatusCode.OK, listBody);
        using var newDocument = JsonDocument.Parse(newBody);
        using var listDocument = JsonDocument.Parse(listBody);
        var newTrack = newDocument.RootElement.GetProperty("track");
        newTrack.GetProperty("id").GetString().ShouldBe(oldTrack.GetProperty("id").GetString());
        AssertNullableString(newTrack, "provider", OpenSubtitlesSubtitleProvider.ProviderName);
        AssertNullableString(newTrack, "releaseName", "Heat.1995.1080p-New-GROUP");
        var listedTrack = TrackById(
            listDocument.RootElement,
            newTrack.GetProperty("id").GetString().ShouldNotBeNull());
        AssertNullableString(listedTrack, "provider", OpenSubtitlesSubtitleProvider.ProviderName);
        AssertNullableString(listedTrack, "releaseName", "Heat.1995.1080p-New-GROUP");
    }

    [Fact]
    public async Task SubsDownloadThenList_ReturnsTheSameTrackIdAndProvenance()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        const int movieId = 55308;
        using var library = new TemporaryLibrary();
        library.WriteMoviePrimary(MovieFolder, PrimaryFileName);
        DetailsReturningFor(movieId, MovieFolder);
        StubSearchAndDownload("Heat.1995.1080p-Subs-GROUP");
        await using var host = CreateHost(library.Root, WritableProviderSettings());
        using var client = host.CreateClient();
        var candidateId = await IssueCandidateAsync(client, movieId);

        // act
        using var posted = await client.PostAsync(DownloadRoute(movieId), DownloadBody(candidateId), ct);
        using var listed = await client.GetAsync(ListRoute(movieId), ct);

        // assert
        var postedBody = await posted.Content.ReadAsStringAsync(ct);
        var listBody = await listed.Content.ReadAsStringAsync(ct);
        posted.StatusCode.ShouldBe(HttpStatusCode.Created, postedBody);
        listed.StatusCode.ShouldBe(HttpStatusCode.OK, listBody);
        File.Exists(Path.Combine(library.Root, MovieFolder, "Subs", "Heat.1995.1080p-en.srt"))
            .ShouldBeTrue();
        using var postedDocument = JsonDocument.Parse(postedBody);
        using var listDocument = JsonDocument.Parse(listBody);
        var postedTrack = postedDocument.RootElement.GetProperty("track");
        var listedTrack = TrackById(
            listDocument.RootElement,
            postedTrack.GetProperty("id").GetString().ShouldNotBeNull());
        AssertNullableString(listedTrack, "provider", OpenSubtitlesSubtitleProvider.ProviderName);
        AssertNullableString(listedTrack, "releaseName", "Heat.1995.1080p-Subs-GROUP");
        listedTrack.GetProperty("label").GetString().ShouldBe(postedTrack.GetProperty("label").GetString());
        listedTrack.GetProperty("id").GetString().ShouldBe(postedTrack.GetProperty("id").GetString());
    }

    [Fact]
    public async Task PostDownload_CallerCancellation_CleansStagingAndIsNotAGatewayTimeout()
    {
        // arrange
        using var library = new TemporaryLibrary();
        library.WriteMoviePrimary(MovieFolder, PrimaryFileName);
        DetailsReturning(KnownDetails(MovieFolder));
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleSearchResult(
                [new SubtitleCandidate(101, "en", 4, false, "Heat.1995.1080p.BluRay-GROUP")],
                SubtitleQuota.Unknown)));
        provider.DownloadAsync(Arg.Any<SubtitleCandidate>(), Arg.Any<CancellationToken>())
            .Returns(async callInfo =>
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, callInfo.Arg<CancellationToken>());
                return new SubtitleDownload(SidecarPayload(), SubtitleQuota.Unknown);
            });
        await using var host = CreateHost(library.Root, WritableProviderSettings());
        using var client = host.CreateClient();
        var candidateId = await IssueCandidateAsync(client);
        using var cancellation = new CancellationTokenSource();

        // act
        var request = client.PostAsync(DownloadRoute(KnownId), DownloadBody(candidateId), cancellation.Token);
        await cancellation.CancelAsync();
        HttpStatusCode? observed;
        try
        {
            using var response = await request;
            observed = response.StatusCode;
        }
        catch (OperationCanceledException)
        {
            observed = null;
        }

        // assert
        observed.ShouldNotBe(HttpStatusCode.GatewayTimeout);
        SubsFiles(library.Root).ShouldBeEmpty();
    }

    [Fact]
    public async Task GetSearch_StreamWithTwoProviders_FirstSettlementArrivesBeforeTheSecondAndTerminalFollows()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var library = new TemporaryLibrary();
        library.WriteMoviePrimary(MovieFolder, PrimaryFileName);
        DetailsReturning(KnownDetails(MovieFolder));
        var slowRelease = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var fast = SearchProvider("fast-provider", 101, gate: null);
        var slow = SearchProvider("slow-provider", 202, gate: slowRelease);
        await using var host = CreateStreamHost(library.Root, Lookup(fast, slow));
        using var client = host.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, SearchRoute(KnownId, "en"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(SseMediaType));

        // act
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(ct));
        var firstEvent = await ReadSseEventAsync(reader, ct);
        var slowSettledBeforeRelease = slowRelease.Task.IsCompleted;
        slowRelease.TrySetResult();
        var secondEvent = await ReadSseEventAsync(reader, ct);
        var terminal = await ReadSseEventAsync(reader, ct);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe(SseMediaType);
        response.Headers.GetValues("Vary").ShouldContain("Accept");
        AssertFrozenNoStore(response);
        slowSettledBeforeRelease.ShouldBeFalse();
        firstEvent.Name.ShouldBe("providerSettled");
        secondEvent.Name.ShouldBe("providerSettled");
        terminal.Name.ShouldBe("searchCompleted");
        terminal.Data.GetProperty("settledProviderCount").GetInt32().ShouldBe(2);
        var events = new[] { firstEvent, secondEvent };
        events.Select(item => item.Data.GetProperty("provider").GetProperty("providerId").GetString())
            .ShouldBe(["fast-provider", "slow-provider"]);
        events.ShouldAllBe(item =>
            item.Data.GetProperty("provider").GetProperty("state").GetString() == "ok"
            && item.Data.GetProperty("candidates").GetArrayLength() == 1
            && item.Data.GetProperty("candidates")[0].GetProperty("hashMatch").ValueKind == JsonValueKind.False
            && item.Data.GetProperty("downloadAvailability").GetProperty("enabled").GetBoolean());
    }

    [Fact]
    public async Task GetSearch_RefusedEventStreamWithJsonAccepted_ReturnsTheJsonEnvelope()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var library = new TemporaryLibrary();
        library.WriteMoviePrimary(MovieFolder, PrimaryFileName);
        DetailsReturning(KnownDetails(MovieFolder));
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleSearchResult(
                [new SubtitleCandidate(101, "en", 4, false, "Heat.1995.1080p.BluRay-GROUP")],
                SubtitleQuota.Unknown)));
        await using var host = CreateHost(library.Root, WritableProviderSettings());
        using var client = host.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, SearchRoute(KnownId, "en"));
        request.Headers.TryAddWithoutValidation("Accept", "application/json, text/event-stream;q=0");

        // act
        using var response = await client.SendAsync(request, ct);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe("application/json");
        response.Headers.GetValues("Vary").ShouldContain("Accept");
    }

    [Fact]
    public async Task GetSearch_StreamAllUnusableProviders_ReturnsJsonConflictBeforeOpeningAStream()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var library = new TemporaryLibrary();
        library.WriteMoviePrimary(MovieFolder, PrimaryFileName);
        DetailsReturning(KnownDetails(MovieFolder));
        var configuredProvider = SearchProvider("off-provider", 101, gate: null);
        var lookup = new SubtitleProviderLookup(
            [configuredProvider],
            [new SubtitleProviderConfiguration(
                configuredProvider.ProviderId,
                Enabled: false,
                Configured: true,
                UnsafeBaseUrl: false,
                configuredProvider.DeclaredCapabilities,
                TimeSpan.Zero)],
            [],
            TimeProvider.System,
            NullLogger<SubtitleProviderLookup>.Instance);
        await using var host = CreateStreamHost(library.Root, lookup);
        using var client = host.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, SearchRoute(KnownId, "en"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(SseMediaType));

        // act
        using var response = await client.SendAsync(request, ct);

        // assert
        await AssertProblemAsync(response, HttpStatusCode.Conflict, "provider_not_configured", library.Root);
        response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe(ProblemDetailsJson);
        await configuredProvider.DidNotReceiveWithAnyArgs().SearchAsync(
            Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("xx-YY", HttpStatusCode.BadRequest)]
    [InlineData("", HttpStatusCode.UnprocessableEntity)]
    public async Task GetSearch_StreamPreStreamValidationFailures_ReturnTheLegacyJsonProblems(
        string language,
        HttpStatusCode expectedStatus)
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var library = new TemporaryLibrary();
        library.WriteMoviePrimary(MovieFolder, PrimaryFileName);
        DetailsReturning(KnownDetails(MovieFolder));
        var configuredProvider = SearchProvider("fast-provider", 101, gate: null);
        await using var host = CreateStreamHost(library.Root, Lookup(configuredProvider));
        using var client = host.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, SearchRoute(KnownId, language));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(SseMediaType));

        // act
        using var response = await client.SendAsync(request, ct);

        // assert
        await AssertProblemAsync(response, expectedStatus, "invalid_request", library.Root);
        await configuredProvider.DidNotReceiveWithAnyArgs().SearchAsync(
            Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetSearch_StreamMissingMovie_ReturnsJsonNotFoundBeforeOpeningAStream()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var library = new TemporaryLibrary();
        catalog.GetDetailsAsync(Arg.Any<MovieId>(), Arg.Any<CancellationToken>()).Returns((MovieDetails?)null);
        await using var host = CreateStreamHost(library.Root, Lookup(SearchProvider("fast-provider", 101, null)));
        using var client = host.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, SearchRoute(KnownId, "en"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(SseMediaType));

        // act
        using var response = await client.SendAsync(request, ct);

        // assert
        await AssertProblemAsync(response, HttpStatusCode.NotFound, "movie_not_found", library.Root);
    }

    [Fact]
    public async Task GetSearch_StreamMixedSnapshot_EmitsEveryProviderAndCountsOnlyTheSnapshot()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var library = new TemporaryLibrary();
        library.WriteMoviePrimary(MovieFolder, PrimaryFileName);
        DetailsReturning(KnownDetails(MovieFolder));
        var first = SearchProvider("fast-provider", 101, null);
        var second = SearchProvider("other-provider", 202, null);
        var off = SearchProvider("off-provider", 303, null);
        var lookup = new SubtitleProviderLookup(
            [first, second, off],
            [
                SubtitleProviderConfiguration.Usable(first.ProviderId, first.DeclaredCapabilities, TimeSpan.Zero),
                SubtitleProviderConfiguration.Usable(second.ProviderId, second.DeclaredCapabilities, TimeSpan.Zero),
                new SubtitleProviderConfiguration(
                    off.ProviderId,
                    Enabled: false,
                    Configured: true,
                    UnsafeBaseUrl: false,
                    off.DeclaredCapabilities,
                    TimeSpan.Zero),
            ],
            [],
            TimeProvider.System,
            NullLogger<SubtitleProviderLookup>.Instance);
        await using var host = CreateStreamHost(library.Root, lookup);
        using var client = host.CreateClient();
        using var request = StreamRequest(KnownId, "en");

        // act
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(ct));
        var events = new List<StreamEvent>();
        for (var index = 0; index < 3; index += 1)
        {
            events.Add(await ReadSseEventAsync(reader, ct));
        }

        var terminal = await ReadSseEventAsync(reader, ct);

        // assert
        events.ShouldAllBe(item => item.Name == "providerSettled");
        events.Select(item => item.Data.GetProperty("provider").GetProperty("providerId").GetString())
            .ShouldBe(["fast-provider", "other-provider", "off-provider"]);
        events[2].Data.GetProperty("provider").GetProperty("state").GetString().ShouldBe("off");
        events[2].Data.GetProperty("candidates").GetArrayLength().ShouldBe(0);
        terminal.Data.GetProperty("settledProviderCount").GetInt32().ShouldBe(3);
    }

    [Fact]
    public async Task GetSearch_StreamReadOnlyLibrary_RepeatsTheSameAvailabilityOnEverySettledEvent()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var library = new TemporaryLibrary();
        library.WriteMoviePrimary(MovieFolder, PrimaryFileName);
        DetailsReturning(KnownDetails(MovieFolder));
        var settings = WritableProviderSettings();
        settings[$"{SubtitlesOptions.SectionName}:{nameof(SubtitlesOptions.SaveEnabled)}"] = "false";
        await using var host = CreateStreamHost(
            library.Root,
            Lookup(SearchProvider("first", 101, null), SearchProvider("second", 202, null)),
            settings);
        using var client = host.CreateClient();
        using var request = StreamRequest(KnownId, "en");

        // act
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(ct));
        var first = await ReadSseEventAsync(reader, ct);
        var second = await ReadSseEventAsync(reader, ct);

        // assert
        first.Data.GetProperty("downloadAvailability").GetRawText()
            .ShouldBe(second.Data.GetProperty("downloadAvailability").GetRawText());
        var availability = first.Data.GetProperty("downloadAvailability");
        availability.GetProperty("enabled").GetBoolean().ShouldBeFalse();
        availability.GetProperty("reason").GetString().ShouldBe("read_only_library");
        first.Data.GetProperty("candidates").GetArrayLength().ShouldBe(1);
    }

    [Fact]
    public void GeneratedApi_DeclaresBothStreamPayloadsAdditiveFieldsAndBothSuccessMediaTypes()
    {
        // arrange
        var root = FindRepositoryRoot();
        var openApiPath = Path.Combine(root, "web", "src", "api", "openapi.json");
        var typesPath = Path.Combine(root, "web", "src", "api", "types.ts");

        // act
        using var document = JsonDocument.Parse(File.ReadAllText(openApiPath));
        var types = File.ReadAllText(typesPath);

        // assert
        var schemas = document.RootElement.GetProperty("components").GetProperty("schemas");
        var settled = schemas.GetProperty("SubtitleProviderSettledEventDto");
        settled.GetProperty("required").EnumerateArray()
            .Select(item => item.GetString()).ShouldContain("downloadAvailability");
        settled.GetProperty("properties").GetProperty("downloadAvailability").GetProperty("$ref").GetString()
            .ShouldBe("#/components/schemas/SubtitleDownloadAvailabilityDto");
        schemas.GetProperty("SubtitleSearchStreamCompletedDto").GetProperty("properties")
            .GetProperty("settledProviderCount").GetProperty("type").GetString().ShouldBe("integer");
        schemas.GetProperty("SubtitleSearchCandidateDto").GetProperty("properties")
            .GetProperty("hashMatch").GetProperty("type").GetString().ShouldBe("boolean");
        schemas.GetProperty("SubtitleLanguagesResponse").GetProperty("properties")
            .GetProperty("preferredLanguageCodes").GetProperty("type").GetString().ShouldBe("array");
        var success = document.RootElement.GetProperty("paths")
            .GetProperty("/api/movies/{id}/subtitles/search").GetProperty("get")
            .GetProperty("responses").GetProperty("200").GetProperty("content");
        success.EnumerateObject().Select(property => property.Name)
            .ShouldBe(["application/json", "text/event-stream"], ignoreOrder: true);
        success.GetProperty("application/json").GetProperty("schema").GetProperty("$ref").GetString()
            .ShouldBe("#/components/schemas/SubtitleSearchResponse");
        success.GetProperty("text/event-stream").GetProperty("schema").GetProperty("oneOf")
            .EnumerateArray().Select(item => item.GetProperty("$ref").GetString())
            .ShouldBe(
            [
                "#/components/schemas/SubtitleProviderSettledEventDto",
                "#/components/schemas/SubtitleSearchStreamCompletedDto",
            ],
            ignoreOrder: true);
        types.ShouldContain("SubtitleProviderSettledEventDto");
        types.ShouldContain("SubtitleSearchStreamCompletedDto");
        types.ShouldContain("downloadAvailability");
        types.ShouldContain("hashMatch");
        types.ShouldContain("preferredLanguageCodes");
    }

    private static string FindRepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Directory.Packages.props")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("Could not locate the repository root.");
    }

    [Fact]
    public async Task GetSearch_StreamClientAbort_CancelsOutstandingProviderAndStopsTitleFallback()
    {
        // arrange
        var ct = TestContext.Current.CancellationToken;
        using var library = new TemporaryLibrary();
        library.WriteMoviePrimary(MovieFolder, PrimaryFileName);
        await File.WriteAllBytesAsync(
            Path.Combine(library.Root, MovieFolder, PrimaryFileName),
            new byte[MovieHash.MinimumEligibleLength],
            ct);
        DetailsReturning(KnownDetails(MovieFolder));
        var fast = SearchProvider("fast-provider", 101, null);
        var aborted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var searchStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        var slow = CreateProviderStub();
        slow.ProviderId.Returns("slow-provider");
        slow.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(async invocation =>
            {
                // ReSharper disable once AccessToModifiedClosure // call count is intentionally shared with the stub
                Interlocked.Increment(ref calls);
                searchStarted.TrySetResult();
                await using var registration = invocation.Arg<CancellationToken>().Register(
                    static state =>
                    {
                        if (state is TaskCompletionSource source)
                        {
                            source.TrySetResult();
                        }
                    },
                    aborted);
                await Task.Delay(Timeout.InfiniteTimeSpan, invocation.Arg<CancellationToken>());
                return new SubtitleSearchResult([], SubtitleQuota.Unknown);
            });
        using var requestAbort = new CancellationTokenSource();
        await using var host = CreateStreamHost(
            library.Root,
            Lookup(fast, slow),
            abortToken: requestAbort.Token);
        using var client = host.CreateClient();
        using var request = StreamRequest(KnownId, "en");

        // act
        using var response = await client.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe(SseMediaType);
        await searchStarted.Task.WaitAsync(TimeSpan.FromSeconds(10), ct);
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(ct));
        var firstEvent = await ReadSseEventAsync(reader, ct);
        await requestAbort.CancelAsync();
        await aborted.Task.WaitAsync(TimeSpan.FromSeconds(10), ct);

        // assert
        firstEvent.Name.ShouldBe("providerSettled");
        Volatile.Read(ref calls).ShouldBe(1);
    }

    private const string SseMediaType = "text/event-stream";

    private static HttpRequestMessage StreamRequest(int id, string language)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, SearchRoute(id, language));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(SseMediaType));
        return request;
    }

    private static ISubtitleProvider SearchProvider(string providerId, long fileId, TaskCompletionSource? gate)
    {
        var provider = CreateProviderStub();
        provider.ProviderId.Returns(providerId);
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(async invocation =>
            {
                if (gate is not null)
                {
                    await gate.Task.WaitAsync(invocation.Arg<CancellationToken>());
                }

                return new SubtitleSearchResult(
                    [new SubtitleCandidate(fileId, "en", 1, false, $"{providerId}-release")],
                    SubtitleQuota.Unknown);
            });
        return provider;
    }

    private static SubtitleProviderLookup Lookup(params ISubtitleProvider[] providers) =>
        new(
            providers,
            [.. providers.Select(provider => SubtitleProviderConfiguration.Usable(
                provider.ProviderId, provider.DeclaredCapabilities, TimeSpan.Zero))],
            [],
            TimeProvider.System,
            NullLogger<SubtitleProviderLookup>.Instance);

    private WebApplicationFactory<Program> CreateStreamHost(
        string libraryRoot,
        SubtitleProviderLookup lookup,
        IReadOnlyDictionary<string, string?>? settings = null,
        CancellationToken? abortToken = null) =>
        factory.WithWebHostBuilder(builder =>
        {
            var values = new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                ["Features:LocalPlay"] = "false",
                [$"{LibraryOptions.SectionName}:{nameof(LibraryOptions.RootPath)}"] = libraryRoot,
            };
            foreach (var setting in settings ?? WritableProviderSettings())
            {
                values[setting.Key] = setting.Value;
            }

            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(values));
            if (abortToken is { } token)
            {
                builder.ConfigureTestServices(services =>
                    services.AddSingleton<IStartupFilter>(new RequestAbortStartupFilter(token)));
            }

            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton(catalog);
                services.AddSingleton(lookup);
            });
        });

    private sealed class RequestAbortStartupFilter(CancellationToken abortToken) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, nextMiddleware) =>
            {
                context.RequestAborted = abortToken;
                return nextMiddleware(context);
            });
            next(app);
        };
    }

    private static async Task<StreamEvent> ReadSseEventAsync(StreamReader reader, CancellationToken cancellationToken)
    {
        string? name = null;
        string? data = null;
        while (await reader.ReadLineAsync(cancellationToken) is { } line)
        {
            if (line.Length == 0)
            {
                data.ShouldNotBeNull();
                using var document = JsonDocument.Parse(data);
                return new StreamEvent(name ?? string.Empty, document.RootElement.Clone());
            }

            if (line.StartsWith("event:", StringComparison.Ordinal))
            {
                name = line["event:".Length..].Trim();
            }
            else if (line.StartsWith("data:", StringComparison.Ordinal))
            {
                data = line["data:".Length..].Trim();
            }
        }

        throw new InvalidOperationException("The stream ended before a complete event arrived.");
    }

    private sealed record StreamEvent(string Name, JsonElement Data);

    private static string ListRoute(int id) =>
        string.Create(CultureInfo.InvariantCulture, $"/api/movies/{id}/subtitles");

    private static void AssertNullableString(JsonElement parent, string property, string? expected)
    {
        var value = parent.GetProperty(property);
        if (expected is null)
        {
            value.ValueKind.ShouldBe(JsonValueKind.Null);
            return;
        }

        value.GetString().ShouldBe(expected);
    }

    private static JsonElement TrackById(JsonElement tracks, string id) =>
        tracks.EnumerateArray().Single(track => track.GetProperty("id").GetString() == id);

    private static JsonElement TrackById(JsonElement[] tracks, string id) =>
        tracks.Single(track => track.GetProperty("id").GetString() == id);

    private static JsonElement TrackByPath(JsonElement[] tracks, int movieId, string relativePath) =>
        tracks.Single(track => track.GetProperty("id").GetString()
            == SubtitleTrackToken.For(new MovieId(movieId), relativePath));

    private void StubSearchAndDownload(string? releaseName)
    {
        provider.SearchAsync(Arg.Any<SubtitleSearch>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleSearchResult(
                [new SubtitleCandidate(101, "en", 4, false, releaseName)],
                SubtitleQuota.Unknown)));
        provider.DownloadAsync(Arg.Any<SubtitleCandidate>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleDownload(SidecarPayload(), SubtitleQuota.Unknown)));
    }

    private static ISubtitleProvider StubProvider(string providerId)
    {
        var stub = Substitute.For<ISubtitleProvider>();
        stub.ProviderId.Returns(providerId);
        stub.DeclaredCapabilities.Returns(SubtitleSearchCapabilities.All);
        stub.DownloadAsync(Arg.Any<SubtitleCandidate>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new SubtitleDownload(SidecarPayload(), SubtitleQuota.Unknown)));
        return stub;
    }

    private static string IssueForProvider(
        SubtitleCandidateBinder binder,
        int movieId,
        string providerId,
        string releaseName) =>
        binder.Issue(
            new MovieId(movieId),
            "en",
            new SubtitleCandidate(101, "en", 4, false, releaseName)
            {
                ProviderId = providerId,
                FileReference = $"{providerId}:file:101",
            },
            releaseName,
            SubtitleQuota.Unknown);

    private static Dictionary<string, string?> TwoProviderSettings()
    {
        var settings = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            [$"{SubtitlesOptions.SectionName}:{nameof(SubtitlesOptions.SaveEnabled)}"] = "true",
            [$"{SubtitlesOptions.SectionName}:{nameof(SubtitlesOptions.PreferredLanguages)}:0"] = "en",
            [$"{SubtitlesOptions.SectionName}:{nameof(SubtitlesOptions.ProviderOrder)}:0"] = "Alpha",
            [$"{SubtitlesOptions.SectionName}:{nameof(SubtitlesOptions.ProviderOrder)}:1"] = "Beta",
        };
        foreach (var providerId in new[] { "Alpha", "Beta" })
        {
            var section = $"{SubtitlesOptions.SectionName}:{providerId}:";
            settings[section + nameof(SubtitleProviderOptions.Enabled)] = "true";
            settings[section + nameof(SubtitleProviderOptions.ApiKey)] = SentinelKey;
            settings[section + nameof(SubtitleProviderOptions.UserAgent)] = "LamuFlix/test";
            settings[section + nameof(SubtitleProviderOptions.BaseUrl)] = "https://api.invalid/";
            settings[section + nameof(SubtitleProviderOptions.DownloadAllowedHosts) + ":0"] = "dl.invalid";
            settings[section + nameof(SubtitleProviderOptions.DownloadLinkHost)] = "dl.invalid";
            settings[section + nameof(SubtitleProviderOptions.MaxDownloadBytes)] = "65536";
            settings[section + nameof(SubtitleProviderOptions.RequestTimeout)] = "00:00:05";
            settings[section + nameof(SubtitleProviderOptions.MinimumRequestGap)] = "00:00:00";
        }

        return settings;
    }

    private static async Task SeedProvenanceAsync(
        WebApplicationFactory<Program> host,
        int movieId,
        string relativePath,
        string providerId,
        string? releaseName)
    {
        using var scope = host.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ISubtitleDownloadRecordStore>().UpsertAsync(
            new SubtitleDownloadProvenance(
                new MovieId(movieId),
                relativePath,
                providerId,
                releaseName,
                "en",
                MatchesMovieHash: true,
                MatchPercent: 80,
                new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero)),
            TestContext.Current.CancellationToken);
    }

    private static List<string> SubsFiles(string libraryRoot)
    {
        var subs = Path.Combine(libraryRoot, MovieFolder, "Subs");
        return Directory.Exists(subs)
            ? [.. Directory.GetFiles(subs, "*", SearchOption.TopDirectoryOnly)]
            : [];
    }

    private static async Task AssertProblemAsync(
        HttpResponseMessage response,
        HttpStatusCode expectedStatus,
        string expectedReason,
        string forbiddenPath)
    {
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(expectedStatus, body);
        response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe(ProblemDetailsJson);
        AssertFrozenNoStore(response);
        using var document = JsonDocument.Parse(body);
        var problem = document.RootElement;
        problem.GetProperty("status").GetInt32().ShouldBe((int)expectedStatus);
        problem.GetProperty(ReasonExtension).GetString().ShouldBe(expectedReason);
        problem.GetProperty("traceId").GetString().ShouldNotBeNullOrWhiteSpace();
        body.ShouldNotContain(forbiddenPath);
        body.ShouldNotContain(SentinelKey);
        body.ShouldNotContain("stackTrace");
    }

    private static string DownloadRoute(int id) =>
        string.Create(CultureInfo.InvariantCulture, $"/api/movies/{id}/subtitles/download");

    private static StringContent DownloadBody(string? candidateId) =>
        new(
            JsonSerializer.Serialize(new Dictionary<string, string?> { ["candidateId"] = candidateId }),
            System.Text.Encoding.UTF8,
            "application/json");

    private static async Task<string> IssueCandidateAsync(HttpClient client, int id = KnownId)
    {
        using var response = await client.GetAsync(SearchRoute(id, "en"), TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var document = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return document.RootElement.GetProperty("candidates")[0].GetProperty("candidateId")
            .GetString()
            .ShouldNotBeNull();
    }

    private static async Task<JsonElement[]> ReadCandidatesAsync(
        HttpClient client,
        string language,
        CancellationToken cancellationToken)
    {
        var response = await client.GetAsync(SearchRoute(KnownId, language), cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, body);
        using var document = JsonDocument.Parse(body);
        return [.. document.RootElement.GetProperty("candidates").EnumerateArray().Select(item => item.Clone())];
    }

    private static string IssueDirect(
        WebApplicationFactory<Program> host,
        int movieId = KnownId,
        SubtitleQuota? quota = null) =>
        host.Services.GetRequiredService<SubtitleCandidateBinder>().Issue(
            new MovieId(movieId),
            "en",
            new SubtitleCandidate(101, "en", 4, false, "Heat.1995.1080p.BluRay-GROUP"),
            "Heat.1995.1080p.BluRay-GROUP",
            quota ?? SubtitleQuota.Unknown);

    private static void AssertFrozenNoStore(HttpResponseMessage response)
    {
        var values = response.Headers.GetValues(CacheControlHeader).ShouldHaveSingleItem();
        var directives = values.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        directives.ShouldContain(PrivateDirective);
        directives.ShouldContain(NoStoreDirective);
        directives.Length.ShouldBe(2);
    }

    private void DetailsReturning(MovieDetails details) =>
        DetailsReturningFor(KnownId, details);

    private void DetailsReturningFor(int movieId, string storedPath) =>
        DetailsReturningFor(movieId, KnownDetails(movieId, storedPath));

    private void DetailsReturningFor(int movieId, MovieDetails details) =>
        catalog.GetDetailsAsync(new MovieId(movieId), Arg.Any<CancellationToken>()).Returns(details);

    private static Dictionary<string, string?> PreferenceSettings(params string[] preferences) =>
        Preferences(ProviderSettings(), preferences);

    private static Dictionary<string, string?> WritableProviderSettings(
        string[]? preferences = null,
        string? baseUrl = null) =>
        Preferences(ProviderSettings(baseUrl), preferences);

    private static Dictionary<string, string?> Preferences(
        Dictionary<string, string?> settings,
        string[]? preferences)
    {
        foreach (var preference in preferences ?? ["en"])
        {
            settings[$"{SubtitlesOptions.SectionName}:{nameof(SubtitlesOptions.PreferredLanguages)}:{settings.Count}"] =
                preference;
        }

        return settings;
    }

    private static Dictionary<string, string?> ProviderSettings(string? baseUrl = null) =>
        new(StringComparer.Ordinal)
        {
            [$"{SubtitlesOptions.SectionName}:{nameof(SubtitlesOptions.SaveEnabled)}"] = "true",
            [$"{SubtitleProviderOptions.SectionName}:{nameof(SubtitleProviderOptions.ApiKey)}"] = SentinelKey,
            [$"{SubtitleProviderOptions.SectionName}:{nameof(SubtitleProviderOptions.UserAgent)}"] = "LamuFlix/test",
            [$"{SubtitleProviderOptions.SectionName}:{nameof(SubtitleProviderOptions.BaseUrl)}"] =
                baseUrl ?? "https://api.opensubtitles.invalid",
            [$"{SubtitleProviderOptions.SectionName}:{nameof(SubtitleProviderOptions.DownloadAllowedHosts)}:0"] =
                "127.0.0.1",
            [$"{SubtitleProviderOptions.SectionName}:{nameof(SubtitleProviderOptions.DownloadLinkHost)}"] = "127.0.0.1",
            [$"{SubtitleProviderOptions.SectionName}:{nameof(SubtitleProviderOptions.MaxDownloadBytes)}"] = "65536",
            [$"{SubtitleProviderOptions.SectionName}:{nameof(SubtitleProviderOptions.RequestTimeout)}"] = "00:00:05",
        };

    private WebApplicationFactory<Program> CreateHost(
        string libraryRoot,
        IReadOnlyDictionary<string, string?>? providerSettings = null,
        bool providerStub = true,
        ApiHostFactory? hostFactory = null,
        ISubtitleProvider[]? providers = null,
        ISubtitleDownloadRecordStore? downloadRecordStore = null) =>
        (hostFactory ?? factory).WithWebHostBuilder(builder =>
        {
            var settings = new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                ["Features:LocalPlay"] = "false",
                [$"{LibraryOptions.SectionName}:{nameof(LibraryOptions.RootPath)}"] = libraryRoot,
            };
            foreach (var setting in providerSettings ?? new Dictionary<string, string?>())
            {
                settings[setting.Key] = setting.Value;
            }

            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(settings));
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton(catalog);
                if (providers is not null)
                {
                    services.RemoveAll<ISubtitleProvider>();
                    foreach (var registration in providers)
                    {
                        services.AddSingleton(registration);
                    }
                }
                else if (providerStub)
                {
                    services.AddSingleton(provider);
                }
                else
                {
                    services.AddSingleton<ISubtitleProvider>(CreateTestSubtitleProvider);
                }

                if (downloadRecordStore is not null)
                {
                    services.RemoveAll<ISubtitleDownloadRecordStore>();
                    services.AddScoped(_ => downloadRecordStore);
                }
            });
        });

    private static OpenSubtitlesSubtitleProvider CreateTestSubtitleProvider(IServiceProvider services)
    {
        var client = GuardedHttpClientFactory.Create(
            new HttpClientHandler
            {
                AllowAutoRedirect = false,
                ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator,
            },
            followRedirects: false,
            timeout: Timeout.InfiniteTimeSpan);
        return new OpenSubtitlesSubtitleProvider(
            client,
            services.GetRequiredService<IOptions<SubtitleProviderOptions>>(),
            services.GetRequiredService<IOptions<SubtitlesOptions>>(),
            services.GetRequiredService<TimeProvider>(),
            services.GetRequiredService<SubtitleLinkHostRefusals>(),
            services.GetRequiredService<ILogger<OpenSubtitlesSubtitleProvider>>());
    }

    private static int CountPath(WireMockServer server, string path) =>
        server.LogEntries.Count(entry => entry.RequestMessage?.Path == path);

    private static byte[] SidecarPayload() =>
        "1\n00:00:01,000 --> 00:00:02,000\nhello subtitle\n"u8.ToArray();

    private static byte[] DeclaredSidecarPayload() => DeclaredPayload(SidecarPayload());

    private static byte[] DeclaredPayload(byte[] content) => [0xEF, 0xBB, 0xBF, .. content];

    private static MovieDetails KnownDetails(string storedPath) =>
        KnownDetails(KnownId, storedPath);

    private static MovieDetails KnownDetails(int movieId, string storedPath) =>
        new(
            new MovieId(movieId),
            "Heat",
            new LibraryPath(storedPath),
            new MediaFormat("mkv"),
            null,
            false,
            false,
            Review.None,
            EnrichmentStatus.Enriched);

    private sealed class TemporaryLibrary : IDisposable
    {
        public TemporaryLibrary()
        {
            Root = Path.Combine(Path.GetTempPath(), "lamuflix-subtitle-search-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Root);
        }

        public string Root { get; }

        public void WriteMoviePrimary(string movieFolder, string fileName) =>
            WriteMovieFile(movieFolder, fileName, [0x1A, 0x45, 0xDF, 0xA3]);

        public void WriteMovieFileForSubs(string movieFolder, string fileName, byte[] contents) =>
            WriteMovieFile(Path.Combine(movieFolder, "Subs"), fileName, contents);

        private void WriteMovieFile(string movieFolder, string fileName, byte[] contents)
        {
            var directory = Path.Combine(Root, movieFolder);
            Directory.CreateDirectory(directory);
            File.WriteAllBytes(Path.Combine(directory, fileName), contents);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Root, recursive: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Test cleanup is best effort.
            }
        }
    }
}
