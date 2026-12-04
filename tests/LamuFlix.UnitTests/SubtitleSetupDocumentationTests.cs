using System;
using System.IO;
using System.Text.Json;

namespace LamuFlix.UnitTests;

public sealed class SubtitleSetupDocumentationTests
{
    private const string RootMarkerFileName = "Directory.Packages.props";
    private const int RootWalkLimit = 8;
    private const string ApiSettingsExampleRelativePath = "docker/api.settings.example.json";
    private const string ReadmeRelativePath = "README.md";
    private const string DocsDirectoryName = "docs";
    private const string OperationsDirectoryName = "operations";
    private const string SubtitlesFileName = "subtitles.md";
    private const string SubtitlesSectionName = "Subtitles";
    private const string SaveEnabledPropertyName = "SaveEnabled";
    private const string PreferredLanguagesPropertyName = "PreferredLanguages";
    private const string ProviderSectionName = "OpenSubtitles";
    private const string ArchiveProviderSectionName = "SubDl";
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
    public void ApiSettingsExample_SubDlSection_IsOffWithEmptyKeyAndApprovedCaps()
    {
        // arrange
        using var document = JsonDocument.Parse(ReadApiSettingsExample());
        var provider = document.RootElement.GetProperty(SubtitlesSectionName).GetProperty(ArchiveProviderSectionName);

        // act & assert
        provider.GetProperty("Enabled").GetBoolean().ShouldBeFalse();
        provider.GetProperty(ApiKeyPropertyName).GetString().ShouldBe(string.Empty);
        provider.GetProperty("BaseUrl").GetString().ShouldStartWith("https://");
        provider.GetProperty("SearchAllowedHosts").GetArrayLength().ShouldBeGreaterThan(0);
        provider.GetProperty("DownloadAllowedHosts").GetArrayLength().ShouldBeGreaterThan(0);
        provider.GetProperty("MaxCompressedArchiveBytes").GetInt64().ShouldBe(8 * 1024 * 1024);
        provider.GetProperty("MaxExpandedArchiveBytes").GetInt64().ShouldBe(32 * 1024 * 1024);
        provider.GetProperty("MaxArchiveEntries").GetInt32().ShouldBe(128);
        provider.GetProperty("RequestTimeout").GetString().ShouldBe("00:00:15");
    }

    [Fact]
    public void Readme_DocumentsSubDlSettingsChannelsAndEffectiveDisabledBehaviour()
    {
        // arrange
        var readme = ReadReadme();
        string[] required =
        [
            "Subtitles:SubDl:ApiKey",
            "Subtitles:SubDl:Enabled",
            "Subtitles:SubDl:BaseUrl",
            "Subtitles:SubDl:SearchAllowedHosts",
            "Subtitles:SubDl:DownloadAllowedHosts",
            "Subtitles:SubDl:MaxCompressedArchiveBytes",
            "Subtitles:SubDl:MaxExpandedArchiveBytes",
            "Subtitles:SubDl:MaxArchiveEntries",
            "Subtitles:SubDl:RequestTimeout",
            "8388608",
            "33554432",
            "128",
            "effectively disabled",
            "zero outbound calls",
            "redacted misconfigured provider state",
            "dotnet user-secrets",
            "docker/api.settings.json",
            "Kubernetes `api-settings` Secret",
            "Never commit a key value",
        ];

        // act & assert
        foreach (var entry in required)
        {
            readme.Contains(entry, StringComparison.Ordinal).ShouldBeTrue($"README.md must document '{entry}'.");
        }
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

    private static string ReadReadme() =>
        File.ReadAllText(Path.Combine(FindRepositoryRoot(), ReadmeRelativePath));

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
