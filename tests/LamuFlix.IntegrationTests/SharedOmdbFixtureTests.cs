using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using Shouldly;
using Xunit;

namespace LamuFlix.IntegrationTests;

public sealed class SharedOmdbFixtureTests
{
    [Fact]
    public async Task SharedMapping_ServesCheckedInBody_WithAlternateSyntheticCredential()
    {
        // arrange
        using var server = LoopbackWireMock.Start();
        LoopbackWireMock.ApplyMappings(server, "omdb");
        // ReSharper disable once ShortLivedHttpClient - the loopback server and this client live for one test.
        using var client = new HttpClient();
        client.BaseAddress = new Uri(server.Urls[0]);

        // act
        var response = await client.GetAsync(
            "/?t=Solaris&apikey=alternate-synthetic-key",
            TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        body.ShouldBe(LoopbackWireMock.Body("omdb", "solaris-found"));
    }

    [Fact]
    public void ReadMappings_ExcludesCredentialOnlyQueryParameter()
    {
        // arrange
        var root = Directory.CreateTempSubdirectory("omdb-credential-");
        try
        {
            var folder = Path.Combine(root.FullName, "omdb", "mappings");
            Directory.CreateDirectory(folder);
            File.WriteAllText(
                Path.Combine(folder, "credential.json"),
                """{"method":"GET","path":"/","query":{"t":"Solaris","apikey":"fake-key"},"status":200,"jsonBody":{"Response":"True"}}""");

            // act
            var mapping = LoopbackWireMock.ReadMappings("omdb", root.FullName).ShouldHaveSingleItem();

            // assert
            mapping.Query.Keys.ShouldBe(["t"]);
            mapping.Query["t"].ShouldBe("Solaris");
        }
        finally
        {
            root.Delete(true);
        }
    }

    [Fact]
    public void ReadMappings_UnsupportedMatcher_FailsNamingTheMapping()
    {
        // arrange
        var root = Directory.CreateTempSubdirectory("omdb-unsupported-");
        try
        {
            var folder = Path.Combine(root.FullName, "omdb", "mappings");
            Directory.CreateDirectory(folder);
            File.WriteAllText(
                Path.Combine(folder, "unsupported.json"),
                """{"method":"GET","path":"/","query":{"t":{"matches":"Solaris"}},"status":200,"jsonBody":{"Response":"True"}}""");

            // act
            var failure = Should.Throw<InvalidOperationException>(
                () => LoopbackWireMock.ReadMappings("omdb", root.FullName));

            // assert
            failure.Message.ShouldContain("unsupported.json");
            failure.Message.ShouldContain("Unsupported query matcher on 't'");
        }
        finally
        {
            root.Delete(true);
        }
    }
}
