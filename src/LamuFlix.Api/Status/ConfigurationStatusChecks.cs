using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Options;
using LamuFlix.Core.Ports;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace LamuFlix.Api.Status;

public sealed class MetadataStatusCheck(
    string name,
    int order,
    bool configured,
    IServiceScopeFactory scopes,
    string fix,
    StatusKind? kind = null) : IStatusCheck
{
    private readonly StatusKind checkKind = kind ?? StatusKind.Cheap;

    public int Order => order;

    public string Name => name;

    public StatusKind Kind => checkKind;

    public string Fix => fix;

    public async Task<StatusCheck> RunAsync(CancellationToken ct)
    {
        if (!configured)
        {
            return Result(StatusState.Off, "The metadata provider is not configured.");
        }

        await using var scope = scopes.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IMovieRepository>();
        var summary = await repository.GetEnrichmentResultSummaryAsync(ct);
        if (summary.FailedCount > 0)
        {
            var category = summary.MostFrequentCategory?.SafeDescription ?? "The enrichment failed.";
            return new StatusCheck(
                Name,
                Kind,
                StatusState.Warning,
                $"Metadata enrichment recorded {summary.FailedCount} failed movies. {category}",
                Fix,
                summary.LatestEnrichedAt);
        }

        if (summary.LatestEnrichedAt is { } lastResultAt)
        {
            return new StatusCheck(
                Name,
                Kind,
                StatusState.Ok,
                "Metadata enrichment last succeeded.",
                Fix,
                lastResultAt);
        }

        return Result(StatusState.Ok, "no result recorded yet");
    }

    private StatusCheck Result(StatusState state, string summary) =>
        new(Name, Kind, state, summary, Fix);
}

public sealed class OllamaStatusCheck(IOptions<OllamaOptions> options) : IStatusCheck
{
    // ReSharper disable once MemberCanBePrivate.Global - Constant is part of the test-visible check vocabulary.
    public const string CheckName = "ollama";
    // ReSharper disable once MemberCanBePrivate.Global - Constant is part of the test-visible check vocabulary.
    public const string FixText = "Check Ollama:Endpoint and Ollama:ModelName, then run live checks.";

    public int Order => 9;

    public string Name => CheckName;

    public StatusKind Kind => StatusKind.Cheap;

    public string Fix => FixText;

    public Task<StatusCheck> RunAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var configured = !string.IsNullOrWhiteSpace(options.Value.Endpoint)
            && !string.IsNullOrWhiteSpace(options.Value.ModelName);
        return Task.FromResult(configured
            ? new StatusCheck(Name, Kind, StatusState.Ok, "Ollama endpoint and model are configured.", Fix)
            : new StatusCheck(Name, Kind, StatusState.Off, "Ollama endpoint or model is not configured.", Fix));
    }
}

public sealed class SubtitleStatusCheck(
    IOptions<SubtitleProviderOptions> provider,
    ISubtitleStatusRecorder recorder,
    StatusKind? kind = null) : IStatusCheck
{
    // ReSharper disable once MemberCanBePrivate.Global - Constant is part of the test-visible check vocabulary.
    public const string CheckName = "subtitles";
    // ReSharper disable once MemberCanBePrivate.Global - Constant is part of the test-visible check vocabulary.
    public const string FixText = "Set Subtitles:OpenSubtitles:ApiKey to enable subtitle acquisition.";

    private readonly StatusKind checkKind = kind ?? StatusKind.Cheap;

    public int Order => 10;

    public string Name => CheckName;

    public StatusKind Kind => checkKind;

    public string Fix => FixText;

    public Task<StatusCheck> RunAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var configured = !string.IsNullOrWhiteSpace(provider.Value.ApiKey);
        var lastResult = recorder.Current;
        if (lastResult is null)
        {
            return Task.FromResult(new StatusCheck(
                Name,
                Kind,
                configured ? StatusState.Ok : StatusState.Off,
                "no result recorded yet",
                Fix));
        }

        return Task.FromResult(new StatusCheck(
            Name,
            Kind,
            configured ? StatusState.Ok : StatusState.Failing,
            lastResult.Summary,
            Fix,
            lastResult.RecordedAt));
    }
}

public sealed class FfmpegCheapStatusCheck(IOptions<ThumbnailOptions> options) : IStatusCheck
{
    // ReSharper disable once MemberCanBePrivate.Global - Constant is part of the test-visible check vocabulary.
    public const string CheckName = "ffmpeg";
    // ReSharper disable once MemberCanBePrivate.Global - Constant is part of the test-visible check vocabulary.
    public const string FixText = "Check Thumbnails:Enabled and Thumbnails:FfmpegPath before running live checks.";

    public int Order => 11;

    public string Name => CheckName;

    public StatusKind Kind => StatusKind.Cheap;

    public string Fix => FixText;

    public Task<StatusCheck> RunAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(options.Value.Enabled
            ? new StatusCheck(
                Name,
                Kind,
                StatusState.Ok,
                $"ffmpeg is enabled. Configured path: {options.Value.FfmpegPath}.",
                Fix)
            : new StatusCheck(
                Name,
                Kind,
                StatusState.Off,
                $"ffmpeg is disabled. Configured path: {options.Value.FfmpegPath}.",
                Fix));
    }
}

public sealed class LocalPlayStatusCheck(IOptions<FeatureOptions> options, StatusKind? kind = null) : IStatusCheck
{
    // ReSharper disable once MemberCanBePrivate.Global - Constant is part of the test-visible check vocabulary.
    public const string CheckName = "LocalPlay";
    // ReSharper disable once MemberCanBePrivate.Global - Constant is part of the test-visible check vocabulary.
    public const string FixText = "Set Features:LocalPlay to true to enable local playback.";
    // ReSharper disable once MemberCanBePrivate.Global - Constant is part of the test-visible check vocabulary.
    public const string EnabledFixText = "Check Features:LocalPlay if local playback is refused.";

    private readonly StatusKind checkKind = kind ?? StatusKind.Cheap;

    public int Order => 12;

    public string Name => CheckName;

    public StatusKind Kind => checkKind;

    public string Fix => options.Value.LocalPlay ? EnabledFixText : FixText;

    public Task<StatusCheck> RunAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(options.Value.LocalPlay
            ? new StatusCheck(Name, Kind, StatusState.Ok, "Local playback is enabled.", Fix)
            : new StatusCheck(Name, Kind, StatusState.Off, "Local playback is disabled.", Fix));
    }
}
