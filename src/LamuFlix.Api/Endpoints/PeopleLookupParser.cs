using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using LamuFlix.Core.Library;
using LamuFlix.Core.Pipeline;
using Microsoft.AspNetCore.Http;

namespace LamuFlix.Api.Endpoints;

internal static class PeopleLookupParser
{
    private const string SearchKey = "search";
    private const string LimitKey = "limit";
    private const string MovieIdKey = "movieId";
    private const string SelectorsKey = "selectors";
    private const int DefaultLimit = 8;
    private const int MinLimit = 1;
    private const int MaxLimit = 50;
    private const int MaxSearchLength = 200;

    internal static PersonLookup? Parse(IQueryCollection query)
    {
        ArgumentNullException.ThrowIfNull(query);
        var state = new ParseState(query);
        var lookup = state.Build();
        state.ThrowIfInvalid();
        return lookup;
    }

    private sealed class ParseState(IQueryCollection query)
    {
        private readonly Dictionary<string, List<string>> errors = new(StringComparer.Ordinal);

        private bool HasErrors => errors.Count > 0;

        internal PersonLookup? Build()
        {
            var search = ReadSingle(SearchKey);
            var limit = ReadSingle(LimitKey);
            var movieId = ReadSingle(MovieIdKey);
            var actorIds = ReadActorIds();
            EnsureExclusive(search.Present, actorIds.Present, movieId.Present);
            var searchLookup = BuildSearch(search, limit);
            var actorLookup = BuildActorIds(actorIds);
            var movieLookup = BuildMovie(movieId);
            return searchLookup ?? actorLookup ?? movieLookup;
        }

        internal void ThrowIfInvalid()
        {
            if (!HasErrors)
            {
                return;
            }

            throw new ValidationException(
                errors.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray(), StringComparer.Ordinal));
        }

        private SingleValue ReadSingle(string key)
        {
            if (!query.TryGetValue(key, out var values))
            {
                return new SingleValue(false, string.Empty);
            }

            if (values.Count != 1)
            {
                Fail(key, $"'{key}' must be supplied at most once.");
                return new SingleValue(true, string.Empty);
            }

            return new SingleValue(true, values[0] ?? string.Empty);
        }

        private ActorValues ReadActorIds()
        {
            if (!query.TryGetValue(ActorIdsQuery.Key, out var values))
            {
                return new ActorValues(false, null);
            }

            return new ActorValues(true, [.. values.Select(value => value ?? string.Empty)]);
        }

        private void EnsureExclusive(bool hasSearch, bool hasActorIds, bool hasMovieId)
        {
            var count = (hasSearch ? 1 : 0) + (hasActorIds ? 1 : 0) + (hasMovieId ? 1 : 0);
            if (count > 1)
            {
                Fail(SelectorsKey, "Only one of 'search', 'actorIds' or 'movieId' may be supplied.");
            }
        }

        private PersonLookup? BuildSearch(SingleValue search, SingleValue limit)
        {
            var limitValue = ParseLimit(limit);
            if (!search.Present)
            {
                if (limit.Present)
                {
                    Fail(LimitKey, "'limit' requires 'search'.");
                }

                return null;
            }

            var text = search.Value.Trim();
            ValidateSearchText(text);
            return HasErrors ? null : new PersonLookup.Search(text, limitValue);
        }

        private int ParseLimit(SingleValue limit)
        {
            if (!limit.Present)
            {
                return DefaultLimit;
            }

            if (!TryParseInt(limit.Value, out var value))
            {
                Fail(LimitKey, "'limit' must be an integer from 1 to 50.");
                return DefaultLimit;
            }

            if (value < MinLimit || value > MaxLimit)
            {
                Fail(LimitKey, "'limit' must be an integer from 1 to 50.");
                return DefaultLimit;
            }

            return value;
        }

        private void ValidateSearchText(string text)
        {
            if (text.Length == 0)
            {
                Fail(SearchKey, "'search' must not be empty.");
                return;
            }

            if (text.Length > MaxSearchLength)
            {
                Fail(SearchKey, "'search' must be at most 200 characters.");
            }
        }

        private PersonLookup? BuildActorIds(ActorValues actorValues)
        {
            if (!actorValues.Present)
            {
                return null;
            }

            var ids = new List<int>();
            ActorIdsQuery.Parse(actorValues.Values, ids, Fail);
            return HasErrors ? null : new PersonLookup.ByIds(ids);
        }

        private PersonLookup? BuildMovie(SingleValue movieId)
        {
            if (!movieId.Present)
            {
                return null;
            }

            if (!TryParseInt(movieId.Value, out var value))
            {
                Fail(MovieIdKey, "'movieId' must be an integer.");
                return null;
            }

            return HasErrors ? null : new PersonLookup.MovieCast(value);
        }

        private static bool TryParseInt(string raw, out int value) =>
            int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);

        private void Fail(string key, string message)
        {
            if (!errors.TryGetValue(key, out var messages))
            {
                messages = [];
                errors[key] = messages;
            }

            messages.Add(message);
        }
    }

    private readonly record struct SingleValue(bool Present, string Value);

    private readonly record struct ActorValues(bool Present, string[]? Values);
}
