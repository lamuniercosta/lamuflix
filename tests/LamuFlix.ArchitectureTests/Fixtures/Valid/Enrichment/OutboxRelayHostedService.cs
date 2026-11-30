using Microsoft.EntityFrameworkCore;

namespace LamuFlix.ArchitectureTests.Fixtures.Valid.Enrichment;

public sealed class OutboxRelayHostedService
{
    public static string ContextName => typeof(DbContext).Name;
}
