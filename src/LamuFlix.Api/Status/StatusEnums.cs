using Ardalis.SmartEnum;

namespace LamuFlix.Api.Status;

public sealed class StatusState : SmartEnum<StatusState, int>
{
    public static readonly StatusState Ok = new("ok", 0);
    public static readonly StatusState Warning = new("warning", 1);
    public static readonly StatusState Failing = new("failing", 2);
    public static readonly StatusState Off = new("off", 3);

    private StatusState(string name, int value)
        : base(name, value)
    {
    }
}

public sealed class StatusKind : SmartEnum<StatusKind, int>
{
    public static readonly StatusKind Cheap = new("cheap", 0);
    public static readonly StatusKind Live = new("live", 1);

    private StatusKind(string name, int value)
        : base(name, value)
    {
    }
}
