using System;
using System.IO.Abstractions;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Options;
using LamuFlix.Infrastructure.Thumbnails;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace LamuFlix.Api.Status;

public static class StatusLiveHttpClient
{
    public const string Name = "status-live";
}

public sealed class TmdbLiveStatusCheck(
    IHttpClientFactory httpClientFactory,
    IOptions<TmdbOptions> options) : IStatusCheck
{
    private const string CheckName = "tmdb";
    private const string FixText = "Check Tmdb:Enabled and Tmdb:ApiKey, then run live checks.";

    public int Order => 8;

    public string Name => CheckName;

    public StatusKind Kind => StatusKind.Live;

    public string Fix => FixText;

    public async Task<StatusCheck> RunAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var configuration = options.Value;
        if (!configuration.Enabled || string.IsNullOrWhiteSpace(configuration.ApiKey))
        {
            return Result(StatusState.Off, "TMDb configuration is not enabled.");
        }

        var client = httpClientFactory.CreateClient(StatusLiveHttpClient.Name);
        client.BaseAddress = new Uri(NormalizeBaseUrl(configuration.BaseUrl));
        using var response = await client.GetAsync(
            string.Concat("configuration?api_key=", Uri.EscapeDataString(configuration.ApiKey)),
            ct);
        return response.IsSuccessStatusCode
            ? Result(StatusState.Ok, "The TMDb configuration endpoint responded.")
            : Result(StatusState.Failing, $"The TMDb configuration probe returned {(int)response.StatusCode}.");
    }

    private static string NormalizeBaseUrl(string baseUrl) =>
        baseUrl.EndsWith('/') ? baseUrl : string.Concat(baseUrl, "/");

    private StatusCheck Result(StatusState state, string summary) =>
        new(Name, Kind, state, summary, Fix);
}

public sealed class OllamaLiveStatusCheck(
    IEmbeddingGenerator<string, Embedding<float>> generator,
    IOptions<OllamaOptions> options) : IStatusCheck
{
    private const string CheckName = "ollama";
    private const string FixText = "Check Ollama:Endpoint and Ollama:ModelName, then run live checks.";

    public int Order => 9;

    public string Name => CheckName;

    public StatusKind Kind => StatusKind.Live;

    public string Fix => FixText;

    public async Task<StatusCheck> RunAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var configuration = options.Value;
        if (string.IsNullOrWhiteSpace(configuration.Endpoint)
            || string.IsNullOrWhiteSpace(configuration.ModelName))
        {
            return Result(StatusState.Off, "Ollama endpoint or model is not configured.");
        }

        _ = await generator.GenerateAsync(["status probe"], cancellationToken: ct);
        return Result(StatusState.Ok, "Ollama answered an embedding probe on the configured model.");
    }

    private StatusCheck Result(StatusState state, string summary) =>
        new(Name, Kind, state, summary, Fix);
}

public sealed class PostgresLiveStatusCheck(HealthCheckService healthCheckService)
    : RegisteredHealthStatusCheck(
        healthCheckService,
        "postgres",
        2,
        "Check the database connection string and that Postgres is running.",
        StatusKind.Live)
{
    protected override string Label => "Postgres";
}

public sealed class RabbitMqLiveStatusCheck(HealthCheckService healthCheckService)
    : RegisteredHealthStatusCheck(
        healthCheckService,
        "rabbitmq",
        3,
        "Check RabbitMq:HostName and that the broker is running.",
        StatusKind.Live)
{
    protected override string Label => "RabbitMQ";
}

public sealed class FfmpegLiveStatusCheck(
    IOptions<ThumbnailOptions> options,
    IFileSystem fileSystem,
    IProcessRunner processRunner) : IStatusCheck
{
    private const string CheckName = "ffmpeg";
    private const string FixText = "Check Thumbnails:Enabled and Thumbnails:FfmpegPath before running live checks.";
    private const string ProbeArgument = "-version";
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(5);

    private const int MaxSummaryLength = 160;

    public int Order => 11;

    public string Name => CheckName;

    public StatusKind Kind => StatusKind.Live;

    public string Fix => FixText;

    public async Task<StatusCheck> RunAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var configuration = options.Value;
        if (!configuration.Enabled)
        {
            return Result(StatusState.Off, "ffmpeg is disabled; no process was started.");
        }

        if (string.IsNullOrWhiteSpace(configuration.FfmpegPath)
            || !fileSystem.File.Exists(configuration.FfmpegPath))
        {
            return Result(
                StatusState.Failing,
                $"ffmpeg was not found at the configured path: {configuration.FfmpegPath}.");
        }

        var result = await processRunner.RunAsync(
            configuration.FfmpegPath,
            [ProbeArgument],
            ProbeTimeout,
            ct);
        if (!result.Success)
        {
            return Result(
                StatusState.Failing,
                result.FailureReason == "TimedOut"
                    ? "The ffmpeg probe timed out after 5 seconds."
                    : "The ffmpeg probe did not complete.");
        }

        var firstLine = FirstLine(result.StandardOutput);
        return Result(
            StatusState.Ok,
            firstLine is null
                ? "ffmpeg answered the version probe."
                : string.Concat("ffmpeg version probe: ", firstLine));
    }

    private static string? FirstLine(string output)
    {
        var line = output.Split('\n', 2)[0].Trim('\r', '\n', ' ', '\t');
        if (line.Length == 0)
        {
            return null;
        }

        return line.Length <= MaxSummaryLength ? line : string.Concat(line[..MaxSummaryLength], "...");
    }

    private StatusCheck Result(StatusState state, string summary) =>
        new(Name, Kind, state, summary, Fix);
}
