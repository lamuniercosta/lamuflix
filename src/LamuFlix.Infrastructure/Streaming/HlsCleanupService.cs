using System;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Ports;
using Microsoft.Extensions.Hosting;

namespace LamuFlix.Infrastructure.Streaming;

internal sealed class HlsCleanupService(
    IStreamConversionService conversionService,
    TimeProvider timeProvider) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await conversionService.CleanupAsync(stoppingToken).ConfigureAwait(false);
        while (!stoppingToken.IsCancellationRequested)
        {
            await Task.Delay(TimeSpan.FromMinutes(1), timeProvider, stoppingToken).ConfigureAwait(false);
            await conversionService.CleanupAsync(stoppingToken).ConfigureAwait(false);
        }
    }
}
