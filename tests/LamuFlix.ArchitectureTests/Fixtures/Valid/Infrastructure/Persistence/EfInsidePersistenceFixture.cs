using Microsoft.EntityFrameworkCore;

namespace LamuFlix.ArchitectureTests.Fixtures.Valid.Infrastructure.Persistence;

public sealed class EfInsidePersistenceFixture
{
    public static string ContextName => typeof(DbContext).Name;
}
