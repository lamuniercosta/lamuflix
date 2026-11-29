using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Ports;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace LamuFlix.Infrastructure.Streaming;

internal sealed class HlsCleanupService(
    IStreamConversionService conversionService,
    TimeProvider timeProvider,
    ILogger<HlsCleanupService>? logger = null) : BackgroundService
{
    private readonly ILogger<HlsCleanupService> logger =
        logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<HlsCleanupService>.Instance;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await RunCleanupAsync(stoppingToken).ConfigureAwait(false);
        while (!stoppingToken.IsCancellationRequested)
        {
            await Task.Delay(TimeSpan.FromMinutes(1), timeProvider, stoppingToken).ConfigureAwait(false);
            await RunCleanupAsync(stoppingToken).ConfigureAwait(false);
        }
    }

    private async Task RunCleanupAsync(CancellationToken stoppingToken)
    {
        try
        {
            await conversionService.CleanupAsync(stoppingToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            HlsStreamingLog.CleanupFailed(this.logger, exception.Message);
        }
    }
}
