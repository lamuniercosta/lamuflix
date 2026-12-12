using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Options;
using LamuFlix.Infrastructure.Adapters;
using LamuFlix.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace LamuFlix.Api;

public static class CastOrderBackfill
{
    public const string Flag = "--backfill-tmdb-cast-order";

    public static async Task<int> RunAsync(IServiceProvider services, TextWriter output, CancellationToken ct)
    {
        var options = services.GetRequiredService<IOptions<TmdbOptions>>().Value;
        if (!options.Enabled || string.IsNullOrWhiteSpace(options.ApiKey))
        {
            await output.WriteLineAsync("cast-order-backfill: TMDb is not configured");
            return 1;
        }

        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LamuFlixDbContext>();
        if ((await DatabaseMigrationPreflight.GetPendingMigrationsAsync(db, ct)).Any())
        {
            await output.WriteLineAsync("cast-order-backfill: database migrations are pending");
            return 1;
        }

        var provider = scope.ServiceProvider.GetRequiredService<TmdbMetadataProvider>();
        return await TmdbCastOrderBackfill.RunAsync(db, provider.FetchCastBillingOrderAsync, output, ct);
    }
}
