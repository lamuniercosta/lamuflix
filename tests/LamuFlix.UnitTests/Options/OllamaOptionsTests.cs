using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using LamuFlix.Core.Options;

namespace LamuFlix.UnitTests.Options;

public sealed class OllamaOptionsTests
{
    [Fact]
    public void TryValidateObject_Defaults_AreValid()
    {
        // arrange
        var options = new OllamaOptions();

        // act
        var results = Validate(options);

        // assert
        results.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("http://localhost:11434/", true)]
    [InlineData("https://ollama.example/", true)]
    [InlineData("HTTP://localhost:11434/", true)]
    [InlineData("https://ollama.example/api/", true)]
    [InlineData("", false)]
    [InlineData(" ", false)]
    [InlineData("localhost:11434", false)]
    [InlineData("/relative/path", false)]
    [InlineData("ftp://localhost:11434/", false)]
    [InlineData("file:///tmp/ollama", false)]
    public void TryValidateObject_Endpoint_RequiresAnAbsoluteHttpOrHttpsUrl(string endpoint, bool expectedValid)
    {
        // arrange
        var options = new OllamaOptions { Endpoint = endpoint };

        // act
        var results = Validate(options);

        // assert
        if (expectedValid)
        {
            results.ShouldBeEmpty();
            return;
        }

        results.SelectMany(result => result.MemberNames).ShouldContain(nameof(OllamaOptions.Endpoint));
    }

    [Theory]
    [InlineData("all-minilm", true)]
    [InlineData("nomic-embed-text", true)]
    [InlineData("", false)]
    [InlineData(" ", false)]
    [InlineData("  \t ", false)]
    public void TryValidateObject_ModelName_RequiresANonBlankName(string modelName, bool expectedValid)
    {
        // arrange
        var options = new OllamaOptions { ModelName = modelName };

        // act
        var results = Validate(options);

        // assert
        if (expectedValid)
        {
            results.ShouldBeEmpty();
            return;
        }

        results.SelectMany(result => result.MemberNames).ShouldContain(nameof(OllamaOptions.ModelName));
    }

    private static IReadOnlyList<ValidationResult> Validate(OllamaOptions options)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(options, new ValidationContext(options), results, validateAllProperties: true);
        return results;
    }
}
