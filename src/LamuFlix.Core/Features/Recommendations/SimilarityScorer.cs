using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Text;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Options;
using LamuFlix.Core.Ports;

namespace LamuFlix.Core.Features.Recommendations;

public static class SimilarityScorer
{
    private const int DisplayNameLimit = 3;

    private const string CrowdReason = "Often liked together";

    public static SimilarityResult Score(
        MovieFeatures a,
        MovieFeatures b,
        RecommendationOptions options,
        GenreWeights genreWeights,
        KeywordCounts keywordCounts)
    {
        ArgumentNullException.ThrowIfNull(keywordCounts);
        return Score(a, b, options, genreWeights, PrepareKeywordWeights(options, keywordCounts));
    }

    private static SimilarityResult Score(
        MovieFeatures a,
        MovieFeatures b,
        RecommendationOptions options,
        GenreWeights genreWeights,
        IReadOnlyDictionary<string, double> keywordWeights)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(genreWeights);
        ArgumentNullException.ThrowIfNull(keywordWeights);
        ThrowIfInvalid(options);

        return ScoreWithoutValidation(a, b, options, genreWeights, keywordWeights);
    }

    public static SimilarityResult Score(
        MovieFeatures a,
        MovieFeatures b,
        RecommendationOptions options,
        GenreWeights genreWeights,
        KeywordCounts keywordCounts,
        CrowdScoring crowdScoring,
        MovieId first,
        MovieId second)
    {
        ArgumentNullException.ThrowIfNull(keywordCounts);
        return Score(
            a,
            b,
            options,
            genreWeights,
            PrepareKeywordWeights(options, keywordCounts),
            crowdScoring,
            first,
            second);
    }

    public static SimilarityResult Score(
        MovieFeatures a,
        MovieFeatures b,
        RecommendationOptions options,
        GenreWeights genreWeights,
        IReadOnlyDictionary<string, double> keywordWeights,
        CrowdScoring crowdScoring,
        MovieId first,
        MovieId second)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(genreWeights);
        ArgumentNullException.ThrowIfNull(keywordWeights);
        ArgumentNullException.ThrowIfNull(crowdScoring);
        ThrowIfInvalid(options);

        return ScoreWithoutValidation(a, b, options, genreWeights, keywordWeights, crowdScoring, first, second);
    }

    internal static SimilarityResult ScoreWithoutValidation(
        MovieFeatures a,
        MovieFeatures b,
        RecommendationOptions options,
        GenreWeights genreWeights,
        IReadOnlyDictionary<string, double> keywordWeights)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(genreWeights);
        ArgumentNullException.ThrowIfNull(keywordWeights);

        return ScoreWithoutValidation(a, b, options, genreWeights, keywordWeights, CrowdScoring.Disabled, null, null);
    }

    private static SimilarityResult ScoreWithoutValidation(
        MovieFeatures a,
        MovieFeatures b,
        RecommendationOptions options,
        GenreWeights genreWeights,
        IReadOnlyDictionary<string, double> keywordWeights,
        CrowdScoring crowdScoring,
        MovieId? first,
        MovieId? second)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(genreWeights);
        ArgumentNullException.ThrowIfNull(keywordWeights);
        ArgumentNullException.ThrowIfNull(crowdScoring);

        var weights = options.Weights;
        var denominator = Denominator(weights, crowdScoring);
        var terms = new[]
        {
            Create("Collection", weights.Collection, CollectionValue(a, b), CollectionEvidence(a, b)),
            Create("Director", weights.Director, SetValue(a.Directors, b.Directors), SharedNames(a.Directors, b.Directors)),
            Create("Themes", weights.Themes, ThemesValue(a, b, options, keywordWeights), ThemeEvidence(a, b, keywordWeights)),
            Create("Crowd", weights.Crowd, CrowdValue(crowdScoring, first, second), Array.Empty<string>()),
            Create("Plot", weights.Plot, PlotValue(a, b, options), Array.Empty<string>()),
            Create("Cast", weights.Cast, Math.Min(1.0, SharedNames(a.Cast, b.Cast).Count / 2.0), SharedNames(a.Cast, b.Cast)),
            Create("Genre", weights.Genres, genreWeights.Similarity(a.Genres, b.Genres), SharedNames(a.Genres, b.Genres)),
        };

        return BuildResult(CrowdAware(terms, crowdScoring), denominator, options);
    }

    private static double Denominator(SimilarityWeights weights, CrowdScoring crowdScoring)
    {
        var total = weights.Collection + weights.Director + weights.Themes + weights.Plot + weights.Cast + weights.Genres;
        return crowdScoring.Active ? total + weights.Crowd : total;
    }

    private static double CrowdValue(CrowdScoring crowdScoring, MovieId? first, MovieId? second) =>
        crowdScoring.IsLinked(first, second) ? 1.0 : 0.0;

    private static ScoringTerm[] CrowdAware(ScoringTerm[] terms, CrowdScoring crowdScoring) =>
        crowdScoring.Active ? terms : [.. terms.Where(term => term.Name != "Crowd")];

    internal static SimilarityResult ScorePreparedFull(PreparedMovie a, PreparedMovie b, ScoringContext context)
    {
        var options = context.Options;
        var weights = options.Weights;
        var fast = ScorePreparedValues(a, b, context);
        var terms = new[]
        {
            Create("Collection", weights.Collection, fast.Collection, CollectionEvidence(a.CollectionId, a.CollectionName, b.CollectionId, b.CollectionName)),
            Create("Director", weights.Director, fast.Director, SharedEvidence(a.Directors, b.Directors)),
            Create("Themes", weights.Themes, fast.Themes, ThemesEvidence(a, b, context)),
            Create("Crowd", weights.Crowd, CrowdValue(context.Crowd, a.Id, b.Id), Array.Empty<string>()),
            Create("Plot", weights.Plot, fast.Plot, Array.Empty<string>()),
            Create("Cast", weights.Cast, fast.Cast, SharedEvidence(a.Cast, b.Cast)),
            Create("Genre", weights.Genres, fast.Genre, SharedEvidence(a.CleanedGenres, b.CleanedGenres)),
        };

        return BuildResult(CrowdAware(terms, context.Crowd), context.Denominator, options);
    }

    private static SimilarityResult BuildResult(ScoringTerm[] terms, double denominator, RecommendationOptions options)
    {
        var breakdown = terms.Select(term => new CriterionContribution(
            term.Name,
            term.Value,
            term.Weight,
            term.Weight * term.Value / denominator)
        {
            Evidence = [.. term.Evidence],
        }).ToImmutableList();
        var reasons = BuildReasons(terms, options);

        return new SimilarityResult(breakdown.Sum(entry => entry.Contribution), reasons) { Breakdown = breakdown };
    }

    private static IReadOnlyList<string> CollectionEvidence(int? leftId, string? leftName, int? rightId, string? rightName)
    {
        if (CollectionValue(leftId, rightId) == 0.0)
        {
            return Array.Empty<string>();
        }

        var name = string.IsNullOrWhiteSpace(leftName) ? rightName : leftName;
        return string.IsNullOrWhiteSpace(name) ? Array.Empty<string>() : [name.Trim()];
    }

    private static string[] SharedEvidence(HashSet<string> left, HashSet<string> right) =>
        [.. left.Where(right.Contains)
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(name => name, StringComparer.Ordinal)];

    private static string[] ThemesEvidence(PreparedMovie a, PreparedMovie b, ScoringContext context)
    {
        var shared = new List<string>();
        foreach (var name in a.CleanedKeywords)
        {
            if (b.CleanedKeywords.Contains(name)
                && context.KeywordWeights.ContainsKey(name))
            {
                shared.Add(context.CanonicalKeywords[name]);
            }
        }

        return [.. shared.OrderByDescending(name => context.KeywordWeights[name])
            .ThenBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(name => name, StringComparer.Ordinal)
            .Take(3)];
    }

    private static ScoringTerm Create(string name, double weight, double value, IReadOnlyList<string> evidence) =>
        new(name, weight, Math.Clamp(value, 0.0, 1.0), evidence);

    private static double CollectionValue(MovieFeatures a, MovieFeatures b) =>
        CollectionValue(a.CollectionId, b.CollectionId);

    private static double CollectionValue(int? left, int? right) =>
        left is not null && right is not null && left == right ? 1.0 : 0.0;

    internal static HashSet<string> CleanNamesForRequest(IEnumerable<string> names) => CleanNames(names);

    private static IReadOnlyList<string> CollectionEvidence(MovieFeatures a, MovieFeatures b)
    {
        if (CollectionValue(a, b) == 0.0)
        {
            return Array.Empty<string>();
        }

        var name = string.IsNullOrWhiteSpace(a.CollectionName) ? b.CollectionName : a.CollectionName;
        return string.IsNullOrWhiteSpace(name) ? Array.Empty<string>() : [name.Trim()];
    }

    private static double SetValue(ImmutableHashSet<string> a, ImmutableHashSet<string> b) =>
        SharedNames(a, b).Count > 0 ? 1.0 : 0.0;

    private static IReadOnlyList<string> SharedNames(IEnumerable<string> a, IEnumerable<string> b)
    {
        var left = CleanNames(a);
        var right = CleanNames(b);
        return [.. left.Where(name => right.Contains(name))
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(name => name, StringComparer.Ordinal)];
    }

    private static HashSet<string> CleanNames(IEnumerable<string> names) =>
        names.Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => name.Trim())
            .GroupBy(name => name, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.OrderBy(name => name, StringComparer.Ordinal).First())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyDictionary<string, double> PrepareKeywordWeights(
        RecommendationOptions options,
        KeywordCounts counts)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(counts);
        ThrowIfInvalid(options);
        ValidateKeywordCounts(counts);

        return KeywordWeights(options, counts);
    }

    private static void ThrowIfInvalid(RecommendationOptions options)
    {
        var failures = options.Validate(new System.ComponentModel.DataAnnotations.ValidationContext(options)).ToArray();
        if (failures.Length > 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "Similarity scoring options are invalid.");
        }
    }

    private static double ThemesValue(MovieFeatures a, MovieFeatures b, RecommendationOptions options, IReadOnlyDictionary<string, double> weights)
    {
        if (weights.Count == 0)
        {
            return 0.0;
        }

        var left = CleanNames(a.KeywordNames).Where(weights.ContainsKey).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var right = CleanNames(b.KeywordNames).Where(weights.ContainsKey).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var leftNorm = left.Sum(name => Math.Pow(weights[name], 2));
        var rightNorm = right.Sum(name => Math.Pow(weights[name], 2));
        if (leftNorm <= 0.0 || rightNorm <= 0.0)
        {
            return 0.0;
        }

        var numerator = left.Intersect(right, StringComparer.OrdinalIgnoreCase).Sum(name => Math.Pow(weights[name], 2));
        return Math.Min(1.0, numerator / (Math.Sqrt(leftNorm) * Math.Sqrt(rightNorm)) / options.ThemesCeiling);
    }

    private static IReadOnlyList<string> ThemeEvidence(MovieFeatures a, MovieFeatures b, IReadOnlyDictionary<string, double> weights)
    {
        return [.. CleanNames(a.KeywordNames).Intersect(CleanNames(b.KeywordNames), StringComparer.OrdinalIgnoreCase)
            .Where(weights.ContainsKey)
            .Select(name => weights.Keys.First(keyword => string.Equals(keyword, name, StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(name => weights[name])
            .ThenBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(name => name, StringComparer.Ordinal)
            .Take(3)];
    }

    private static Dictionary<string, double> KeywordWeights(RecommendationOptions options, KeywordCounts counts)
    {
        var stoplist = (options.ThemeStoplist ?? Array.Empty<string>())
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => name.Trim())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var result = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, count) in counts.MoviesWithKeyword)
        {
            if (IsExcludedKeyword(name, count, options, counts, stoplist))
            {
                continue;
            }

            result[name.Trim()] = Math.Log((double)counts.TotalMovies / count);
        }

        return result;
    }

    private static bool IsExcludedKeyword(string name, long count, RecommendationOptions options, KeywordCounts counts, HashSet<string> stoplist) =>
        string.IsNullOrWhiteSpace(name)
        || stoplist.Contains(name.Trim())
        || IsOutOfKeywordRange(count, options, counts);

    private static bool IsOutOfKeywordRange(long count, RecommendationOptions options, KeywordCounts counts) =>
        count < options.MinimumKeywordMovies
        || count <= 0
        || count > counts.TotalMovies;

    private static void ValidateKeywordCounts(KeywordCounts counts)
    {
        if (counts.TotalMovies < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(counts), "The keyword-count snapshot total cannot be negative.");
        }

        foreach (var (name, count) in counts.MoviesWithKeyword)
        {
            if (string.IsNullOrWhiteSpace(name) || count <= 0 || count > counts.TotalMovies)
            {
                throw new ArgumentOutOfRangeException(nameof(counts), "Keyword counts must be between 1 and the library movie total.");
            }
        }
    }

    private static double PlotValue(MovieFeatures a, MovieFeatures b, RecommendationOptions options)
    {
        if (HasMismatchedEmbeddings(a, b))
        {
            return 0.0;
        }

        var cosine = CosineSimilarity(a.PlotEmbedding, b.PlotEmbedding);
        if (cosine is null)
        {
            return 0.0;
        }

        return Math.Clamp((cosine.Value - options.PlotFloor) / (options.PlotCeiling - options.PlotFloor), 0.0, 1.0);
    }

    private static bool HasMismatchedEmbeddings(MovieFeatures a, MovieFeatures b) =>
        a.PlotEmbedding.IsDefaultOrEmpty
        || b.PlotEmbedding.IsDefaultOrEmpty
        || a.PlotEmbedding.Length != b.PlotEmbedding.Length;

    private static double? CosineSimilarity(ImmutableArray<float> left, ImmutableArray<float> right)
    {
        var dot = 0.0;
        var leftNorm = 0.0;
        var rightNorm = 0.0;
        for (var index = 0; index < left.Length; index++)
        {
            var x = left[index];
            var y = right[index];
            if (!float.IsFinite(x) || !float.IsFinite(y))
            {
                return null;
            }

            dot += x * y;
            leftNorm += x * x;
            rightNorm += y * y;
        }

        if (leftNorm == 0.0 || rightNorm == 0.0)
        {
            return null;
        }

        return Math.Clamp(dot / (Math.Sqrt(leftNorm) * Math.Sqrt(rightNorm)), -1.0, 1.0);
    }

    private static ImmutableList<Reason> BuildReasons(ScoringTerm[] terms, RecommendationOptions options)
    {
        var reasons = ImmutableList.CreateBuilder<Reason>();
        foreach (var term in terms)
        {
            var text = ReasonText(term, options);
            if (text is not null)
            {
                reasons.Add(Reason.Structural(text));
            }
        }

        return reasons.ToImmutable();
    }

    private static string? ReasonText(ScoringTerm term, RecommendationOptions options)
    {
        if (term.Value <= 0.0 || term.Value < DisplayThreshold(term.Name, options))
        {
            return null;
        }

        if (term.Name == "Crowd")
        {
            return CrowdReason;
        }

        if (term.Evidence.Count == 0)
        {
            return term.Name == "Plot" ? "Similar story" : null;
        }

        return term.Name switch
        {
            "Collection" => $"Same collection: {term.Evidence[0]}",
            "Director" => $"Same director: {string.Join(", ", term.Evidence)}",
            "Themes" => $"Shared themes: {string.Join(", ", term.Evidence)}",
            "Plot" => "Similar story",
            "Cast" => $"Shares cast: {string.Join(", ", term.Evidence)}",
            _ => $"Same genres: {string.Join(", ", term.Evidence)}",
        };
    }

    public static ImmutableList<RecommendationEvidence> BuildEvidence(
        SimilarityResult similarity,
        RecommendationOptions options,
        string? crowdSeedTitle = null)
    {
        ArgumentNullException.ThrowIfNull(similarity);
        ArgumentNullException.ThrowIfNull(options);

        return
        [
            .. similarity.Breakdown
                .Select((contribution, index) => (Contribution: contribution, Index: index))
                .Where(entry => IsDisplayable(entry.Contribution, options))
                .OrderByDescending(entry => entry.Contribution.Contribution)
                .ThenBy(entry => entry.Index)
                .Select(entry => new RecommendationEvidence(
                    entry.Contribution.Name,
                    EvidenceText(entry.Contribution.Name, entry.Contribution.Evidence, crowdSeedTitle),
                    [.. entry.Contribution.Evidence.Select(SanitizeDisplayText)])),
        ];
    }

    internal static string SanitizeDisplayText(string? value)
    {
        if (value is null)
        {
            return string.Empty;
        }

        var builder = new StringBuilder(value.Length);

        foreach (var character in value)
        {
            builder.Append(char.IsControl(character) ? ' ' : character);
        }

        return builder.ToString().Trim();
    }

    private static bool IsDisplayable(CriterionContribution contribution, RecommendationOptions options)
    {
        if (contribution.Value <= 0.0 || contribution.Value < DisplayThreshold(contribution.Name, options))
        {
            return false;
        }

        return contribution.Evidence.Count > 0 || contribution.Name is "Plot" or "Crowd";
    }

    private static string EvidenceText(string name, ImmutableList<string> evidence, string? crowdSeedTitle)
    {
        if (name == "Crowd")
        {
            return CrowdEvidenceText(crowdSeedTitle);
        }

        var label = EvidenceLabel(name);
        if (evidence.Count == 0)
        {
            return label;
        }

        var names = evidence.Select(SanitizeDisplayText).ToList();
        var displayed = names.Count > DisplayNameLimit
            ? string.Format(
                CultureInfo.InvariantCulture,
                "{0} +{1}",
                string.Join(", ", names.Take(DisplayNameLimit)),
                names.Count - DisplayNameLimit)
            : string.Join(", ", names);

        return string.Format(CultureInfo.InvariantCulture, "{0}: {1}", label, displayed);
    }

    private static string EvidenceLabel(string name) =>
        name switch
        {
            "Collection" => "Same collection",
            "Director" => "Same director",
            "Themes" => "Shared themes",
            "Cast" => "Shared cast",
            "Genre" => "Same genres",
            "Plot" => "Similar story",
            _ => name,
        };

    private static string CrowdEvidenceText(string? seedTitle)
    {
        var title = SanitizeDisplayText(seedTitle);
        return title.Length == 0 ? CrowdReason : string.Concat(CrowdReason, " with ", title);
    }

    private static double DisplayThreshold(string name, RecommendationOptions options) =>
        name switch
        {
            "Themes" => options.ThemesDisplayThreshold,
            "Plot" => options.PlotDisplayThreshold,
            "Genre" => options.GenreDisplayThreshold,
            _ => 0.0,
        };

    private readonly record struct ScoringTerm(string Name, double Weight, double Value, IReadOnlyList<string> Evidence);

    internal static FastSimilarity ScorePreparedValues(PreparedMovie a, PreparedMovie b, ScoringContext context)
    {
        var weights = context.Options.Weights;
        var collection = CollectionValue(a.CollectionId, b.CollectionId);
        var director = SharedCount(a.DirectorIdsSorted, b.DirectorIdsSorted) > 0 ? 1.0 : 0.0;
        var themes = ThemesPreparedValue(a, b, context);
        var plot = PlotPreparedValue(a, b, context);
        var cast = Math.Min(1.0, SharedCount(a.CastIdsSorted, b.CastIdsSorted) / 2.0);
        var genre = GenreWeights.SimilaritySorted(
            a.GenresSorted,
            a.GenreWeightValues,
            b.GenresSorted,
            b.GenreWeightValues);

        var denominator = context.Denominator;
        var crowd = CrowdValue(context.Crowd, a.Id, b.Id);
        var score = weights.Collection * collection / denominator
            + weights.Director * director / denominator
            + weights.Themes * themes / denominator
            + weights.Crowd * crowd / denominator
            + weights.Plot * plot / denominator
            + weights.Cast * cast / denominator
            + weights.Genres * genre / denominator;

        return new FastSimilarity(collection, director, themes, plot, cast, genre, crowd, score);
    }

    public static double StrongMatchThreshold(RecommendationOptions options, bool crowdActive)
    {
        ArgumentNullException.ThrowIfNull(options);

        return crowdActive && options.CrowdActiveStrongMatchThreshold is { } threshold
            ? threshold
            : options.MinimumSimilarity;
    }

    internal static bool IsStrongPrepared(FastSimilarity similarity, ScoringContext context, IReadOnlySet<string> criteria) =>
        IsAboveBarPrepared(similarity, context) || IsStrongReasonPrepared(similarity, context, criteria);

    internal static bool IsAboveBarPrepared(FastSimilarity similarity, ScoringContext context) =>
        similarity.Score >= StrongMatchThreshold(context.Options, context.Crowd.Active);

    internal static bool IsStrongReasonPrepared(FastSimilarity similarity, ScoringContext context, IReadOnlySet<string> criteria) =>
        HasStrongTerm(similarity, context.Options.Weights, criteria);

    private static bool HasStrongTerm(FastSimilarity similarity, SimilarityWeights weights, IReadOnlySet<string> criteria) =>
        HasStrongPrimaryTerm(similarity, weights, criteria)
        || HasStrongSecondaryTerm(similarity, weights, criteria);

    private static bool HasStrongPrimaryTerm(FastSimilarity similarity, SimilarityWeights weights, IReadOnlySet<string> criteria) =>
        IsStrongTerm("Collection", similarity.Collection, weights.Collection, criteria)
        || IsStrongTerm("Director", similarity.Director, weights.Director, criteria)
        || IsStrongTerm("Themes", similarity.Themes, weights.Themes, criteria);

    private static bool HasStrongSecondaryTerm(FastSimilarity similarity, SimilarityWeights weights, IReadOnlySet<string> criteria) =>
        IsStrongTerm("Plot", similarity.Plot, weights.Plot, criteria)
        || IsStrongTerm("Cast", similarity.Cast, weights.Cast, criteria)
        || IsStrongTerm("Genre", similarity.Genre, weights.Genres, criteria)
        || IsStrongTerm("Crowd", similarity.Crowd, weights.Crowd, criteria);

    private static bool IsStrongTerm(string name, double value, double weight, IReadOnlySet<string> criteria) =>
        weight > 0.0 && value >= 1.0 && criteria.Contains(name);

    private static int SharedCount(int[] left, int[] right)
    {
        var leftIndex = 0;
        var rightIndex = 0;
        var count = 0;
        while (leftIndex < left.Length && rightIndex < right.Length)
        {
            if (left[leftIndex] == right[rightIndex])
            {
                count++;
                leftIndex++;
                rightIndex++;
            }
            else if (left[leftIndex] < right[rightIndex])
            {
                leftIndex++;
            }
            else
            {
                rightIndex++;
            }
        }

        return count;
    }

    private static double ThemesPreparedValue(PreparedMovie a, PreparedMovie b, ScoringContext context)
    {
        if (context.KeywordWeights.Count == 0)
        {
            return 0.0;
        }

        if (a.KeywordNormSquares <= 0.0 || b.KeywordNormSquares <= 0.0)
        {
            return 0.0;
        }

        var numerator = 0.0;
        for (var index = 0; index < a.KeywordIds.Length; index++)
        {
            if (ContainsSorted(b.KeywordIdsSorted, a.KeywordIds[index]))
            {
                numerator += a.KeywordSquares[index];
            }
        }

        return Math.Min(1.0, numerator / (Math.Sqrt(a.KeywordNormSquares) * Math.Sqrt(b.KeywordNormSquares)) / context.Options.ThemesCeiling);
    }

    private static bool ContainsSorted(int[] sorted, int value)
    {
        var low = 0;
        var high = sorted.Length - 1;
        while (low <= high)
        {
            var middle = low + ((high - low) >> 1);
            if (sorted[middle] == value)
            {
                return true;
            }

            if (sorted[middle] < value)
            {
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        return false;
    }

    private static double PlotPreparedValue(PreparedMovie a, PreparedMovie b, ScoringContext context)
    {
        if (HasUnusablePlotEmbedding(a, b))
        {
            return 0.0;
        }

        if (HasZeroPlotNorm(a, b))
        {
            return 0.0;
        }

        var cosine = PlotCosine(a, b);
        return Math.Clamp((cosine - context.Options.PlotFloor) / (context.Options.PlotCeiling - context.Options.PlotFloor), 0.0, 1.0);
    }

    private static bool HasUnusablePlotEmbedding(PreparedMovie a, PreparedMovie b) =>
        a.PlotEmbedding.IsDefaultOrEmpty
            || b.PlotEmbedding.IsDefaultOrEmpty
            || a.PlotEmbedding.Length != b.PlotEmbedding.Length
            || a.PlotHasNonFinite
            || b.PlotHasNonFinite;

    private static bool HasZeroPlotNorm(PreparedMovie a, PreparedMovie b) =>
        a.PlotNormSquares == 0.0 || b.PlotNormSquares == 0.0;

    private static double PlotCosine(PreparedMovie a, PreparedMovie b)
    {
        var left = a.PlotEmbedding.AsSpan();
        var right = b.PlotEmbedding.AsSpan();
        var dot = 0.0;
        for (var index = 0; index < left.Length; index++)
        {
            dot += left[index] * right[index];
        }

        return Math.Clamp(dot / (Math.Sqrt(a.PlotNormSquares) * Math.Sqrt(b.PlotNormSquares)), -1.0, 1.0);
    }
}

internal sealed class ScoringContext
{
    public ScoringContext(
        RecommendationOptions options,
        GenreWeights genreWeights,
        IReadOnlyDictionary<string, double> keywordWeights,
        CrowdScoring? crowd = null,
        NameInterner? names = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(genreWeights);
        ArgumentNullException.ThrowIfNull(keywordWeights);

        Options = options;
        GenreWeights = genreWeights;
        KeywordWeights = keywordWeights;
        Crowd = crowd ?? CrowdScoring.Disabled;
        Names = names ?? new NameInterner();
        var weights = options.Weights;
        var total = weights.Collection + weights.Director + weights.Themes + weights.Plot + weights.Cast + weights.Genres;
        Denominator = Crowd.Active ? total + weights.Crowd : total;

        var canonical = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var key in keywordWeights.Keys)
        {
            if (!canonical.ContainsKey(key))
            {
                canonical[key] = key;
            }
        }

        CanonicalKeywords = canonical;
    }

    public RecommendationOptions Options { get; }

    public GenreWeights GenreWeights { get; }

    public IReadOnlyDictionary<string, double> KeywordWeights { get; }

    public CrowdScoring Crowd { get; }

    public double Denominator { get; }

    public IReadOnlyDictionary<string, string> CanonicalKeywords { get; }

    public NameInterner Names { get; }
}

internal sealed class NameInterner
{
    private readonly Dictionary<string, int> ids = new(StringComparer.OrdinalIgnoreCase);

    private int next;

    public int IdFor(string name)
    {
        if (ids.TryGetValue(name, out var existing))
        {
            return existing;
        }

        var id = next;
        next++;
        ids[name] = id;
        return id;
    }
}

internal sealed class PreparedMovie
{
    public PreparedMovie(MovieFeatures features, ScoringContext context, MovieId? id = null)
    {
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(context);

        Features = features;
        Id = id;
        CollectionId = features.CollectionId;
        CollectionName = features.CollectionName;
        CleanedGenres = SimilarityScorer.CleanNamesForRequest(features.Genres);
        Directors = SimilarityScorer.CleanNamesForRequest(features.Directors);
        Cast = SimilarityScorer.CleanNamesForRequest(features.Cast);
        DirectorIdsSorted = SortedIds(Directors, context.Names);
        CastIdsSorted = SortedIds(Cast, context.Names);
        GenresSorted = GenreWeights.PrepareSorted(features.Genres);
        GenreWeightValues = WeighGenres(GenresSorted, context.GenreWeights);
        CleanedKeywords = SimilarityScorer.CleanNamesForRequest(features.KeywordNames);
        Keywords = FilterKeywords(CleanedKeywords, context.KeywordWeights);
        KeywordNames = new string[Keywords.Count];
        Keywords.CopyTo(KeywordNames);
        KeywordIds = AlignedIds(KeywordNames, context.Names);
        KeywordIdsSorted = SortedCopy(KeywordIds);
        KeywordSquares = WeighKeywords(KeywordNames, context.KeywordWeights);

        PlotEmbedding = features.PlotEmbedding;
        PlotNormSquares = PlotNormSquaresOf(features.PlotEmbedding, out var nonFinite);
        PlotHasNonFinite = nonFinite;
        KeywordNormSquares = KeywordSquares.Sum();
    }

    public MovieFeatures Features { get; }

    public MovieId? Id { get; }

    public int? CollectionId { get; }

    public string? CollectionName { get; }

    public HashSet<string> CleanedGenres { get; }

    public HashSet<string> Directors { get; }

    public HashSet<string> Cast { get; }

    public int[] DirectorIdsSorted { get; }

    public int[] CastIdsSorted { get; }

    public string[] GenresSorted { get; }

    public double[] GenreWeightValues { get; }

    public HashSet<string> CleanedKeywords { get; }

    private HashSet<string> Keywords { get; }

    private string[] KeywordNames { get; }

    public int[] KeywordIds { get; }

    public int[] KeywordIdsSorted { get; }

    public double[] KeywordSquares { get; }

    public ImmutableArray<float> PlotEmbedding { get; }

    public double PlotNormSquares { get; }

    public bool PlotHasNonFinite { get; }

    public double KeywordNormSquares { get; }

    private static int[] SortedIds(HashSet<string> names, NameInterner interner)
    {
        var ids = new int[names.Count];
        var index = 0;
        foreach (var name in names)
        {
            ids[index] = interner.IdFor(name);
            index++;
        }

        Array.Sort(ids);
        return ids;
    }

    private static int[] AlignedIds(string[] names, NameInterner interner)
    {
        var ids = new int[names.Length];
        for (var index = 0; index < names.Length; index++)
        {
            ids[index] = interner.IdFor(names[index]);
        }

        return ids;
    }

    private static int[] SortedCopy(int[] ids)
    {
        var copy = new int[ids.Length];
        Array.Copy(ids, copy, ids.Length);
        Array.Sort(copy);
        return copy;
    }

    private static double[] WeighKeywords(string[] names, IReadOnlyDictionary<string, double> keywordWeights)
    {
        var squares = new double[names.Length];
        for (var index = 0; index < names.Length; index++)
        {
            squares[index] = Math.Pow(keywordWeights[names[index]], 2);
        }

        return squares;
    }

    private static double[] WeighGenres(string[] sorted, GenreWeights genreWeights)
    {
        var weights = new double[sorted.Length];
        for (var index = 0; index < sorted.Length; index++)
        {
            weights[index] = genreWeights.GetWeight(sorted[index]);
        }

        return weights;
    }

    private static HashSet<string> FilterKeywords(
        HashSet<string> cleaned,
        IReadOnlyDictionary<string, double> keywordWeights)
    {
        var filtered = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in cleaned)
        {
            if (keywordWeights.ContainsKey(name))
            {
                filtered.Add(name);
            }
        }

        return filtered;
    }

    private static double PlotNormSquaresOf(ImmutableArray<float> embedding, out bool nonFinite)
    {
        nonFinite = false;
        var norm = 0.0;
        var span = embedding.AsSpan();
        for (var index = 0; index < span.Length; index++)
        {
            var value = span[index];
            if (!float.IsFinite(value))
            {
                nonFinite = true;
            }

            norm += value * value;
        }

        return norm;
    }
}

internal readonly record struct FastSimilarity(
    double Collection,
    double Director,
    double Themes,
    double Plot,
    double Cast,
    double Genre,
    double Crowd,
    double Score);

