using System;
using System.Linq;
using FsCheck.Xunit;
using LamuFlix.Core.Features.Subtitles;

namespace LamuFlix.UnitTests.Features.Subtitles;

public sealed class SupportedSubtitleLanguagesPropertyTests
{
    [Property(MaxTest = 100)]
    [Trait("Category", "Property")]
    public bool OrderedFor_AlwaysCoversTheFullCatalogExactlyOnce(string[] preferences)
    {
        var actual = SupportedSubtitleLanguages.OrderedFor(preferences)
            .Select(language => language.Code)
            .OrderBy(code => code, StringComparer.Ordinal);
        var expected = SupportedSubtitleLanguages.All
            .Select(language => language.Code)
            .OrderBy(code => code, StringComparer.Ordinal);

        return actual.SequenceEqual(expected);
    }

    [Property(MaxTest = 100)]
    [Trait("Category", "Property")]
    public bool OrderedFor_LeadingSegmentMatchesPreferredCodes(string[] preferences)
    {
        var codes = SupportedSubtitleLanguages.PreferredCodes(preferences);
        var leading = SupportedSubtitleLanguages.OrderedFor(preferences)
            .Select(language => language.Code)
            .Take(codes.Count);

        return leading.SequenceEqual(codes, StringComparer.Ordinal);
    }

    [Property(MaxTest = 100)]
    [Trait("Category", "Property")]
    public bool PreferredCodes_EveryCodeIsCanonicalDeduplicatedAndResolvable(string[] preferences)
    {
        var codes = SupportedSubtitleLanguages.PreferredCodes(preferences);

        return codes.Distinct(StringComparer.Ordinal).Count() == codes.Count
            && codes.All(code =>
                SupportedSubtitleLanguages.TryResolve(code, out var language)
                && string.Equals(language.Code, code, StringComparison.Ordinal));
    }

    [Property(MaxTest = 100)]
    [Trait("Category", "Property")]
    public bool TryResolve_CaseVariantsOfCatalogCodes_ResolveToTheCanonicalCode(int seed)
    {
        var catalog = SupportedSubtitleLanguages.All;
        var random = new Random(seed);
        var expected = catalog[random.Next(catalog.Count)].Code;
        var variant = new string([.. expected.Select(character =>
            random.Next(2) == 0
                ? char.ToUpperInvariant(character)
                : char.ToLowerInvariant(character))]);

        return SupportedSubtitleLanguages.TryResolve(variant, out var language)
            && string.Equals(language.Code, expected, StringComparison.Ordinal);
    }

    [Property(MaxTest = 100)]
    [Trait("Category", "Property")]
    public bool TryResolve_PaddedCatalogCodes_ResolveToTheCanonicalCode(int seed)
    {
        var catalog = SupportedSubtitleLanguages.All;
        var random = new Random(seed);
        var expected = catalog[random.Next(catalog.Count)].Code;
        var padding = new string(' ', random.Next(1, 4));

        return SupportedSubtitleLanguages.TryResolve(padding + expected + padding, out var language)
            && string.Equals(language.Code, expected, StringComparison.Ordinal);
    }
}
