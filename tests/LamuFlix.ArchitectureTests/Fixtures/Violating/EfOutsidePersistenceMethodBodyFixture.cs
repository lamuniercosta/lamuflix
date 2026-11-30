using Microsoft.EntityFrameworkCore;

namespace LamuFlix.ArchitectureTests.Fixtures.Violating;

public sealed class EfOutsidePersistenceMethodBodyFixture
{
    public static string ContextName() => typeof(DbContext).FullName ?? string.Empty;
}
