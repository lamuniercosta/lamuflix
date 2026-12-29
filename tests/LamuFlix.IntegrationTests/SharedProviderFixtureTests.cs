using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using Shouldly;
using Xunit;

namespace LamuFlix.IntegrationTests;

public sealed class SharedProviderFixtureTests
{
    private static (string Token, string Value)[] SubtitleValues =>
    [
        ("fileId", "910525"),
        ("decoyFileId", "910526"),
        ("language", "en"),
        ("downloadCount", "1234"),
        ("year", "2008"),
        ("movieTitle", "Big Buck Bunny"),
        ("release", "Big Buck Bunny 2008 1080p DEV525-FIXTURE"),
        ("linkHost", "localhost"),
        ("tlsPort", "18443"),
        ("token", "e2e-token-910525"),
        ("fileName", "big-buck-bunny-2008-1080p-dev525-fixture.srt"),
        ("resetTimeUtc", "2026-11-29T00:00:00Z"),
    ];

    [Fact]
    public async Task TmdbSharedMapping_ServesCanonicalBody_WithAlternateSyntheticApiKey()
    {
        // arrange
        using var server = LoopbackWireMock.Start();
        LoopbackWireMock.ApplyMappings(server, "tmdb");
        // ReSharper disable once ShortLivedHttpClient - the loopback server and this client live for one test.
        using var client = new HttpClient();
        client.BaseAddress = new Uri(server.Urls[0]);

        // act
        var response = await client.GetAsync(
            "/search/movie?api_key=alternate-synthetic-key&query=Solaris",
            TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        body.ShouldBe(LoopbackWireMock.Body("tmdb", "search-movie"));
    }

    [Fact]
    public async Task TmdbSharedMapping_ServesCombinedDetailsBody()
    {
        // arrange
        using var server = LoopbackWireMock.Start();
        LoopbackWireMock.ApplyMappings(server, "tmdb");
        // ReSharper disable once ShortLivedHttpClient - the loopback server and this client live for one test.
        using var client = new HttpClient();
        client.BaseAddress = new Uri(server.Urls[0]);

        // act
        var response = await client.GetAsync(
            "/movie/603?api_key=alternate-synthetic-key&append_to_response=keywords%2Ccredits%2Crecommendations",
            TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        body.ShouldBe(LoopbackWireMock.Body("tmdb", "movie-603-combined"));
    }

    [Fact]
    public void ReadMappings_ExcludesTmdbCredentialOnlyQueryParameter()
    {
        // arrange
        var root = Directory.CreateTempSubdirectory("tmdb-credential-");
        try
        {
            var folder = Path.Combine(root.FullName, "tmdb", "mappings");
            Directory.CreateDirectory(folder);
            File.WriteAllText(
                Path.Combine(folder, "credential.json"),
                """
                {"method":"GET","path":"/search/movie","query":{"api_key":"fake-key","query":"Solaris"},"status":200,"jsonBody":{"page":1}}
                """);

            // act
            var mapping = LoopbackWireMock.ReadMappings("tmdb", root.FullName).ShouldHaveSingleItem();

            // assert
            mapping.Query.Keys.ShouldBe(["query"]);
            mapping.Query["query"].ShouldBe("Solaris");
        }
        finally
        {
            root.Delete(true);
        }
    }

    [Fact]
    public async Task OpenSubtitlesSharedMappings_ServeCanonicalSearchAndDownloadBodies()
    {
        // arrange
        using var server = LoopbackWireMock.Start();
        LoopbackWireMock.ApplyMappings(server, "opensubtitles", SubtitleValues);
        // ReSharper disable once ShortLivedHttpClient - the loopback server and this client live for one test.
        using var client = new HttpClient();
        client.BaseAddress = new Uri(server.Urls[0]);

        // act
        var search = await client.GetAsync(
            "/api/v1/search?languages=en&query=Big%20Buck%20Bunny&type=movie",
            TestContext.Current.CancellationToken);
        var searchBody = await search.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var download = await client.PostAsync(
            "/api/v1/download",
            new StringContent("{\"file_id\":910525}", Encoding.UTF8, "application/json"),
            TestContext.Current.CancellationToken);
        var downloadBody = await download.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // assert
        search.StatusCode.ShouldBe(HttpStatusCode.OK);
        searchBody.ShouldBe(LoopbackWireMock.Body("opensubtitles", "search", SubtitleValues));
        download.StatusCode.ShouldBe(HttpStatusCode.OK);
        downloadBody.ShouldBe(LoopbackWireMock.Body("opensubtitles", "download", SubtitleValues));
    }

    [Fact]
    public async Task OllamaSharedMapping_ServesCannedEmbedResponse()
    {
        // arrange
        using var server = LoopbackWireMock.Start();
        LoopbackWireMock.ApplyMappings(server, "ollama", ("model", "all-minilm"));
        // ReSharper disable once ShortLivedHttpClient - the loopback server and this client live for one test.
        using var client = new HttpClient();
        client.BaseAddress = new Uri(server.Urls[0]);

        // act
        var response = await client.PostAsync(
            "/api/embed",
            new StringContent("{\"model\":\"all-minilm\",\"input\":[\"sample\"]}", Encoding.UTF8, "application/json"),
            TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        body.ShouldBe(LoopbackWireMock.Body("ollama", "embed", ("model", "all-minilm")));
    }

    [Fact]
    public void ReadMappings_UnsupportedMatcher_FailsNamingTheMapping()
    {
        // arrange
        var root = Directory.CreateTempSubdirectory("tmdb-unsupported-");
        try
        {
            var folder = Path.Combine(root.FullName, "tmdb", "mappings");
            Directory.CreateDirectory(folder);
            File.WriteAllText(
                Path.Combine(folder, "unsupported.json"),
                """
                {"method":"GET","pathPattern":"/search/.*","status":200,"jsonBody":{"page":1}}
                """);

            // act
            var failure = Should.Throw<InvalidOperationException>(
                () => LoopbackWireMock.ReadMappings("tmdb", root.FullName));

            // assert
            failure.Message.ShouldContain("unsupported.json");
            failure.Message.ShouldContain("Unsupported mapping field 'pathPattern'");
        }
        finally
        {
            root.Delete(true);
        }
    }
}
