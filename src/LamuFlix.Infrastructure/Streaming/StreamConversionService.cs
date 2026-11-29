using System;
using System.Collections.Generic;
using System.IO;
using LamuFlix.Core.Options;
using LamuFlix.Core.Ports;
using LamuFlix.Infrastructure.Thumbnails;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LamuFlix.Infrastructure.Streaming;

public sealed partial class StreamConversionService : IStreamConversionService
{
    private readonly StreamConversionOptions options;
    private readonly ThumbnailOptions thumbnailOptions;
    private readonly IProcessRunner runner;
    private readonly ILogger<StreamConversionService> logger;
    private readonly TimeProvider timeProvider;
    private readonly string scratchRoot;
    private readonly object gate = new();
    private readonly Dictionary<SourceVersion, ProbeCacheEntry> probes = [];

    public StreamConversionService(
        IOptions<StreamConversionOptions> options,
        IOptions<ThumbnailOptions> thumbnailOptions,
        IProcessRunner runner,
        IHostEnvironment environment,
        ILogger<StreamConversionService> logger,
        TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(thumbnailOptions);
        ArgumentNullException.ThrowIfNull(environment);
        this.options = options.Value;
        this.thumbnailOptions = thumbnailOptions.Value;
        this.runner = runner ?? throw new ArgumentNullException(nameof(runner));
        this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
        this.timeProvider = timeProvider ?? TimeProvider.System;
        scratchRoot = ResolveScratchRoot(this.options.ScratchDirectory, environment);
        Directory.CreateDirectory(scratchRoot);
        InitializeHls();
    }

    private static SourceVersion GetVersion(string path)
    {
        var information = new FileInfo(path);
        information.Refresh();
        if (!information.Exists)
        {
            throw new FileNotFoundException("Source media not found.", path);
        }

        return new SourceVersion(path, information.Length, information.LastWriteTimeUtc.Ticks);
    }

    private static string ResolveScratchRoot(string configured, IHostEnvironment environment)
    {
        if (Path.IsPathRooted(configured))
        {
            return Path.GetFullPath(configured);
        }

        var contentRoot = string.IsNullOrWhiteSpace(environment.ContentRootPath)
            ? AppContext.BaseDirectory
            : environment.ContentRootPath;
        return Path.GetFullPath(Path.Combine(contentRoot, configured));
    }
}
