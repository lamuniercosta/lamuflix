using LamuFlix.Core.Options;

namespace LamuFlix.UnitTests;

public sealed class DatabaseOptionsTests
{
    [Fact]
    public void Default_ApplyMigrationsOnStartup_IsFalse()
    {
        // arrange
        var options = new DatabaseOptions();

        // act
        var applyMigrations = options.ApplyMigrationsOnStartup;

        // assert
        applyMigrations.ShouldBeFalse();
    }
}
