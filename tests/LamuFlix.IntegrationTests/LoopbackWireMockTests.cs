using System;
using System.IO;
using System.Threading.Tasks;
using Shouldly;
using Xunit;

namespace LamuFlix.IntegrationTests;

public sealed class LoopbackWireMockTests
{
    [Theory]
    [InlineData("\"path\":\"/one\",\"urlPath\":\"/two\"")]
    [InlineData("")]
    public async Task ReadMappings_WithoutExactlyOnePathForm_Throws(string pathForms)
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var root = Path.Combine(Path.GetTempPath(), "lamuflix-wiremock-" + Guid.NewGuid().ToString("N"));
        var mappings = Path.Combine(root, "svc", "mappings");
        Directory.CreateDirectory(mappings);
        try
        {
            var prefix = pathForms.Length == 0 ? string.Empty : pathForms + ",";
            await File.WriteAllTextAsync(
                Path.Combine(mappings, "case.json"),
                "{\"method\":\"GET\"," + prefix + "\"status\":200,\"jsonBody\":{}}",
                cancellationToken);

            // act
            var act = () => LoopbackWireMock.ReadMappings("svc", root);

            // assert
            Should.Throw<InvalidOperationException>(act);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Theory]
    [InlineData("\"path\":\"/one\"", "/one")]
    [InlineData("\"urlPath\":\"/two\"", "/two")]
    public async Task ReadMappings_WithExactlyOnePathForm_ReturnsTheMapping(string pathForm, string expectedPath)
    {
        // arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var root = Path.Combine(Path.GetTempPath(), "lamuflix-wiremock-" + Guid.NewGuid().ToString("N"));
        var mappings = Path.Combine(root, "svc", "mappings");
        Directory.CreateDirectory(mappings);
        try
        {
            await File.WriteAllTextAsync(
                Path.Combine(mappings, "case.json"),
                "{\"method\":\"GET\"," + pathForm + ",\"status\":200,\"jsonBody\":{}}",
                cancellationToken);

            // act
            var loaded = LoopbackWireMock.ReadMappings("svc", root);

            // assert
            loaded.ShouldHaveSingleItem().Path.ShouldBe(expectedPath);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
