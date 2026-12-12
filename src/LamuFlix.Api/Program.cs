using System;
using System.IO.Abstractions;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Api;
using LamuFlix.Api.Endpoints;
using LamuFlix.Api.ExceptionHandling;
using LamuFlix.Api.Status;
using LamuFlix.Core.Options;
using LamuFlix.Core.Ports;
using LamuFlix.Infrastructure.Adapters;
using LamuFlix.Infrastructure.Enrichment;
using LamuFlix.Infrastructure.Persistence;
using LamuFlix.Infrastructure.Playback;
using LamuFlix.Infrastructure.RabbitMq;
using LamuFlix.Infrastructure.Streaming;
using LamuFlix.Infrastructure.Thumbnails;
using LamuFlix.ServiceDefaults;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Scalar.AspNetCore;

const string CorsPolicyName = "DevSpa";
const string DevServerOrigin = "http://localhost:5173";

if (Array.Exists(args, argument => argument.StartsWith(CastOrderBackfill.Flag, StringComparison.Ordinal))
    && (args.Length != 1 || args[0] != CastOrderBackfill.Flag))
{
    Console.Error.WriteLine("cast-order-backfill: invalid arguments");
    Environment.ExitCode = 2;
    return;
}

if (BackfillOperatorMode.IsRequested(args) && !BackfillOperatorMode.TryParse(args, out var operatorError))
{
    Console.Error.WriteLine(string.Concat("tmdb-backfill: refused reason=malformed-invocation ", operatorError));
    Environment.ExitCode = 2;
    return;
}

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();
builder.Services.AddOptions<DatabaseOptions>()
    .BindConfiguration(DatabaseOptions.SectionName)
    .ValidateDataAnnotations()
    .ValidateOnStart();
builder.Services.AddHostedService<LocalPlayListenerValidationHostedService>();
builder.Services.AddLamuFlixPersistence(builder.Configuration);
builder.Services.AddMovieCatalog();
builder.Services.AddMetadataProvider();
builder.Services.AddOllamaEmbeddingGenerator();
builder.Services.AddLamuFlixRabbitMq();
builder.Services.AddLamuFlixPlayback();
builder.Services.AddLamuFlixThumbnails();
builder.Services.AddLamuFlixStreaming();
builder.Services.AddLamuFlixHandlers();
builder.Services.AddLamuFlixOutboxRelay();
builder.Services.AddHostedService<StrandedMovieSweeper>();
builder.Services.AddCors(options => options.AddPolicy(
    CorsPolicyName,
    policy => policy.WithOrigins(DevServerOrigin).AllowAnyMethod().AllowAnyHeader().WithExposedHeaders("Location")));
builder.Services.ConfigureHttpJsonOptions(options => HttpJsonConfiguration.Apply(options.SerializerOptions));
builder.Services.AddSignalR()
    .AddJsonProtocol(static options => HttpJsonConfiguration.Apply(options.PayloadSerializerOptions));
builder.Services.AddSingleton<IEnrichmentStatusNotifier, SignalREnrichmentStatusNotifier>();
builder.Services.TryAddSingleton<IFileSystem, FileSystem>();
builder.Services.AddSingleton<ISubtitleStatusRecorder, SubtitleStatusRecorder>();
builder.Services.AddSingleton(static provider => StatusResponseMetadata.FromEnvironment(
    provider.GetRequiredService<IOptions<ProviderKeyOptions>>().Value.KeySet));
builder.Services.AddHttpClient(StatusLiveHttpClient.Name);
builder.Services.AddScoped<IStatusCheck, LibraryFolderStatusCheck>();
builder.Services.AddScoped<IStatusCheck, PostgresStatusCheck>();
builder.Services.AddScoped<IStatusCheck, RabbitMqStatusCheck>();
builder.Services.AddScoped<IStatusCheck, OutboxRelayStatusCheck>();
builder.Services.AddScoped<IStatusCheck, EnrichmentConsumerStatusCheck>();
builder.Services.AddScoped<IStatusCheck, FeaturesConsumerStatusCheck>();
builder.Services.AddScoped<IStatusCheck>(static provider => MetadataStatusCheckFor(provider, StatusKind.Cheap));
builder.Services.AddScoped<IStatusCheck>(static provider => MetadataStatusCheckFor(provider, StatusKind.Cheap, "tmdb"));
builder.Services.AddScoped<IStatusCheck, OllamaStatusCheck>();
builder.Services.AddScoped<IStatusCheck>(static provider => new SubtitleStatusCheck(
    provider.GetRequiredService<IOptions<SubtitleProviderOptions>>(),
    provider.GetRequiredService<ISubtitleStatusRecorder>()));
builder.Services.AddScoped<IStatusCheck, FfmpegCheapStatusCheck>();
builder.Services.AddScoped<IStatusCheck>(static provider => new LocalPlayStatusCheck(
    provider.GetRequiredService<IOptions<FeatureOptions>>()));
builder.Services.AddScoped<IStatusCheck, TmdbLiveStatusCheck>();
builder.Services.AddScoped<IStatusCheck, OllamaLiveStatusCheck>();
builder.Services.AddScoped<IStatusCheck, PostgresLiveStatusCheck>();
builder.Services.AddScoped<IStatusCheck, RabbitMqLiveStatusCheck>();
builder.Services.AddScoped<IStatusCheck>(static provider => new SubtitleStatusCheck(
    provider.GetRequiredService<IOptions<SubtitleProviderOptions>>(),
    provider.GetRequiredService<ISubtitleStatusRecorder>(),
    StatusKind.Live));
builder.Services.AddScoped<IStatusCheck, FfmpegLiveStatusCheck>();
builder.Services.AddScoped<IStatusCheck>(static provider => new LocalPlayStatusCheck(
    provider.GetRequiredService<IOptions<FeatureOptions>>(),
    StatusKind.Live));
builder.Services.AddSingleton<LiveStatusFlight>();
builder.Services.AddScoped<StatusRunner>();
builder.Services.AddProblemDetails(static options =>
    options.CustomizeProblemDetails = ProblemDetailsTraceId.Apply);
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddOpenApi("v1", static options =>
{
    options.AddDocumentTransformer(
        static (document, _, _) => OpenApiDocumentNormalizer.NormalizeAsync(document));
    options.AddSchemaTransformer<EnrichmentStatusSchemaTransformer>();
    options.AddSchemaTransformer<StatusStateSchemaTransformer>();
    options.AddSchemaTransformer<StatusKindSchemaTransformer>();
    options.AddSchemaTransformer<ProblemDetailsSchemaTransformer>();
    options.AddSchemaTransformer<OutsideLibraryChoiceSchemaTransformer>();
    options.AddDocumentTransformer<EnrichmentHubSchemaTransformer>();
    options.AddOperationTransformer<BrowseMoviesOperationTransformer>();
    options.AddOperationTransformer<RecommendationsOperationTransformer>();
    options.AddOperationTransformer<StreamProblemOperationTransformer>();
});
var app = builder.Build();
LogProviderKeySets(app);
if (args.Length == 1 && args[0] == CastOrderBackfill.Flag)
{
    using var cancellation = new CancellationTokenSource();
    Console.CancelKeyPress += (_, eventArgs) =>
    {
        eventArgs.Cancel = true;
        // ReSharper disable once AccessToDisposedClosure - the handler runs only during the awaited operator invocation.
        cancellation.Cancel();
    };
    Environment.ExitCode = await CastOrderBackfill.RunAsync(app.Services, Console.Out, cancellation.Token);
    return;
}

if (BackfillOperatorMode.IsRequested(args))
{
    using var operatorCancellation = new CancellationTokenSource();
    Console.CancelKeyPress += (_, eventArgs) =>
    {
        eventArgs.Cancel = true;
        // ReSharper disable once AccessToDisposedClosure - the handler fires only during the awaited RunAsync below, before disposal at process exit.
        operatorCancellation.Cancel();
    };
    Environment.ExitCode = await BackfillOperatorMode.RunAsync(
        app.Services,
        Console.Out,
        operatorCancellation.Token);
    return;
}

if (app.Services.GetRequiredService<IOptions<DatabaseOptions>>().Value.ApplyMigrationsOnStartup)
{
    using var migrationScope = app.Services.CreateScope();
    migrationScope.ServiceProvider.GetRequiredService<LamuFlixDbContext>().Database.Migrate();
}

await RunLibraryPathGateAsync(app);

app.UseExceptionHandler(new ExceptionHandlerOptions
{
    SuppressDiagnosticsCallback = static context => GlobalExceptionHandler.ShouldSuppressDiagnostics(context.Exception),
});
app.UseStatusCodePages();
app.UseCors(CorsPolicyName);
app.MapDefaultEndpoints();
app.MapApiEndpoints();
app.MapHub<EnrichmentHub>("/hubs/enrichment");

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.Run();

static MetadataStatusCheck MetadataStatusCheckFor(IServiceProvider provider, StatusKind kind, string name = "omdb") =>
    new(
        name,
        name == "omdb" ? 7 : 8,
        name == "omdb"
            ? !string.IsNullOrWhiteSpace(provider.GetRequiredService<IOptions<OmdbOptions>>().Value.ApiKey)
            : provider.GetRequiredService<IOptions<TmdbOptions>>().Value.Enabled
                && !string.IsNullOrWhiteSpace(provider.GetRequiredService<IOptions<TmdbOptions>>().Value.ApiKey),
        provider.GetRequiredService<IServiceScopeFactory>(),
        name == "omdb" ? "Check Omdb:ApiKey." : "Check Tmdb:Enabled and Tmdb:ApiKey.",
        kind);

static void LogProviderKeySets(WebApplication app)
{
    var keySet = app.Services.GetRequiredService<IOptions<ProviderKeyOptions>>().Value.KeySet;

    var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("ProviderKeyStartup");
    ProviderKeyStartupLog.LogProviderKeySets(
        logger,
        app.Configuration,
        keySet,
        app.Environment.IsDevelopment());
}

static async Task RunLibraryPathGateAsync(WebApplication app)
{
    await using var gateScope = app.Services.CreateAsyncScope();
    var gate = gateScope.ServiceProvider.GetRequiredService<MovieLibraryPathMigrationGate>();
    await gate.RunAsync(CancellationToken.None);
}
