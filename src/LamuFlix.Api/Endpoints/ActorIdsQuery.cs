using System;
using System.Collections.Generic;
using System.Globalization;

namespace LamuFlix.Api.Endpoints;

internal static class ActorIdsQuery
{
    internal const string Key = "actorIds";
    private const string IntegerMessageText = "'actorIds' must be an integer.";

    internal static void Parse(IEnumerable<string?>? raw, ICollection<int> target, Action<string, string> fail)
    {
        if (raw is null)
        {
            return;
        }

        foreach (var item in raw)
        {
            if (int.TryParse(item, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
            {
                target.Add(parsed);
                continue;
            }

            fail(Key, IntegerMessageText);
        }
    }
}
