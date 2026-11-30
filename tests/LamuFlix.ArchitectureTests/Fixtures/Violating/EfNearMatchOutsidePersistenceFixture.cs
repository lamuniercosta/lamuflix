using Microsoft.EntityFrameworkCore;

namespace LamuFlix.ArchitectureTests.Fixtures.Violating;

public sealed class EfNearMatchOutsidePersistenceFixture
{
    public static string ContextName => typeof(DbContext).Name;
}
