using System;
using System.Collections.Immutable;
using System.Linq;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Library;
using LamuFlix.Infrastructure.Persistence.Records;
using Microsoft.EntityFrameworkCore;

namespace LamuFlix.Infrastructure.Persistence;

public static class MovieRecordQueryExtensions
{
    private static readonly decimal[] RatingValues = CreateRatingValues();

    public static IQueryable<MovieRecord> WhereText(this IQueryable<MovieRecord> query, string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return query;
        }

        return query.Where(movie => EF.Functions.ILike(movie.Title, LikePattern(text), "\\"));
    }

    internal static string LikePattern(string text) =>
        $"%{EscapeLikeText(text)}%";

    private static string EscapeLikeText(string text) =>
        text.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");

    public static IQueryable<MovieRecord> WhereGenres(this IQueryable<MovieRecord> query, ImmutableArray<int> ids) =>
        ids.IsDefaultOrEmpty ? query : query.Where(movie => movie.Genres.Any(genre => ids.Contains(genre.Id)));

    public static IQueryable<MovieRecord> WhereActors(this IQueryable<MovieRecord> query, ImmutableArray<int> ids) =>
        ids.IsDefaultOrEmpty ? query : query.Where(movie => movie.Actors.Any(actor => ids.Contains(actor.Id))
            || movie.FullCast.Any(actor => ids.Contains(actor.Id)));

    public static IQueryable<MovieRecord> WhereDirector(this IQueryable<MovieRecord> query, int? directorId) =>
        directorId is null ? query : query.Where(movie => movie.Directors.Any(director => director.Id == directorId.Value));

    public static IQueryable<MovieRecord> WhereRuntime(this IQueryable<MovieRecord> query, RuntimeRange? range)
    {
        if (range is null)
        {
            return query;
        }

        var bounded = ApplyRuntimeBounds(query.Where(movie => movie.RuntimeMinutes != null), range);
        return range.IncludeUnknown
            ? query.Where(movie => movie.RuntimeMinutes == null).Concat(bounded)
            : bounded;
    }

    public static IQueryable<MovieRecord> WhereYear(this IQueryable<MovieRecord> query, YearRange? range)
    {
        if (range is null)
        {
            return query;
        }

        return ApplyYearBounds(query.Where(movie => movie.ReleaseYear != null), range);
    }

    public static IQueryable<MovieRecord> WhereRating(this IQueryable<MovieRecord> query, RatingRange? range)
    {
        if (range is null)
        {
            return query;
        }

        return ApplyRatingBounds(query.Where(movie => movie.ImdbRating != null), range);
    }

    public static IQueryable<MovieRecord> WhereStatuses(this IQueryable<MovieRecord> query, ImmutableArray<EnrichmentStatus> statuses) =>
        statuses.IsDefaultOrEmpty ? query : query.Where(movie => statuses.Contains(movie.Status));

    public static IQueryable<MovieRecord> WhereInWatchlist(this IQueryable<MovieRecord> query, bool? inWatchlist) =>
        inWatchlist is null ? query : query.Where(movie => movie.IsInWatchlist == inWatchlist.Value);

    public static IQueryable<MovieRecord> WhereFolderCollection(this IQueryable<MovieRecord> query, string? folderCollection)
    {
        if (folderCollection is null)
        {
            return query;
        }

        var escaped = folderCollection
            .ToUpperInvariant()
            .Replace("\\", "\\\\")
            .Replace("%", "\\%")
            .Replace("_", "\\_");
        var prefix = $"{escaped}/%";
        return query.Where(movie => EF.Functions.ILike(movie.LibraryPathKey ?? string.Empty, prefix, "\\"));
    }

    public static IOrderedQueryable<MovieRecord> OrderByMovieSort(
        this IQueryable<MovieRecord> query,
        MovieSort sort,
        SortDirection direction) =>
        sort == MovieSort.Title ? OrderByTitle(query, direction)
        : sort == MovieSort.Year ? OrderByYear(query, direction)
        : sort == MovieSort.Rating ? OrderByRating(query, direction)
        : sort == MovieSort.Added ? OrderByAdded(query, direction)
        : OrderByRuntime(query, direction);

    private static IQueryable<MovieRecord> ApplyRuntimeBounds(IQueryable<MovieRecord> query, RuntimeRange range)
    {
        if (!TryResolveRuntimeLower(range.Min, out var lower))
        {
            return NoMovies(query);
        }

        if (!TryResolveRuntimeUpper(range.Max, out var upper))
        {
            return NoMovies(query);
        }

        return FilterByRuntime(query, lower, upper);
    }

    private static IQueryable<MovieRecord> ApplyYearBounds(IQueryable<MovieRecord> query, YearRange range)
    {
        var now = TimeProvider.System.GetUtcNow();
        if (!TryResolveYearLower(range.Min, now, out var lower))
        {
            return NoMovies(query);
        }

        if (!TryResolveYearUpper(range.Max, now, out var upper))
        {
            return NoMovies(query);
        }

        return FilterByYear(query, lower, upper);
    }

    private static IQueryable<MovieRecord> ApplyRatingBounds(IQueryable<MovieRecord> query, RatingRange range)
    {
        if (!TryResolveRatingBounds(range, out var lower, out var upper))
        {
            return NoMovies(query);
        }

        if (IsImpossibleRatingRange(lower, upper))
        {
            return NoMovies(query);
        }

        return FilterByRating(query, lower, upper);
    }

    private static bool TryResolveRatingBounds(RatingRange range, out ImdbRating? lower, out ImdbRating? upper)
    {
        if (!TryResolveRatingLower(range.Min, out lower))
        {
            upper = null;
            return false;
        }

        return TryResolveRatingUpper(range.Max, out upper);
    }

    private static bool IsImpossibleRatingRange(ImdbRating? lower, ImdbRating? upper) =>
        lower is not null && upper is not null && lower.Value > upper.Value;

    private static IQueryable<MovieRecord> FilterByRating(IQueryable<MovieRecord> query, ImdbRating? lower, ImdbRating? upper)
    {
        if (lower is null && upper is null)
        {
            return query;
        }

        var allowed = BuildAllowedRatings(lower, upper);
        return query.Where(movie => allowed.Contains(movie.ImdbRating));
    }

    private static ImdbRating[] BuildAllowedRatings(ImdbRating? lower, ImdbRating? upper) =>
        [.. RatingValues
            .Where(value => IsRatingAllowed(value, lower, upper))
            .Select(value => new ImdbRating(value))];

    private static bool IsRatingAllowed(decimal value, ImdbRating? lower, ImdbRating? upper) =>
        IsAboveRatingLower(value, lower) && IsBelowRatingUpper(value, upper);

    private static bool IsAboveRatingLower(decimal value, ImdbRating? lower) =>
        lower is null || value >= lower.Value;

    private static bool IsBelowRatingUpper(decimal value, ImdbRating? upper) =>
        upper is null || value <= upper.Value;

    private static decimal[] CreateRatingValues()
    {
        var values = new decimal[101];
        for (var index = 0; index < values.Length; index++)
        {
            values[index] = index / 10m;
        }

        return values;
    }

    private static IQueryable<MovieRecord> NoMovies(IQueryable<MovieRecord> query) =>
        query.Where(_ => false);

    private static bool TryResolveRuntimeLower(int? min, out Runtime? lower)
    {
        if (min is null)
        {
            lower = null;
            return true;
        }

        return Runtime.TryCreate(min.Value, out lower);
    }

    private static bool TryResolveRuntimeUpper(int? max, out Runtime? upper)
    {
        if (max is null)
        {
            upper = null;
            return true;
        }

        return Runtime.TryCreate(max.Value, out upper);
    }

    private static IQueryable<MovieRecord> FilterByRuntime(IQueryable<MovieRecord> query, Runtime? lower, Runtime? upper)
    {
        if (lower is not null && upper is not null)
        {
            return query.Where(movie => movie.RuntimeMinutes >= lower && movie.RuntimeMinutes <= upper);
        }

        if (lower is not null)
        {
            return query.Where(movie => movie.RuntimeMinutes >= lower);
        }

        return upper is not null
            ? query.Where(movie => movie.RuntimeMinutes <= upper)
            : query;
    }

    private static bool TryResolveYearLower(int? min, DateTimeOffset now, out ReleaseYear? lower)
    {
        if (min is null)
        {
            lower = null;
            return true;
        }

        return ReleaseYear.TryCreate(min.Value, now, out lower);
    }

    private static bool TryResolveYearUpper(int? max, DateTimeOffset now, out ReleaseYear? upper)
    {
        if (max is null)
        {
            upper = null;
            return true;
        }

        return ReleaseYear.TryCreate(max.Value, now, out upper);
    }

    private static IQueryable<MovieRecord> FilterByYear(IQueryable<MovieRecord> query, ReleaseYear? lower, ReleaseYear? upper)
    {
        if (lower is not null && upper is not null)
        {
            return query.Where(movie => movie.ReleaseYear >= lower && movie.ReleaseYear <= upper);
        }

        if (lower is not null)
        {
            return query.Where(movie => movie.ReleaseYear >= lower);
        }

        return upper is not null
            ? query.Where(movie => movie.ReleaseYear <= upper)
            : query;
    }

    private static bool TryResolveRatingLower(decimal? min, out ImdbRating? lower)
    {
        if (min is null)
        {
            lower = null;
            return true;
        }

        return ImdbRating.TryCreate(min.Value, out lower);
    }

    private static bool TryResolveRatingUpper(decimal? max, out ImdbRating? upper)
    {
        if (max is null)
        {
            upper = null;
            return true;
        }

        return ImdbRating.TryCreate(max.Value, out upper);
    }

    private static IOrderedQueryable<MovieRecord> OrderByTitle(IQueryable<MovieRecord> query, SortDirection direction) =>
        direction == SortDirection.Ascending
            ? query.OrderBy(movie => movie.Title).ThenBy(movie => movie.Id)
            : query.OrderByDescending(movie => movie.Title).ThenBy(movie => movie.Id);

    private static IOrderedQueryable<MovieRecord> OrderByYear(IQueryable<MovieRecord> query, SortDirection direction) =>
        direction == SortDirection.Ascending
            ? query.OrderBy(movie => movie.ReleaseYear == null).ThenBy(movie => movie.ReleaseYear).ThenBy(movie => movie.Title).ThenBy(movie => movie.Id)
            : query.OrderBy(movie => movie.ReleaseYear == null).ThenByDescending(movie => movie.ReleaseYear).ThenBy(movie => movie.Title).ThenBy(movie => movie.Id);

    private static IOrderedQueryable<MovieRecord> OrderByRating(IQueryable<MovieRecord> query, SortDirection direction) =>
        direction == SortDirection.Ascending
            ? query.OrderBy(movie => movie.ImdbRating == null).ThenBy(movie => movie.ImdbRating).ThenBy(movie => movie.Title).ThenBy(movie => movie.Id)
            : query.OrderBy(movie => movie.ImdbRating == null).ThenByDescending(movie => movie.ImdbRating).ThenBy(movie => movie.Title).ThenBy(movie => movie.Id);

    private static IOrderedQueryable<MovieRecord> OrderByRuntime(IQueryable<MovieRecord> query, SortDirection direction) =>
        direction == SortDirection.Ascending
            ? query.OrderBy(movie => movie.RuntimeMinutes == null).ThenBy(movie => movie.RuntimeMinutes).ThenBy(movie => movie.Title).ThenBy(movie => movie.Id)
            : query.OrderBy(movie => movie.RuntimeMinutes == null).ThenByDescending(movie => movie.RuntimeMinutes).ThenBy(movie => movie.Title).ThenBy(movie => movie.Id);

    private static IOrderedQueryable<MovieRecord> OrderByAdded(IQueryable<MovieRecord> query, SortDirection direction) =>
        direction == SortDirection.Ascending
            ? query.OrderBy(movie => movie.AddedAt).ThenBy(movie => movie.Title).ThenBy(movie => movie.Id)
            : query.OrderByDescending(movie => movie.AddedAt).ThenBy(movie => movie.Title).ThenBy(movie => movie.Id);
}
