using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Options;
using LamuFlix.Core.Ports;
using LamuFlix.Infrastructure.Adapters;
using Microsoft.Extensions.Logging;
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
    private const string SelectedNId = "nhIYTuZnXf";
    private const string SelectedFileReference = "SubDL:nid:" + SelectedNId;
    private const string SelectedReleaseName = "About.Time.2013.1080p.BluRay.x264.YIFY";
    private const string AboutTimeImdbId = "tt2194499";
    private const int AboutTimeTmdbId = 122906;
    private const string AboutTimeTitle = "About Time";
    private const int AboutTimeYear = 2013;
    private const int BrazilianPortugueseRowCount = 3;
    private const int EnglishRowCount = 4;
    private const int MultiPageFirstPageRowCount = 2;
    private const string ArchivePath = "/api/v2/subtitles/" + SelectedNId + "/download";
    private const string UntrustedEntryMarker = "untrusted-entry-marker";
    private const string UntrustedUrlMarker = "untrusted-url-marker";
    private const string UntrustedIdMarker = "untrusted-id-marker";
    private const string UntrustedQuotaMarker = "untrusted-quota-marker";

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
            new SubtitleSearch(null, 4_000_000, null, ["pt-BR"]) { ImdbId = AboutTimeImdbId },
            TestContext.Current.CancellationToken);

        // assert
        result.Candidates.Count.ShouldBe(BrazilianPortugueseRowCount);
        result.Candidates.ShouldContain(candidate =>
            candidate.FileReference == SelectedFileReference
            && candidate.ProviderId == SubDlSubtitleProvider.ProviderName);
        result.ProviderId.ShouldBe(SubDlSubtitleProvider.ProviderName);
        result.ProviderOutcomes.ShouldContain(outcome =>
            outcome.ProviderId == SubDlSubtitleProvider.ProviderName
            && outcome.Reason == SubtitleProviderReason.Ok);
        var entry = api.LogEntries.ShouldHaveSingleItem();
        var request = entry.RequestMessage.ShouldNotBeNull();
        (request.Headers?.ContainsKey(ApiKeyHeader) ?? false).ShouldBeTrue();
        request.Path.ShouldBe("/api/v2/subtitles/search");
        request.RawQuery.ShouldContain("imdb_id=" + AboutTimeImdbId);
        request.RawQuery.ShouldContain("type=movie");
        QueryValues(request.RawQuery, "languages").ShouldBe(["BR_PT"]);
    }

    [Fact]
    public async Task Search_by_tmdb_id_sends_movie_type()
    {
        // arrange
        var provider = CreateProvider(api);

        // act
        var result = await provider.SearchAsync(
            new SubtitleSearch(null, 4_000_000, null, ["en"]) { TmdbId = AboutTimeTmdbId },
            TestContext.Current.CancellationToken);

        // assert
        result.Candidates.Count.ShouldBe(EnglishRowCount);
        var entry = api.LogEntries.ShouldHaveSingleItem();
        var request = entry.RequestMessage.ShouldNotBeNull();
        request.RawQuery.ShouldContain("tmdb_id=122906");
        request.RawQuery.ShouldContain("type=movie");
        QueryValues(request.RawQuery, "languages").ShouldBe(["EN"]);
    }

    [Fact]
    public async Task Search_by_title_and_year_filters_results_before_candidates()
    {
        // arrange
        var provider = CreateProvider(api);

        // act
        var matching = await provider.SearchAsync(
            new SubtitleSearch(null, 900, AboutTimeTitle, ["en"]) { Year = AboutTimeYear },
            TestContext.Current.CancellationToken);
        var otherYear = await provider.SearchAsync(
            new SubtitleSearch(null, 900, AboutTimeTitle, ["en"]) { Year = 1984 },
            TestContext.Current.CancellationToken);

        // assert
        matching.Candidates.Count.ShouldBe(EnglishRowCount);
        otherYear.Candidates.ShouldBeEmpty();
        api.LogEntries.Count(entry => entry.RequestMessage != null && entry.RequestMessage.Path == "/api/v2/movies/search").ShouldBe(2);
        api.LogEntries.Count(entry => entry.RequestMessage != null && entry.RequestMessage.Path == "/api/v2/subtitles/search").ShouldBe(1);
    }

    [Fact]
    public async Task Search_with_metacharacters_encodes_the_query_value()
    {
        // arrange
        api.Given(Request.Create().WithPath("/api/v2/movies/search")
                .WithParam("q", "About Time & Sons").WithParam("type", "movie").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200)
                .WithBody(LoopbackWireMock.Body("subdl", "movies-search-about-time")));
        var provider = CreateProvider(api);

        // act
        var result = await provider.SearchAsync(
            new SubtitleSearch(null, 900, "About Time & Sons", ["en"]) { Year = AboutTimeYear },
            TestContext.Current.CancellationToken);

        // assert
        result.Candidates.Count.ShouldBe(EnglishRowCount);
        api.LogEntries.Count(entry => entry.RequestMessage != null && entry.RequestMessage.Path == "/api/v2/movies/search").ShouldBe(1);
    }

    [Theory]
    [InlineData("imdb_id=tt2194499&type=movie", 10)]
    [InlineData("imdb_id=tt2194499&languages=BR_PT&type=movie", 3)]
    [InlineData("imdb_id=tt2194499&languages=EN&type=movie", 4)]
    [InlineData("imdb_id=tt2194499&languages=ES&type=movie", 0)]
    [InlineData("tmdb_id=122906&type=movie", 10)]
    [InlineData("tmdb_id=122906&languages=BR_PT&type=movie", 3)]
    [InlineData("sd_id=1389614", 1)]
    [InlineData("sd_id=1389614&languages=KO", 1)]
    [InlineData("sd_id=1389614&languages=EN", 0)]
    [InlineData("sd_id=2567", 10)]
    [InlineData("sd_id=2567&languages=EN", 4)]
    public async Task Shared_fake_bodies_select_by_title_identity_and_languages(string query, int expectedRows)
    {
        // arrange
        var handler = new HttpClientHandler
        {
            ServerCertificateCustomValidationCallback =
                HttpClientHandler.DangerousAcceptAnyServerCertificateValidator,
        };
        // ReSharper disable once ShortLivedHttpClient - the loopback server and this client live for one test.
        using var client = new HttpClient(handler);

        // act
        using var response = await client.GetAsync(
            new Uri(string.Concat(api.Urls[0], "/api/v2/subtitles/search?", query)),
            TestContext.Current.CancellationToken);
        using var document = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        document.RootElement.GetProperty("subtitles").GetArrayLength().ShouldBe(expectedRows);
    }

    [Theory]
    [InlineData("pt-BR", "BR_PT", BrazilianPortugueseRowCount)]
    [InlineData("pt", "PT", 0)]
    [InlineData("en", "EN", EnglishRowCount)]
    [InlineData("es", "ES", 0)]
    [InlineData("ko", "KO", 0)]
    public async Task Search_sends_exactly_one_mapped_languages_value(
        string canonical,
        string providerCode,
        int expectedRows)
    {
        // arrange
        var provider = CreateProvider(api);

        // act
        var result = await provider.SearchAsync(
            new SubtitleSearch(null, 900, null, [canonical]) { ImdbId = AboutTimeImdbId },
            TestContext.Current.CancellationToken);

        // assert
        var request = api.LogEntries.ShouldHaveSingleItem().RequestMessage.ShouldNotBeNull();
        request.Path.ShouldBe("/api/v2/subtitles/search");
        QueryValues(request.RawQuery, "languages").ShouldBe([providerCode]);
        result.Candidates.Count.ShouldBe(expectedRows);
        result.Candidates.ShouldAllBe(candidate => candidate.Language == canonical);
    }

    [Theory]
    [InlineData("imdb")]
    [InlineData("tmdb")]
    [InlineData("title")]
    public async Task Search_request_budget_is_one_subtitle_search_per_language(string path)
    {
        // arrange
        var provider = CreateProvider(api);
        var expectedMovieLookups = string.Equals(path, "title", StringComparison.Ordinal) ? 1 : 0;
        var search = path switch
        {
            "imdb" => new SubtitleSearch(null, 900, null, ["pt-BR"]) { ImdbId = AboutTimeImdbId },
            "tmdb" => new SubtitleSearch(null, 900, null, ["pt-BR"]) { TmdbId = AboutTimeTmdbId },
            _ => new SubtitleSearch(null, 900, AboutTimeTitle, ["pt-BR"]) { Year = AboutTimeYear },
        };

        // act
        var result = await provider.SearchAsync(search, TestContext.Current.CancellationToken);

        // assert
        result.Candidates.Count.ShouldBe(BrazilianPortugueseRowCount);
        api.LogEntries.Count(entry => entry.RequestMessage?.Path == "/api/v2/subtitles/search").ShouldBe(1);
        api.LogEntries.Count(entry => entry.RequestMessage?.Path == "/api/v2/movies/search")
            .ShouldBe(expectedMovieLookups);
        api.LogEntries.Count.ShouldBe(1 + expectedMovieLookups);
    }

    [Fact]
    public async Task Search_reads_only_the_first_subtitle_page_and_requests_no_further_page()
    {
        // arrange
        const string multiPageImdbId = "ttMultiPage";
        api.Given(Request.Create().WithPath("/api/v2/subtitles/search")
                .WithParam("imdb_id", multiPageImdbId).UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(MultiPageBody()));
        var provider = CreateProvider(api);

        // act
        var result = await provider.SearchAsync(
            new SubtitleSearch(null, 900, null, ["pt-BR"]) { ImdbId = multiPageImdbId },
            TestContext.Current.CancellationToken);

        // assert
        result.Candidates.Count.ShouldBe(MultiPageFirstPageRowCount);
        var request = api.LogEntries.ShouldHaveSingleItem().RequestMessage.ShouldNotBeNull();
        request.RawQuery.ShouldNotContain("page=");
    }

    [Theory]
    [InlineData("imdb")]
    [InlineData("tmdb")]
    [InlineData("title")]
    public async Task Search_sends_no_file_name_and_no_hash_parameter(string input)
    {
        // arrange
        var provider = CreateProvider(api);
        var search = input switch
        {
            "imdb" => new SubtitleSearch(null, 4_000_000, null, ["en"]) { ImdbId = AboutTimeImdbId },
            "tmdb" => new SubtitleSearch(null, 4_000_000, null, ["en"]) { TmdbId = AboutTimeTmdbId },
            _ => new SubtitleSearch(null, 4_000_000, AboutTimeTitle, ["en"]) { Year = AboutTimeYear },
        };

        // act
        await provider.SearchAsync(search, TestContext.Current.CancellationToken);

        // assert
        api.LogEntries.ShouldNotBeEmpty();
        foreach (var entry in api.LogEntries)
        {
            var request = entry.RequestMessage.ShouldNotBeNull();
            request.RawQuery.ShouldNotContain("file_name");
            request.RawQuery.ShouldNotContain("moviehash");
            request.RawQuery.ShouldNotContain("hash");
        }
    }

    [Fact]
    public async Task Search_keeps_the_key_in_the_header_and_out_of_every_request_uri()
    {
        // arrange
        var provider = CreateProvider(api);

        // act
        await provider.SearchAsync(
            new SubtitleSearch(null, 900, AboutTimeTitle, ["en"]) { Year = AboutTimeYear },
            TestContext.Current.CancellationToken);

        // assert
        api.LogEntries.Count.ShouldBe(2);
        api.LogEntries.ShouldContain(entry =>
            entry.RequestMessage != null && entry.RequestMessage.Path == "/api/v2/movies/search");
        api.LogEntries.ShouldContain(entry =>
            entry.RequestMessage != null && entry.RequestMessage.Path == "/api/v2/subtitles/search");
        foreach (var entry in api.LogEntries)
        {
            var request = entry.RequestMessage.ShouldNotBeNull();
            (request.Headers?.ContainsKey(ApiKeyHeader) ?? false).ShouldBeTrue();
            request.Url.ShouldStartWith("https://");
            request.Url.ShouldNotContain(SentinelKey);
            request.RawQuery.ShouldNotContain("api_key");
        }
    }

    [Fact]
    public async Task Search_requires_an_https_endpoint_on_an_allowlisted_host()
    {
        // arrange
        var notAllowlisted = CreateProvider(
            api,
            OptionsFor("https://provider.invalid") with { SearchAllowedHosts = ["127.0.0.1"] });
        var plainHttp = CreateProvider(api, OptionsFor("http://127.0.0.1:1"));
        var search = new SubtitleSearch(null, 900, null, ["pt-BR"]) { ImdbId = AboutTimeImdbId };

        // act
        var fromNotAllowlisted = () => notAllowlisted.SearchAsync(search, TestContext.Current.CancellationToken);
        var fromPlainHttp = () => plainHttp.SearchAsync(search, TestContext.Current.CancellationToken);

        // assert
        await Should.ThrowAsync<SubtitleProviderNotConfiguredException>(fromNotAllowlisted);
        await Should.ThrowAsync<SubtitleProviderNotConfiguredException>(fromPlainHttp);
        api.LogEntries.ShouldBeEmpty();
    }

    [Fact]
    public async Task Search_does_not_follow_a_redirect()
    {
        // arrange
        var mirror = StartServer();
        const string redirectImdbId = "ttRedirectSearch";
        api.Given(Request.Create().WithPath("/api/v2/subtitles/search")
                .WithParam("imdb_id", redirectImdbId).UsingGet())
            .RespondWith(Response.Create().WithStatusCode(302)
                .WithHeader("Location", string.Concat(mirror.Urls[0], "/api/v2/subtitles/search")));
        var provider = CreateProvider(api);

        // act
        var act = () => provider.SearchAsync(
            new SubtitleSearch(null, 900, null, ["pt-BR"]) { ImdbId = redirectImdbId },
            TestContext.Current.CancellationToken);

        // assert
        await Should.ThrowAsync<SubtitleProviderFailureException>(act);
        mirror.LogEntries.ShouldBeEmpty();
    }

    [Fact]
    public async Task Search_decodes_the_response_language_field_and_drops_every_other_row()
    {
        // arrange
        const string mixedImdbId = "ttLanguageRows";
        api.Given(Request.Create().WithPath("/api/v2/subtitles/search")
                .WithParam("imdb_id", mixedImdbId).UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(LanguageRowsBody()));
        var provider = CreateProvider(api);

        // act
        var result = await provider.SearchAsync(
            new SubtitleSearch(null, 900, null, ["pt-BR"]) { ImdbId = mixedImdbId },
            TestContext.Current.CancellationToken);

        // assert
        result.Candidates.Select(candidate => candidate.FileReference)
            .ShouldBe(["SubDL:nid:nCaseVariant", "SubDL:nid:nExact"]);
        result.Candidates.ShouldAllBe(candidate => candidate.Language == "pt-BR");
    }

    [Theory]
    [InlineData("pt-BR", "BR_PT", true)]
    [InlineData("pt-BR", "PT", false)]
    [InlineData("pt", "PT", true)]
    [InlineData("pt", "BR_PT", false)]
    [InlineData("ko", "KO", true)]
    [InlineData("en", "EN", true)]
    [InlineData("es", "ES", true)]
    public async Task Search_drops_rows_whose_language_is_not_the_searched_language(
        string canonical,
        string responseCode,
        bool kept)
    {
        // arrange
        var singleRowId = string.Concat(
            "ttSingle",
            canonical.Replace("-", string.Empty, StringComparison.Ordinal),
            responseCode.Replace("_", string.Empty, StringComparison.Ordinal));
        api.Given(Request.Create().WithPath("/api/v2/subtitles/search")
                .WithParam("imdb_id", singleRowId).UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(SingleLanguageRowBody(responseCode)));
        var provider = CreateProvider(api);

        // act
        var result = await provider.SearchAsync(
            new SubtitleSearch(null, 900, null, [canonical]) { ImdbId = singleRowId },
            TestContext.Current.CancellationToken);

        // assert
        result.Candidates.Count.ShouldBe(kept ? 1 : 0);
        if (kept)
        {
            result.Candidates[0].Language.ShouldBe(canonical);
        }
    }

    [Theory]
    [InlineData("imdb")]
    [InlineData("tmdb")]
    [InlineData("title")]
    public async Task Search_settles_a_language_without_a_verified_mapping_with_zero_requests(string path)
    {
        // arrange
        var provider = CreateProvider(api);
        var search = path switch
        {
            "imdb" => new SubtitleSearch(null, 900, null, ["de"]) { ImdbId = AboutTimeImdbId },
            "tmdb" => new SubtitleSearch(null, 900, null, ["de"]) { TmdbId = AboutTimeTmdbId },
            _ => new SubtitleSearch(null, 900, AboutTimeTitle, ["de"]) { Year = AboutTimeYear },
        };

        // act
        var result = await provider.SearchAsync(search, TestContext.Current.CancellationToken);

        // assert
        result.Candidates.ShouldBeEmpty();
        api.LogEntries.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("de")]
    [InlineData("pt-BR,en")]
    public async Task Search_settles_an_input_that_cannot_carry_one_verified_code_with_zero_requests(
        string preferences)
    {
        // arrange
        var provider = CreateProvider(api);
        var search = new SubtitleSearch(
            null,
            900,
            AboutTimeTitle,
            [.. preferences.Split(',')])
        {
            ImdbId = AboutTimeImdbId,
            Year = AboutTimeYear,
        };

        // act
        var result = await provider.SearchAsync(search, TestContext.Current.CancellationToken);

        // assert
        result.Candidates.ShouldBeEmpty();
        api.LogEntries.ShouldBeEmpty();
    }

    [Fact]
    public async Task Search_settles_zero_preferences_with_zero_requests()
    {
        // arrange
        var provider = CreateProvider(api);
        var search = new SubtitleSearch(null, 900, null, []) { ImdbId = AboutTimeImdbId };

        // act
        var result = await provider.SearchAsync(search, TestContext.Current.CancellationToken);

        // assert
        result.Candidates.ShouldBeEmpty();
        api.LogEntries.ShouldBeEmpty();
    }

    [Fact]
    public async Task Search_reports_the_not_offered_settlement_on_the_explicit_outcome_entry()
    {
        // arrange
        var provider = CreateProvider(api);

        // act
        var result = await provider.SearchAsync(
            new SubtitleSearch(null, 900, null, ["de"]) { ImdbId = AboutTimeImdbId },
            TestContext.Current.CancellationToken);

        // assert
        var outcome = result.ProviderOutcomes.ShouldHaveSingleItem();
        outcome.ProviderId.ShouldBe(SubDlSubtitleProvider.ProviderName);
        outcome.State.ShouldBe(SubtitleProviderState.Ok);
        SubtitleProviderOutcomeNames.Reason(outcome.Reason).ShouldBe("language_not_offered");
        outcome.Quota.ShouldBe(SubtitleQuota.Unknown);
        outcome.Reason.ShouldNotBe(SubtitleProviderReason.Off);
        outcome.Reason.ShouldNotBe(SubtitleProviderReason.ProviderUnavailable);
        result.Candidates.ShouldBeEmpty();
        result.Quota.ShouldBe(SubtitleQuota.Unknown);
        result.ProviderOutcomes.Single().Reason.ShouldNotBe(result.Outcome.Reason);
    }

    [Fact]
    public async Task Search_reports_a_mapped_empty_result_as_the_existing_ok_entry()
    {
        // arrange
        var provider = CreateProvider(api);

        // act
        var result = await provider.SearchAsync(
            new SubtitleSearch(null, 900, null, ["es"]) { ImdbId = AboutTimeImdbId },
            TestContext.Current.CancellationToken);

        // assert
        result.Candidates.ShouldBeEmpty();
        var outcome = result.ProviderOutcomes.ShouldHaveSingleItem();
        outcome.State.ShouldBe(SubtitleProviderState.Ok);
        outcome.Reason.ShouldBe(SubtitleProviderReason.Ok);
        outcome.Quota.ShouldBe(SubtitleQuota.Unknown);
        result.Outcome.Reason.ShouldBe(SubtitleProviderReason.Empty);
        api.LogEntries.ShouldHaveSingleItem().RequestMessage.ShouldNotBeNull()
            .RawQuery.ShouldContain("languages=ES");
    }

    [Fact]
    public async Task Search_keeps_the_existing_ok_entry_with_candidates_and_quota()
    {
        // arrange
        var provider = CreateProvider(api);

        // act
        var result = await provider.SearchAsync(
            new SubtitleSearch(null, 900, null, ["pt-BR"]) { ImdbId = AboutTimeImdbId },
            TestContext.Current.CancellationToken);

        // assert
        result.Candidates.Count.ShouldBe(BrazilianPortugueseRowCount);
        var outcome = result.ProviderOutcomes.ShouldHaveSingleItem();
        outcome.State.ShouldBe(SubtitleProviderState.Ok);
        outcome.Reason.ShouldBe(SubtitleProviderReason.Ok);
        outcome.Quota.ShouldBe(result.Quota);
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
        Encoding.UTF8.GetString(download.Content).ShouldContain("About Time subtitle fixture");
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
            new SubtitleSearch(null, 900, null, ["en"]) { ImdbId = AboutTimeImdbId },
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
        var candidate = new SubtitleCandidate(1, "en", 1, false, SelectedReleaseName)
        {
            FileReference = SelectedFileReference,
        };

        // act
        var download = await provider.DownloadAsync(candidate, TestContext.Current.CancellationToken);

        // assert
        Encoding.UTF8.GetString(download.Content).ShouldContain("About Time subtitle fixture");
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
            new SubtitleSearch(null, 900, AboutTimeTitle, ["en"]) { ImdbId = AboutTimeImdbId },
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
            new SubtitleSearch(null, 900, null, ["en"]) { ImdbId = AboutTimeImdbId },
            TestContext.Current.CancellationToken);

        // assert
        await Should.ThrowAsync<SubtitleProviderNotConfiguredException>(act);
        api.LogEntries.ShouldBeEmpty();
    }

    [Fact]
    public void Log_capture_detects_a_sentinel_at_every_level()
    {
        // arrange
        var logger = new CapturingLogger();
        var levels = Enum.GetValues<LogLevel>().Where(level => level != LogLevel.None).ToArray();

        // act
        foreach (var level in levels)
        {
            logger.Log(level, default, SentinelKey, null, static (state, _) => state);
        }

        // assert
        logger.Entries.Select(entry => entry.Level).ShouldBe(levels);
        logger.Entries.ShouldAllBe(entry => entry.Message.Contains(SentinelKey, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Sentinel_stays_out_of_diagnostics_on_a_successful_exchange()
    {
        // arrange
        var logger = new CapturingLogger();
        using var traces = new TraceCapture();
        var provider = CreateProvider(api, logger: logger);

        // act
        var search = await provider.SearchAsync(
            new SubtitleSearch(null, 900, null, ["pt-BR"]) { ImdbId = AboutTimeImdbId },
            TestContext.Current.CancellationToken);
        var download = await provider.DownloadAsync(
            search.Candidates.Single(candidate => candidate.FileReference == SelectedFileReference),
            TestContext.Current.CancellationToken);

        // assert
        download.Content.ShouldNotBeEmpty();
        AssertNoLeak([SentinelKey], logger, traces);
    }

    [Fact]
    public async Task Sentinel_and_untrusted_response_text_stay_out_of_an_upstream_failure()
    {
        // arrange
        const string failedId = "ttUpstreamFailure";
        api.Given(Request.Create().WithPath("/api/v2/subtitles/search").WithParam("imdb_id", failedId).UsingGet())
            .RespondWith(Response.Create().WithStatusCode(500)
                .WithHeader("X-Upstream-Echo", string.Concat(SentinelKey, "-", UntrustedUrlMarker))
                .WithBody(string.Concat("{\"error\":\"", SentinelKey, " ", UntrustedUrlMarker, "\"}")));
        var logger = new CapturingLogger();
        using var traces = new TraceCapture();
        var provider = CreateProvider(api, logger: logger);

        // act
        var act = () => provider.SearchAsync(
            new SubtitleSearch(null, 900, null, ["en"]) { ImdbId = failedId },
            TestContext.Current.CancellationToken);
        var error = await Should.ThrowAsync<SubtitleProviderFailureException>(act);

        // assert
        error.Message.ShouldBe("The subtitle provider rejected the request.");
        AssertNoLeak([SentinelKey, UntrustedUrlMarker], logger, traces, error.ToString());
    }

    [Fact]
    public async Task Search_null_json_body_throws_unusable_response_failure()
    {
        // arrange
        const string nullBodyId = "ttNullBody";
        api.Given(Request.Create().WithPath("/api/v2/subtitles/search").WithParam("imdb_id", nullBodyId).UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody("null"));
        var provider = CreateProvider(api);

        // act
        var act = () => provider.SearchAsync(
            new SubtitleSearch(null, 900, null, ["en"]) { ImdbId = nullBodyId },
            TestContext.Current.CancellationToken);
        var error = await Should.ThrowAsync<SubtitleProviderFailureException>(act);

        // assert
        error.Message.ShouldBe("The subtitle provider returned an unusable response.");
    }

    [Fact]
    public async Task Download_sends_the_sentinel_only_on_the_initial_redirect_hop()
    {
        // arrange
        var first = StartServer();
        var second = StartServer();
        second.Given(Request.Create().WithPath(ArchivePath).UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(ArchiveBytes()));
        first.Given(Request.Create().WithPath(ArchivePath).UsingGet())
            .RespondWith(Response.Create().WithStatusCode(302)
                .WithHeader("Location", second.Urls[0] + ArchivePath));
        api.Given(Request.Create().WithPath(ArchivePath).UsingGet())
            .RespondWith(Response.Create().WithStatusCode(302)
                .WithHeader("Location", first.Urls[0] + ArchivePath));
        var logger = new CapturingLogger();
        using var traces = new TraceCapture();
        var provider = CreateProvider(api, logger: logger);

        // act
        var download = await provider.DownloadAsync(Candidate(), TestContext.Current.CancellationToken);

        // assert
        Encoding.UTF8.GetString(download.Content).ShouldContain("About Time subtitle fixture");
        var requests = new[]
        {
            api.LogEntries.ShouldHaveSingleItem(),
            first.LogEntries.ShouldHaveSingleItem(),
            second.LogEntries.ShouldHaveSingleItem(),
        };
        (requests[0].RequestMessage?.Headers?.ContainsKey(ApiKeyHeader) ?? false).ShouldBeTrue();
        (requests[1].RequestMessage?.Headers?.ContainsKey(ApiKeyHeader) ?? false).ShouldBeFalse();
        (requests[2].RequestMessage?.Headers?.ContainsKey(ApiKeyHeader) ?? false).ShouldBeFalse();
        AssertNoLeak([SentinelKey], logger, traces);
    }

    [Fact]
    public async Task Untrusted_redirect_url_stays_out_of_reasons_logs_traces_and_errors()
    {
        // arrange
        var disallowed = StartServer();
        var location = string.Concat(
            disallowed.Urls[0].Replace("127.0.0.1", "localhost", StringComparison.Ordinal),
            ArchivePath,
            "?token=",
            SentinelKey,
            "&note=",
            UntrustedUrlMarker);
        api.Given(Request.Create().WithPath(ArchivePath).UsingGet())
            .RespondWith(Response.Create().WithStatusCode(302).WithHeader("Location", location));
        var logger = new CapturingLogger();
        using var traces = new TraceCapture();
        var provider = CreateProvider(api, logger: logger);

        // act
        var act = () => provider.DownloadAsync(Candidate(), TestContext.Current.CancellationToken);
        var error = await Should.ThrowAsync<SubtitleProviderFailureException>(act);

        // assert
        disallowed.LogEntries.ShouldBeEmpty();
        logger.Entries.ShouldContain(entry => entry.Level == LogLevel.Warning);
        error.Message.ShouldBe("The subtitle archive redirect is not allowed.");
        AssertNoLeak([SentinelKey, UntrustedUrlMarker], logger, traces, error.ToString());
    }

    [Fact]
    public async Task Untrusted_entry_name_stays_out_of_reasons_logs_traces_and_errors()
    {
        // arrange
        api.Given(Request.Create().WithPath(ArchivePath).UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBody(UntrustedEntryArchive()));
        var logger = new CapturingLogger();
        using var traces = new TraceCapture();
        var provider = CreateProvider(api, logger: logger);

        // act
        var act = () => provider.DownloadAsync(Candidate(), TestContext.Current.CancellationToken);
        var error = await Should.ThrowAsync<SubtitleProviderFailureException>(act);

        // assert
        error.Message.ShouldBe("The subtitle archive contains an unsafe entry name.");
        AssertNoLeak([UntrustedEntryMarker], logger, traces, error.ToString());
    }

    [Fact]
    public async Task Untrusted_identifier_stays_out_of_reasons_logs_traces_and_errors()
    {
        // arrange
        var logger = new CapturingLogger();
        using var traces = new TraceCapture();
        var provider = CreateProvider(api, logger: logger);
        var candidate = Candidate() with
        {
            FileReference = string.Concat("SubDL:nid:", UntrustedIdMarker, "?x=1"),
        };

        // act
        var act = () => provider.DownloadAsync(candidate, TestContext.Current.CancellationToken);
        var error = await Should.ThrowAsync<SubtitleProviderFailureException>(act);

        // assert
        error.Message.ShouldBe("The selected subtitle candidate has an invalid identifier.");
        api.LogEntries.ShouldBeEmpty();
        AssertNoLeak([UntrustedIdMarker], logger, traces, error.ToString());
    }

    [Fact]
    public async Task Untrusted_quota_values_stay_out_of_quota_logs_traces_and_errors()
    {
        // arrange
        const string quotaNId = "nQuotaMarker";
        api.Given(Request.Create().WithPath("/api/v2/subtitles/nQuotaMarker/download").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200)
                .WithHeader("X-RateLimit-Limit", UntrustedQuotaMarker)
                .WithHeader("X-RateLimit-Remaining", UntrustedQuotaMarker)
                .WithHeader("X-RateLimit-Reset", UntrustedQuotaMarker)
                .WithBody(ArchiveBytes()));
        var logger = new CapturingLogger();
        using var traces = new TraceCapture();
        var provider = CreateProvider(api, logger: logger);
        var candidate = Candidate() with { FileReference = string.Concat("SubDL:nid:", quotaNId) };

        // act
        var download = await provider.DownloadAsync(candidate, TestContext.Current.CancellationToken);

        // assert
        download.Quota.ShouldBe(SubtitleQuota.Unknown);
        AssertNoLeak([UntrustedQuotaMarker], logger, traces);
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

    private static void AssertNoLeak(
        string[] markers,
        CapturingLogger logger,
        TraceCapture traces,
        string? error = null)
    {
        var diagnostics = string.Join(
            Environment.NewLine,
            logger.Entries.Select(entry => string.Concat(entry.Level, " ", entry.Message, " ", entry.Exception)));
        var observed = string.Join(Environment.NewLine, diagnostics, traces.Snapshot, error ?? string.Empty);
        foreach (var marker in markers)
        {
            observed.ShouldNotContain(marker);
        }
    }

    private static byte[] UntrustedEntryArchive()
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, true))
        {
            using var writer = new StreamWriter(
                archive.CreateEntry(string.Concat("../", UntrustedEntryMarker, ".srt"), CompressionLevel.Optimal).Open(),
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            writer.Write("1\n00:00:01,000 --> 00:00:03,500\nuntrusted\n");
        }

        return stream.ToArray();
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
        ArchiveSubtitleProviderOptions? options = null,
        ILogger<SubDlSubtitleProvider>? logger = null)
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
            logger ?? NullLogger<SubDlSubtitleProvider>.Instance);
    }

    private sealed record LogRecord(LogLevel Level, string Message, string Exception);

    private sealed class CapturingLogger : ILogger<SubDlSubtitleProvider>
    {
        private readonly ConcurrentQueue<LogRecord> entries = new();

        public IReadOnlyList<LogRecord> Entries => [.. entries];

        public IDisposable BeginScope<TState>(TState state)
            where TState : notnull => NullScope.Instance;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            entries.Enqueue(new LogRecord(
                logLevel,
                formatter(state, exception),
                exception?.ToString() ?? string.Empty));

        private sealed class NullScope : IDisposable
        {
            public static readonly NullScope Instance = new();

            public void Dispose()
            {
            }
        }
    }

    private sealed class TraceCapture : IDisposable
    {
        private readonly ActivityListener listener;
        private readonly ConcurrentQueue<string> entries = new();

        public TraceCapture()
        {
            listener = new ActivityListener
            {
                ShouldListenTo = _ => true,
                SampleUsingParentId = (ref _) => ActivitySamplingResult.AllData,
                Sample = (ref _) => ActivitySamplingResult.AllData,
                ActivityStopped = activity => entries.Enqueue(Describe(activity)),
            };
            ActivitySource.AddActivityListener(listener);
        }

        public string Snapshot => string.Join(Environment.NewLine, entries);

        public void Dispose() => listener.Dispose();

        private static string Describe(Activity activity)
        {
            string[] parts =
            [
                activity.Source.Name,
                activity.DisplayName,
                activity.TraceStateString ?? string.Empty,
                .. activity.TagObjects.Select(tag => string.Concat(tag.Key, "=", tag.Value?.ToString())),
                .. activity.Baggage.Select(item => string.Concat(item.Key, "=", item.Value)),
            ];
            return string.Join(" | ", parts);
        }
    }

    private static SubtitleCandidate Candidate() => new(1, "en", 1, false, SelectedReleaseName)
    {
        FileReference = SelectedFileReference,
    };

    private static async Task<SubtitleCandidate> CandidateAsync(SubDlSubtitleProvider provider)
    {
        var result = await provider.SearchAsync(
            new SubtitleSearch(null, 900, null, ["pt-BR"]) { ImdbId = AboutTimeImdbId },
            TestContext.Current.CancellationToken);
        return result.Candidates.Single(candidate => candidate.FileReference == SelectedFileReference);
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

    private static string[] QueryValues(string rawQuery, string name) =>
    [
        .. rawQuery.TrimStart('?')
            .Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Where(pair => pair.StartsWith(string.Concat(name, "="), StringComparison.Ordinal))
            .Select(pair => pair[(name.Length + 1)..]),
    ];

    private static string MultiPageBody() => JsonSerializer.Serialize(new
    {
        status = true,
        subtitles = new object[]
        {
            new { n_id = "nPageOneA", language = "BR_PT", lang = "Brazillian Portuguese" },
            new { n_id = "nPageOneB", language = "BR_PT", lang = "Brazillian Portuguese" },
        },
        totalPages = 11,
        currentPage = 1,
    });

    private static string LanguageRowsBody() => JsonSerializer.Serialize(new
    {
        status = true,
        subtitles = new object[]
        {
            new { n_id = "nCaseVariant", language = "br_pt", lang = "Brazillian Portuguese" },
            new { n_id = "nExact", language = "BR_PT", lang = "English" },
            new { n_id = "nDisplayPortuguese", language = "EN", lang = "Brazillian Portuguese" },
            new { n_id = "nBlank", language = "", lang = "Brazillian Portuguese" },
            new { n_id = "nUnknown", language = "XX", lang = "Brazillian Portuguese" },
            new { n_id = "nMissingField", lang = "Brazillian Portuguese" },
        },
        totalPages = 1,
        currentPage = 1,
    });

    private static string SingleLanguageRowBody(string responseCode) => JsonSerializer.Serialize(new
    {
        status = true,
        subtitles = new object[]
        {
            new { n_id = "nSingleRow", language = responseCode, lang = "display-only value" },
        },
        totalPages = 1,
        currentPage = 1,
    });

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
