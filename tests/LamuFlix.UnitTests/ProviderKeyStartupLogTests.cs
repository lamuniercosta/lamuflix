using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using LamuFlix.Api;
using LamuFlix.Core.Options;
using LamuFlix.ServiceDefaults;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace LamuFlix.UnitTests;

public sealed class ProviderKeyStartupLogTests
{
    [Theory]
    [InlineData(ProviderKeyOptions.TestKeySet)]
    [InlineData(ProviderKeyOptions.ProdKeySet)]
    public void ProviderKeyOptionsValidator_ValidKeySet_Succeeds(string keySet)
    {
        // arrange
        var validator = new ProviderKeyOptionsValidator();
        var options = new ProviderKeyOptions { KeySet = keySet };

        // act
        var result = validator.Validate(null, options);

        // assert
        result.Succeeded.ShouldBeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("staging")]
    public void ProviderKeyOptionsValidator_BlankOrUnknownKeySet_Fails(string keySet)
    {
        // arrange
        var validator = new ProviderKeyOptionsValidator();
        var options = new ProviderKeyOptions { KeySet = keySet };

        // act
        var result = validator.Validate(null, options);

        // assert
        result.Succeeded.ShouldBeFalse();
    }

    [Fact]
    public void LogProviderKeySets_FromConfiguration_LogsProdSetAndPresenceWithoutKeyMaterial()
    {
        // arrange
        const string omdbKey = "omdb placeholder value alpha";
        const string openSubtitlesKey = "opensubtitles placeholder value beta";
        const string subDlKey = "subdl placeholder value gamma";
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Omdb:ApiKey"] = omdbKey,
                ["Subtitles:OpenSubtitles:ApiKey"] = openSubtitlesKey,
                ["Subtitles:SubDl:ApiKey"] = subDlKey,
            })
            .Build();
        var sink = new RecordingSink();

        // act
        ProviderKeyStartupLog.LogProviderKeySets(
            sink.CreateLogger("test"),
            configuration,
            ProviderKeyOptions.ProdKeySet,
            isDevelopment: false);

        // assert
        sink.Entries.ShouldBe(
            [
                new RecordedEntry(
                    LogLevel.Information,
                    "Provider key set prod selected for OMDb; API key present."),
                new RecordedEntry(
                    LogLevel.Information,
                    "Provider key set prod selected for TMDb; API key missing."),
                new RecordedEntry(
                    LogLevel.Information,
                    "Provider key set prod selected for OpenSubtitles; API key present."),
                new RecordedEntry(
                    LogLevel.Information,
                    "Provider key set prod selected for SubDL; API key present."),
            ]);
        var forbidden = new[]
        {
            omdbKey,
            openSubtitlesKey,
            subDlKey,
            "omdb placeholder",
            "opensubtitles placeholder",
            "subdl placeholder",
            "value alpha",
            "value beta",
            "value gamma",
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(omdbKey))),
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(openSubtitlesKey))),
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(subDlKey))),
        };
        foreach (var entry in sink.Entries)
        {
            foreach (var material in forbidden)
            {
                entry.Message.Contains(material, StringComparison.OrdinalIgnoreCase).ShouldBeFalse();
            }
        }
    }

    [Fact]
    public void LogProviderKeySets_DevelopmentWithProdKeySet_LogsWarning()
    {
        // arrange
        var sink = new RecordingSink();

        // act
        ProviderKeyStartupLog.LogProviderKeySets(
            sink.CreateLogger("test"),
            ProviderKeyOptions.ProdKeySet,
            omdbKeyPresent: true,
            tmdbKeyPresent: true,
            openSubtitlesKeyPresent: true,
            subDlKeyPresent: true,
            isDevelopment: true);

        // assert
        sink.Entries.Count.ShouldBe(5);
        var warning = sink.Entries[^1];
        warning.Level.ShouldBe(LogLevel.Warning);
        warning.Message.Contains(ProviderKeyOptions.ProdKeySet, StringComparison.Ordinal).ShouldBeTrue();
    }

    [Theory]
    [InlineData(ProviderKeyOptions.TestKeySet, true)]
    [InlineData(ProviderKeyOptions.ProdKeySet, false)]
    [InlineData(ProviderKeyOptions.TestKeySet, false)]
    public void LogProviderKeySets_WithoutDevProdCombination_LogsNoWarning(string keySet, bool isDevelopment)
    {
        // arrange
        var sink = new RecordingSink();

        // act
        ProviderKeyStartupLog.LogProviderKeySets(
            sink.CreateLogger("test"),
            keySet,
            omdbKeyPresent: true,
            tmdbKeyPresent: true,
            openSubtitlesKeyPresent: true,
            subDlKeyPresent: true,
            isDevelopment);

        // assert
        sink.Entries.Count.ShouldBe(4);
        sink.Entries.ShouldAllBe(entry => entry.Level == LogLevel.Information);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void LogProviderKeySets_FromConfiguration_BlankSubDlKeyLogsMissing(string? subDlKey)
    {
        // arrange
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Subtitles:SubDl:ApiKey"] = subDlKey,
            })
            .Build();
        var sink = new RecordingSink();

        // act
        ProviderKeyStartupLog.LogProviderKeySets(
            sink.CreateLogger("test"),
            configuration,
            ProviderKeyOptions.TestKeySet,
            isDevelopment: false);

        // assert
        sink.Entries[^1].ShouldBe(
            new RecordedEntry(
                LogLevel.Information,
                "Provider key set test selected for SubDL; API key missing."));
    }

    private sealed class RecordingSink : ILoggerProvider
    {
        public List<RecordedEntry> Entries { get; } = [];

        public ILogger CreateLogger(string categoryName) => new RecordingLogger(Entries);

        public void Dispose()
        {
        }

        private sealed class RecordingLogger(List<RecordedEntry> entries) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                ArgumentNullException.ThrowIfNull(formatter);
                entries.Add(new RecordedEntry(logLevel, formatter(state, exception)));
            }
        }
    }

    private sealed record RecordedEntry(LogLevel Level, string Message);
}
