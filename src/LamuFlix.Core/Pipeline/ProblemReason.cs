using Ardalis.SmartEnum;

namespace LamuFlix.Core.Pipeline;

public sealed class ProblemReason : SmartEnum<ProblemReason, int>
{
    public static readonly ProblemReason LocalPlayDisabled = new("local_play_disabled", 0);
    public static readonly ProblemReason LocalPlayNotLocal = new("local_play_not_local", 1);
    public static readonly ProblemReason LibraryRootMissing = new("library_root_missing", 2);

    private ProblemReason(string name, int value)
        : base(name, value)
    {
    }
}
