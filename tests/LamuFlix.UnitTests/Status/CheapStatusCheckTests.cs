using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Abstractions;
using System.IO.Abstractions.TestingHelpers;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Api;
using LamuFlix.Api.Status;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Options;
using LamuFlix.Core.Pipeline;
using LamuFlix.Core.Ports;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using NSubstitute;

namespace LamuFlix.UnitTests.Status;

public sealed class CheapStatusCheckTests
{
    private const string Sentinel = "SENTINEL-DO-NOT-EMIT";
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "lamuflix-library-missing", "library");

    [Fact]
    public async Task LibraryFolder_CoversEveryReachableState()
    {
        // arrange
        var empty = Check(new LibraryOptions { RootPath = string.Empty }, new SubtitlesOptions(), FileSystem());
        var relative = Check(new LibraryOptions { RootPath = "library" }, new SubtitlesOptions(), FileSystem());
        var missing = Check(new LibraryOptions { RootPath = Root }, new SubtitlesOptions(), FileSystem());
        var sourceFile = FileSystem();
        var sourceRoot = Path.GetPathRoot(Root) ?? Path.DirectorySeparatorChar.ToString();
        var moviePath = Path.Combine(sourceRoot, "movie.mkv");
        sourceFile.AddDirectory(sourceRoot);
        await sourceFile.File.WriteAllTextAsync(moviePath, "video", TestContext.Current.CancellationToken);
        var notDirectory = Check(
            new LibraryOptions { RootPath = moviePath },
            new SubtitlesOptions(),
            sourceFile);
        var readable = FileSystem();
        readable.AddDirectory(Root);
        var ok = Check(new LibraryOptions { RootPath = Root }, new SubtitlesOptions(), readable);
        var writable = Check(new LibraryOptions { RootPath = Root }, new SubtitlesOptions { SaveEnabled = true }, readable);

        // act
        var results = await Task.WhenAll(
            empty.RunAsync(CancellationToken.None),
            relative.RunAsync(CancellationToken.None),
            missing.RunAsync(CancellationToken.None),
            notDirectory.RunAsync(CancellationToken.None),
            ok.RunAsync(CancellationToken.None),
            writable.RunAsync(CancellationToken.None));

        // assert
        results[0].State.ShouldBe(StatusState.Off);
        results[0].Summary.ShouldBe("Library:RootPath is not configured.");
        results[0].Fix.ShouldBe(LibraryFolderStatusCheck.FixText);
        results[1].State.ShouldBe(StatusState.Failing);
        results[1].Summary.ShouldBe("Library:RootPath is not an absolute path.");
        results[2].State.ShouldBe(StatusState.Failing);
        results[2].Summary.ShouldContain("does not exist");
        results[3].State.ShouldBe(StatusState.Failing);
        results[3].Summary.ShouldContain("does not exist");
        results[4].State.ShouldBe(StatusState.Ok);
        results[5].State.ShouldBe(StatusState.Ok);
        results.All(result => result.Fix == LibraryFolderStatusCheck.FixText).ShouldBeTrue();
    }

    [Fact]
    public async Task LibraryFolder_UnreadableAndUnwritable_ReportFailingWithoutExceptionText()
    {
        // arrange
        var unreadableFileSystem = ReadableFileSystem();
        unreadableFileSystem.Directory.EnumerateFileSystemEntries(Root)
            .Returns(_ => throw new IOException(Sentinel));
        var unreadable = Check(new LibraryOptions { RootPath = Root }, new SubtitlesOptions(), unreadableFileSystem);
        var unwritableFileSystem = ReadableFileSystem();
        unwritableFileSystem.File.Create(Arg.Any<string>()).Returns(_ => throw new IOException(Sentinel));
        var unwritable = Check(
            new LibraryOptions { RootPath = Root },
            new SubtitlesOptions { SaveEnabled = true },
            unwritableFileSystem);

        // act
        var readResult = await unreadable.RunAsync(CancellationToken.None);
        var writeResult = await unwritable.RunAsync(CancellationToken.None);

        // assert
        readResult.State.ShouldBe(StatusState.Failing);
        writeResult.State.ShouldBe(StatusState.Failing);
        Serialize(readResult, writeResult).ShouldNotContain(Sentinel);
    }

    [Fact]
    public async Task LibraryFolder_ProbeDeleteFails_ProbeResultStillWins()
    {
        // arrange
        var fileSystem = ReadableFileSystem();
        fileSystem.File.Exists(Arg.Any<string>()).Returns(true);
        fileSystem.File.When(file => file.Delete(Arg.Any<string>()))
            .Do(_ => throw new IOException(Sentinel));
        var check = Check(
            new LibraryOptions { RootPath = Root },
            new SubtitlesOptions { SaveEnabled = true },
            fileSystem);

        // act
        var result = await check.RunAsync(CancellationToken.None);

        // assert
        result.State.ShouldBe(StatusState.Ok);
        Serialize(result).ShouldNotContain(Sentinel);
    }

    [Theory]
    [InlineData(HealthStatus.Healthy, "ok", "Postgres is healthy.")]
    [InlineData(HealthStatus.Degraded, "warning", "Postgres is degraded.")]
    [InlineData(HealthStatus.Unhealthy, "failing", "Postgres is unhealthy.")]
    public async Task HealthBackedCheck_MapsStatusWithoutEchoingDescription(
        HealthStatus status,
        string expectedState,
        string expectedSummary)
    {
        // arrange
        var health = Substitute.For<HealthCheckService>();
        health.CheckHealthAsync(Arg.Any<Func<HealthCheckRegistration, bool>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Report("postgres", status, Sentinel)));
        var check = new PostgresStatusCheck(health);

        // act
        var result = await check.RunAsync(CancellationToken.None);

        // assert
        result.State.Name.ShouldBe(expectedState);
        result.Summary.ShouldBe(expectedSummary);
        result.Fix.ShouldNotBeNullOrWhiteSpace();
        Serialize(result).ShouldNotContain(Sentinel);
    }

    [Fact]
    public async Task ConsumerChecks_WhenNotRegistered_ReportOffWithFixKey()
    {
        // arrange
        var registrations = Microsoft.Extensions.Options.Options.Create(new HealthCheckServiceOptions());
        var health = Substitute.For<HealthCheckService>();
        var enrichment = new EnrichmentConsumerStatusCheck(health, registrations);
        var features = new FeaturesConsumerStatusCheck(health, registrations);

        // act
        var enrichmentResult = await enrichment.RunAsync(CancellationToken.None);
        var featuresResult = await features.RunAsync(CancellationToken.None);

        // assert
        enrichmentResult.State.ShouldBe(StatusState.Off);
        enrichmentResult.Fix.ShouldContain("RabbitMq:HostName");
        featuresResult.State.ShouldBe(StatusState.Off);
        featuresResult.Fix.ShouldContain("RabbitMq:HostName");
        await health.DidNotReceive().CheckHealthAsync(
            Arg.Any<Func<HealthCheckRegistration, bool>>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task MetadataCheck_CoversConfigurationFailureSuccessAndNoResult()
    {
        // arrange
        var repository = Substitute.For<IMovieRepository>();
        var failureCategory = EnrichmentFailureCategory.ProviderUnavailable;
        repository.GetEnrichmentResultSummaryAsync(Arg.Any<CancellationToken>())
            .Returns(
                Task.FromResult(new EnrichmentResultSummary(null, 3, failureCategory)),
                Task.FromResult(new EnrichmentResultSummary(new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero), 0, null)),
                Task.FromResult(EnrichmentResultSummary.Empty));
        var scopes = new ServiceCollection().AddScoped(_ => repository).BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();
        var off = new MetadataStatusCheck("omdb", 7, false, scopes, "Check Omdb:ApiKey.");
        var check = new MetadataStatusCheck("omdb", 7, true, scopes, "Check Omdb:ApiKey.");

        // act
        var offResult = await off.RunAsync(CancellationToken.None);
        var failed = await check.RunAsync(CancellationToken.None);
        var succeeded = await check.RunAsync(CancellationToken.None);
        var empty = await check.RunAsync(CancellationToken.None);

        // assert
        offResult.State.ShouldBe(StatusState.Off);
        failed.State.ShouldBe(StatusState.Warning);
        failed.Summary.ShouldContain("3 failed movies");
        failed.Summary.ShouldContain(failureCategory.SafeDescription);
        succeeded.State.ShouldBe(StatusState.Ok);
        succeeded.LastResultAt.ShouldNotBeNull();
        empty.State.ShouldBe(StatusState.Ok);
        empty.Summary.ShouldBe("no result recorded yet");
    }

    [Fact]
    public async Task MetadataChecks_RunConcurrently_EachGetsItsOwnRepository()
    {
        // arrange
        var created = new ConcurrentBag<IMovieRepository>();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var entered = 0;
        var services = new ServiceCollection();
        services.AddScoped<IMovieRepository>(_ =>
        {
            var repository = Substitute.For<IMovieRepository>();
            var busy = 0;
            created.Add(repository);
            repository.GetEnrichmentResultSummaryAsync(Arg.Any<CancellationToken>())
                .Returns(_ => SummarizeAsync());
            return repository;

            async Task<EnrichmentResultSummary> SummarizeAsync()
            {
                if (Interlocked.Exchange(ref busy, 1) == 1)
                {
                    throw new InvalidOperationException("A second operation was started on this context instance");
                }

                if (Interlocked.Increment(ref entered) == 2)
                {
                    release.TrySetResult();
                }

                await release.Task.WaitAsync(TimeSpan.FromSeconds(5));
                Volatile.Write(ref busy, 0);
                return EnrichmentResultSummary.Empty;
            }
        });
        var scopes = services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();
        var omdb = new MetadataStatusCheck("omdb", 7, true, scopes, "Check Omdb:ApiKey.");
        var tmdb = new MetadataStatusCheck("tmdb", 8, true, scopes, "Check Tmdb:Enabled and Tmdb:ApiKey.");

        // act
        var results = await Task.WhenAll(omdb.RunAsync(CancellationToken.None), tmdb.RunAsync(CancellationToken.None));

        // assert
        results[0].State.ShouldBe(StatusState.Ok);
        results[1].State.ShouldBe(StatusState.Ok);
        created.Count.ShouldBe(2);
        created.Distinct().Count().ShouldBe(2);
    }

    [Fact]
    public async Task ConfigurationChecks_ReportExpectedStates()
    {
        // arrange
        var ollamaOff = new OllamaStatusCheck(Microsoft.Extensions.Options.Options.Create(new OllamaOptions { Endpoint = string.Empty }));
        var ollamaOn = new OllamaStatusCheck(Microsoft.Extensions.Options.Options.Create(new OllamaOptions()));
        var subtitlesOff = new SubtitleStatusCheck(
            Microsoft.Extensions.Options.Options.Create(new SubtitleProviderOptions()),
            new SubtitleStatusRecorder(TimeProvider.System));
        var recorder = new SubtitleStatusRecorder(TimeProvider.System);
        recorder.RecordSearch(true);
        var subtitlesOn = new SubtitleStatusCheck(
            Microsoft.Extensions.Options.Options.Create(new SubtitleProviderOptions { ApiKey = Sentinel }),
            recorder);
        var ffmpegOff = new FfmpegCheapStatusCheck(Microsoft.Extensions.Options.Options.Create(new ThumbnailOptions { Enabled = false, FfmpegPath = "/bin/ffmpeg" }));
        var ffmpegOn = new FfmpegCheapStatusCheck(Microsoft.Extensions.Options.Options.Create(new ThumbnailOptions { Enabled = true, FfmpegPath = "/bin/ffmpeg" }));
        var localPlayOff = new LocalPlayStatusCheck(Microsoft.Extensions.Options.Options.Create(new FeatureOptions()));
        var localPlayOn = new LocalPlayStatusCheck(Microsoft.Extensions.Options.Options.Create(new FeatureOptions { LocalPlay = true }));

        // act
        var results = await Task.WhenAll(
            ollamaOff.RunAsync(CancellationToken.None),
            ollamaOn.RunAsync(CancellationToken.None),
            subtitlesOff.RunAsync(CancellationToken.None),
            subtitlesOn.RunAsync(CancellationToken.None),
            ffmpegOff.RunAsync(CancellationToken.None),
            ffmpegOn.RunAsync(CancellationToken.None),
            localPlayOff.RunAsync(CancellationToken.None),
            localPlayOn.RunAsync(CancellationToken.None));

        // assert
        results[0].State.ShouldBe(StatusState.Off);
        results[1].State.ShouldBe(StatusState.Ok);
        results[2].State.ShouldBe(StatusState.Off);
        results[2].Summary.ShouldBe("no result recorded yet");
        results[3].State.ShouldBe(StatusState.Ok);
        results[3].Summary.ShouldBe("Subtitle search last succeeded.");
        results[4].State.ShouldBe(StatusState.Off);
        results[4].Summary.ShouldContain("/bin/ffmpeg");
        results[5].State.ShouldBe(StatusState.Ok);
        results[6].State.ShouldBe(StatusState.Off);
        results[6].Fix.ShouldContain("Features:LocalPlay");
        results[7].State.ShouldBe(StatusState.Ok);
        Serialize(results).ShouldNotContain(Sentinel);
    }

    [Fact]
    public async Task LocalPlayCheck_ReadsConfigurationWithoutLaunchingMedia()
    {
        // arrange
        var launcher = Substitute.For<IMediaPlayerLauncher>();
        var check = new LocalPlayStatusCheck(
            Microsoft.Extensions.Options.Options.Create(new FeatureOptions { LocalPlay = true }));

        // act
        var result = await check.RunAsync(CancellationToken.None);

        // assert
        result.State.ShouldBe(StatusState.Ok);
        launcher.DidNotReceive().EnsureEnabled();
        launcher.DidNotReceive().Launch(Arg.Any<LibraryPath>(), Arg.Any<MediaFormat>());
    }

    private static LibraryFolderStatusCheck Check(
        LibraryOptions library,
        SubtitlesOptions subtitles,
        IFileSystem fileSystem) =>
        new(Microsoft.Extensions.Options.Options.Create(library), Microsoft.Extensions.Options.Options.Create(subtitles), fileSystem);

    private static MockFileSystem FileSystem() => new();

    private static IFileSystem ReadableFileSystem()
    {
        var fileSystem = Substitute.For<IFileSystem>();
        fileSystem.Path.IsPathFullyQualified(Root).Returns(true);
        fileSystem.Directory.Exists(Root).Returns(true);
        fileSystem.Directory.EnumerateFileSystemEntries(Root).Returns([]);
        fileSystem.Path.Combine(Root, Arg.Any<string>())
            .Returns(call => $"{Root}/{call.ArgAt<string>(1)}");
        var streamSource = FileSystem();
        streamSource.AddDirectory(Root);
        fileSystem.File.Create(Arg.Any<string>())
            .Returns(_ => streamSource.File.Create($"{Root}/probe.tmp"));
        fileSystem.File.Exists(Arg.Any<string>()).Returns(false);
        return fileSystem;
    }

    private static HealthReport Report(string name, HealthStatus status, string description) =>
        new(
            new Dictionary<string, HealthReportEntry>
            {
                [name] = new HealthReportEntry(status, description, TimeSpan.Zero, null, null),
            },
            TimeSpan.Zero);

    private static string Serialize(params StatusCheck[] checks)
    {
        var options = new JsonSerializerOptions();
        HttpJsonConfiguration.Apply(options);
        return JsonSerializer.Serialize(checks, options);
    }
}
