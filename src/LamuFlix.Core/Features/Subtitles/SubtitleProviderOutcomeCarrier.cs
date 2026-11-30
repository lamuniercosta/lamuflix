using System;
using System.Collections.Generic;
using LamuFlix.Core.Ports;

namespace LamuFlix.Core.Features.Subtitles;

public static class SubtitleProviderOutcomeCarrier
{
    private const string DataKey = "LamuFlix.Subtitles.SettledProviderOutcomes";

    public static void Attach(Exception exception, IReadOnlyList<SubtitleProviderOutcome> outcomes)
    {
        ArgumentNullException.ThrowIfNull(exception);
        ArgumentNullException.ThrowIfNull(outcomes);
        exception.Data[DataKey] = outcomes;
    }

    public static bool TryRead(Exception? exception, out IReadOnlyList<SubtitleProviderOutcome> outcomes)
    {
        if (exception?.Data[DataKey] is IReadOnlyList<SubtitleProviderOutcome> found && found.Count > 0)
        {
            outcomes = found;
            return true;
        }

        outcomes = [];
        return false;
    }
}
