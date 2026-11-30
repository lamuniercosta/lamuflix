using System;
using System.IO;
using System.Text.Json;

namespace LamuFlix.UnitTests;

public sealed class SubtitleSetupDocumentationTests
{
    private const string RootMarkerFileName = "Directory.Packages.props";
    private const int RootWalkLimit = 8;
    private const string ApiSettingsExampleRelativePath = "docker/api.settings.example.json";
    private const string DocsDirectoryName = "docs";
    private const string OperationsDirectoryName = "operations";
    private const string SubtitlesFileName = "subtitles.md";
    private const string SubtitlesSectionName = "Subtitles";
    private const string SaveEnabledPropertyName = "SaveEnabled";
    private const string PreferredLanguagesPropertyName = "PreferredLanguages";
    private const string ProviderSectionName = "OpenSubtitles";
    private const string ApiKeyPropertyName = "ApiKey";

    private static readonly string[] DemoServingDocumentation =
    [
        "GET /api/movies/{id}/subtitles",
        "GET /api/movies/{id}/subtitles/{trackId}/content",
        "GET /api/movies/{id}/subtitles/sidecar",
        "GET /api/movies/{id}/subtitles/search",
        "POST /api/movies/{id}/subtitles/download",
        ":ro",
        "no provider traffic",
    ];

    private static readonly string[] WritableSettingsDocumentation =
    [
        "Subtitles:SaveEnabled",
        "Subtitles:PreferredLanguages",
        "Subtitles:OpenSubtitles:ApiKey",
        "Subtitles:OpenSubtitles:BaseUrl",
        "Subtitles:OpenSubtitles:UserAgent",
        "Subtitles:OpenSubtitles:DownloadAllowedHosts",
        "Subtitles:OpenSubtitles:MaxDownloadBytes",
        "Subtitles:OpenSubtitles:RequestTimeout",
        "Subtitles:ProviderOrder",
        "Subtitles:OpenSubtitles:Enabled",
        "Subtitles:OpenSubtitles:MinimumRequestGap",
        "Subtitles:OpenSubtitles:AllowPlainHttp",
        "Subtitles:OpenSubtitles:DownloadLinkHost",
        "Library:RootPath",
    ];

    private static readonly string[] ProviderValidationDocumentation =
    [
        "must be zero or greater",
        "no positive safety value is invented",
        "AllowPlainHttp",
        "credential-free plain-HTTP path",
        "ValidateOnStart exception",
        "provider_not_configured",
        "unsafe_base_url",
        "registration order",
    ];

    [Fact]
    public void ApiSettingsExample_DemoDefaults_KeepSubtitleAcquisitionDisabledAndUnconfigured()
    {
        // arrange
        using var document = JsonDocument.Parse(ReadApiSettingsExample());
        var subtitles = document.RootElement.GetProperty(SubtitlesSectionName);

        // act
        var saveEnabled = subtitles.GetProperty(SaveEnabledPropertyName).GetBoolean();
        var preferredLanguages = subtitles.GetProperty(PreferredLanguagesPropertyName).GetArrayLength();

        // assert
        saveEnabled.ShouldBeFalse();
        preferredLanguages.ShouldBe(0);
        subtitles.TryGetProperty(ProviderSectionName, out var provider).ShouldBeTrue();
        provider.GetProperty(ApiKeyPropertyName).GetString().ShouldBe(string.Empty);
    }

    [Fact]
    public void ApiSettingsExample_Content_CarriesPlaceholderSubtitleProviderMaterial()
    {
        // arrange
        var content = ReadApiSettingsExample();

        // act & assert
        content.Contains(ProviderSectionName, StringComparison.Ordinal).ShouldBeTrue();
        content.Contains("DownloadAllowedHosts", StringComparison.Ordinal).ShouldBeTrue();
    }

    [Fact]
    public void SubtitlesDoc_DocumentsReadOnlyDemoServingWithoutAcquisition()
    {
        // arrange
        var subtitlesDoc = ReadSubtitlesDoc();

        // act & assert
        foreach (var entry in DemoServingDocumentation)
        {
            subtitlesDoc.Contains(entry, StringComparison.Ordinal).ShouldBeTrue($"docs/operations/subtitles.md must document '{entry}'.");
        }
    }

    [Fact]
    public void SubtitlesDoc_DocumentsWritableDailyDriverSettings()
    {
        // arrange
        var subtitlesDoc = ReadSubtitlesDoc();

        // act & assert
        foreach (var entry in WritableSettingsDocumentation)
        {
            subtitlesDoc.Contains(entry, StringComparison.Ordinal).ShouldBeTrue($"docs/operations/subtitles.md must document '{entry}'.");
        }

        subtitlesDoc.Contains("never commit", StringComparison.OrdinalIgnoreCase).ShouldBeTrue();
    }

    [Fact]
    public void SubtitlesDoc_DocumentsProviderValidationRangesAndHostContinuity()
    {
        // arrange
        var subtitlesDoc = ReadSubtitlesDoc();

        // act & assert
        foreach (var entry in ProviderValidationDocumentation)
        {
            subtitlesDoc.Contains(entry, StringComparison.OrdinalIgnoreCase)
                .ShouldBeTrue($"docs/operations/subtitles.md must document '{entry}'.");
        }
    }

    [Fact]
    public void SubtitlesDoc_CarriesNoCommittedSubtitleApiKeyValue()
    {
        // arrange
        var subtitlesDoc = ReadSubtitlesDoc();

        // act & assert
        subtitlesDoc.Contains("\"ApiKey\": \"changeme", StringComparison.OrdinalIgnoreCase).ShouldBeFalse();
        subtitlesDoc.Contains("ApiKey=your", StringComparison.OrdinalIgnoreCase).ShouldBeFalse();
    }

    private static string ReadApiSettingsExample() =>
        File.ReadAllText(Path.Combine(FindRepositoryRoot(), ApiSettingsExampleRelativePath));

    private static string ReadSubtitlesDoc() =>
        File.ReadAllText(Path.Combine(FindRepositoryRoot(), DocsDirectoryName, OperationsDirectoryName, SubtitlesFileName));

    private static string FindRepositoryRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        for (var depth = 0; current is not null && depth < RootWalkLimit; depth++, current = current.Parent)
        {
            if (File.Exists(Path.Combine(current.FullName, RootMarkerFileName)))
            {
                return current.FullName;
            }
        }

        throw new DirectoryNotFoundException($"No {RootMarkerFileName} found above {AppContext.BaseDirectory}.");
    }
}
