using System;

namespace LamuFlix.Core.Pipeline;

public sealed class FeatureDisabledException : Exception
{
    public FeatureDisabledException(string message, ProblemReason? reason = null)
        : base(message)
    {
        Reason = reason ?? ProblemReason.LocalPlayDisabled;
    }

    public ProblemReason Reason { get; }
}
