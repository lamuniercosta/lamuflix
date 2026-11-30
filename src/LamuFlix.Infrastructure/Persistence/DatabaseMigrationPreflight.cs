using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;

namespace LamuFlix.Infrastructure.Persistence;

public static class DatabaseMigrationPreflight
{
    public static async Task<IReadOnlyList<string>> GetPendingMigrationsAsync(
        LamuFlixDbContext context,
        CancellationToken cancellationToken)
    {
        var pending = await context.Database.GetPendingMigrationsAsync(cancellationToken);
        return [.. pending];
    }
}
