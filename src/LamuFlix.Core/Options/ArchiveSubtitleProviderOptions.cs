using System;

namespace LamuFlix.Core.Options;

// ReSharper disable UnusedAutoPropertyAccessor.Global // Bound from configuration by SubtitleProviderServiceCollectionExtensions
public sealed record ArchiveSubtitleProviderOptions
{
    public const string SectionName = "Subtitles:SubDl";

    public bool Enabled { get; init; } = true;

    public string ApiKey { get; init; } = string.Empty;

    public string BaseUrl { get; init; } = string.Empty;

#pragma warning disable CA1819 // Configuration-bound array; the options binder requires a settable array
    public string[] SearchAllowedHosts { get; init; } = [];
#pragma warning restore CA1819

#pragma warning disable CA1819 // Configuration-bound array; the options binder requires a settable array
    public string[] DownloadAllowedHosts { get; init; } = [];
#pragma warning restore CA1819

    public long MaxCompressedArchiveBytes { get; init; }

    public long MaxExpandedArchiveBytes { get; init; }

    public int MaxArchiveEntries { get; init; }

    public TimeSpan RequestTimeout { get; init; }
}
// ReSharper restore UnusedAutoPropertyAccessor.Global
