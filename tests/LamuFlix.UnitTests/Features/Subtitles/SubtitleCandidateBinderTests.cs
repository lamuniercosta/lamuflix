using System;
using System.Collections.Generic;
using System.Linq;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Features.Subtitles;
using LamuFlix.Core.Ports;
using Microsoft.Extensions.Logging;

namespace LamuFlix.UnitTests.Features.Subtitles;

public sealed class SubtitleCandidateBinderTests
{
    private const int TokenHexLength = 32;
    private static readonly DateTimeOffset Now = new(2026, 5, 6, 7, 8, 9, TimeSpan.Zero);
    private static readonly MovieId Movie = new(42);
    private static readonly MovieId OtherMovie = new(43);
    private static readonly TimeSpan Ttl = TimeSpan.FromMinutes(5);
    private const int SubtitlesCapacity = 1000;

    [Fact]
    public void Issue_ReturnsOpaqueThirtyTwoHexCharacterToken()
    {
        // arrange
        var binder = CreateBinder();

        // act
        var candidateId = Issue(binder, Movie);

        // assert
        candidateId.Length.ShouldBe(TokenHexLength);
        candidateId.All(static character => char.IsAsciiHexDigitLower(character)).ShouldBeTrue();
    }

    [Fact]
    public void Issue_Repeated_CreatesDistinctTokens()
    {
        // arrange
        var binder = CreateBinder();

        // act
        var ids = Enumerable.Range(0, 20).Select(_ => Issue(binder, Movie)).ToArray();

        // assert
        ids.Distinct(StringComparer.Ordinal).Count().ShouldBe(ids.Length);
    }

    [Fact]
    public void TryResolve_FreshToken_ReturnsTheBoundCandidate()
    {
        // arrange
        var binder = CreateBinder();
        var candidateId = Issue(binder, Movie);

        // act
        var resolved = binder.TryResolve(candidateId, Movie, out var binding);

        // assert
        resolved.ShouldBeTrue();
        var bound = binding.ShouldNotBeNull();
        bound.CandidateId.ShouldBe(candidateId);
        bound.Language.ShouldBe("pt-BR");
        bound.ReleaseName.ShouldBe("Dune.2021.1080p");
        bound.Candidate.FileId.ShouldBe(101);
    }

    [Fact]
    public void TryResolve_UnknownToken_ReturnsFalse()
    {
        // arrange
        var binder = CreateBinder();

        // act
        var resolved = binder.TryResolve("0123456789abcdef0123456789abcdef", Movie, out _);

        // assert
        resolved.ShouldBeFalse();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void TryResolve_BlankToken_ReturnsFalse(string? candidateId)
    {
        // arrange
        var binder = CreateBinder();

        // act
        var resolved = binder.TryResolve(candidateId, Movie, out _);

        // assert
        resolved.ShouldBeFalse();
    }

    [Fact]
    public void TryResolve_ExpiredToken_ReturnsFalseWithoutPaidSideEffects()
    {
        // arrange
        var clock = new MutableTimeProvider(Now);
        var binder = CreateBinder(clock);
        var candidateId = Issue(binder, Movie);

        // act
        clock.Advance(Ttl + TimeSpan.FromSeconds(1));
        var resolved = binder.TryResolve(candidateId, Movie, out _);

        // assert
        resolved.ShouldBeFalse();
        binder.Count.ShouldBe(0);
    }

    [Fact]
    public void TryResolve_TokenIssuedForAnotherMovie_ReturnsFalse()
    {
        // arrange
        var binder = CreateBinder();
        var candidateId = Issue(binder, Movie);

        // act
        var resolved = binder.TryResolve(candidateId, OtherMovie, out _);

        // assert
        resolved.ShouldBeFalse();
    }

    [Fact]
    public void Issue_BeyondCapacity_EvictsEarliestExpiryAndKeepsIssuing()
    {
        // arrange
        var clock = new MutableTimeProvider(Now);
        var binder = new SubtitleCandidateBinder(clock, new Random(7), () => Ttl, () => 2);
        var first = Issue(binder, Movie);
        clock.Advance(TimeSpan.FromSeconds(1));
        var second = Issue(binder, Movie);

        // act
        clock.Advance(TimeSpan.FromSeconds(1));
        var third = Issue(binder, Movie);

        // assert
        binder.Count.ShouldBe(2);
        binder.TryResolve(first, Movie, out _).ShouldBeFalse();
        binder.TryResolve(second, Movie, out _).ShouldBeTrue();
        binder.TryResolve(third, Movie, out _).ShouldBeTrue();
    }

    [Fact]
    public void Issue_SameExpiry_EvictsInFirstInFirstOutOrder()
    {
        // arrange
        var clock = new MutableTimeProvider(Now);
        var binder = new SubtitleCandidateBinder(clock, new Random(11), () => Ttl, () => 2);
        var first = Issue(binder, Movie);
        var second = Issue(binder, Movie);

        // act
        var third = Issue(binder, Movie);

        // assert
        binder.Count.ShouldBe(2);
        binder.TryResolve(first, Movie, out _).ShouldBeFalse();
        binder.TryResolve(second, Movie, out _).ShouldBeTrue();
        binder.TryResolve(third, Movie, out _).ShouldBeTrue();
    }

    [Fact]
    public void Issue_StaggeredExpiriesBeyondCapacity_EvictsEarliestExpiryFirst()
    {
        // arrange
        var clock = new MutableTimeProvider(Now);
        var binder = new SubtitleCandidateBinder(clock, new Random(13), () => Ttl, () => 2);
        var first = Issue(binder, Movie);
        clock.Advance(TimeSpan.FromSeconds(1));
        var second = Issue(binder, Movie);
        clock.Advance(TimeSpan.FromSeconds(1));

        // act
        var third = Issue(binder, Movie);
        clock.Advance(TimeSpan.FromSeconds(1));
        var fourth = Issue(binder, Movie);

        // assert
        binder.Count.ShouldBe(2);
        binder.TryResolve(first, Movie, out _).ShouldBeFalse();
        binder.TryResolve(second, Movie, out _).ShouldBeFalse();
        binder.TryResolve(third, Movie, out _).ShouldBeTrue();
        binder.TryResolve(fourth, Movie, out _).ShouldBeTrue();
    }

    [Fact]
    public void Count_NewBinder_IsEmpty()
    {
        // act
        var binder = CreateBinder();

        // assert
        binder.Count.ShouldBe(0);
    }

    [Fact]
    public void Issue_NullMovie_Throws()
    {
        // arrange
        var binder = CreateBinder();

        // act
        // ReSharper disable once NullableWarningSuppressionIsUsed deliberate null exercises the guard
        var act = () => { _ = binder.Issue(null!, "pt-BR", Candidate(), "Dune.2021.1080p"); };

        // assert
        Should.Throw<ArgumentNullException>(act);
    }

    [Fact]
    public void Issue_BlankLanguage_Throws()
    {
        // arrange
        var binder = CreateBinder();

        // act
        var act = () => { _ = binder.Issue(Movie, " ", Candidate(), "Dune.2021.1080p"); };

        // assert
        Should.Throw<ArgumentException>(act);
    }

    [Fact]
    public void TryResolve_NullMovie_Throws()
    {
        // arrange
        var binder = CreateBinder();
        var candidateId = Issue(binder, Movie);

        // act
        // ReSharper disable once NullableWarningSuppressionIsUsed deliberate null exercises the guard
        var act = () => { _ = binder.TryResolve(candidateId, null!, out _); };

        // assert
        Should.Throw<ArgumentNullException>(act);
    }

    [Fact]
    public void Constructor_NullTimeProvider_ThrowsArgumentNullException()
    {
        // act
        // ReSharper disable once NullableWarningSuppressionIsUsed deliberate null exercises the guard
        var act = () => { _ = new SubtitleCandidateBinder(null!, new Random(3), () => Ttl, () => SubtitlesCapacity); };

        // assert
        Should.Throw<ArgumentNullException>(act);
    }

    [Fact]
    public void Constructor_NullRandom_ThrowsArgumentNullException()
    {
        // act
        // ReSharper disable once NullableWarningSuppressionIsUsed deliberate null exercises the guard
        var act = () => { _ = new SubtitleCandidateBinder(new MutableTimeProvider(Now), null!, () => Ttl, () => SubtitlesCapacity); };

        // assert
        Should.Throw<ArgumentNullException>(act);
    }

    [Fact]
    public void Constructor_NullTokenTtl_ThrowsArgumentNullException()
    {
        // act
        // ReSharper disable once NullableWarningSuppressionIsUsed deliberate null exercises the guard
        var act = () => { _ = new SubtitleCandidateBinder(new MutableTimeProvider(Now), new Random(3), null!, () => SubtitlesCapacity); };

        // assert
        Should.Throw<ArgumentNullException>(act);
    }

    [Fact]
    public void Constructor_NullMaxEntries_ThrowsArgumentNullException()
    {
        // act
        // ReSharper disable once NullableWarningSuppressionIsUsed deliberate null exercises the guard
        var act = () => { _ = new SubtitleCandidateBinder(new MutableTimeProvider(Now), new Random(3), () => Ttl, null!); };

        // assert
        Should.Throw<ArgumentNullException>(act);
    }

    [Fact]
    public void Issue_NullCandidate_ThrowsArgumentNullException()
    {
        // arrange
        var binder = CreateBinder();

        // act
        // ReSharper disable once NullableWarningSuppressionIsUsed deliberate null exercises the guard
        var act = () => { _ = binder.Issue(Movie, "pt-BR", null!, "Dune.2021.1080p"); };

        // assert
        Should.Throw<ArgumentNullException>(act);
    }

    [Fact]
    public void TryResolve_ExactlyAtExpiry_ReturnsFalse()
    {
        // arrange
        var clock = new MutableTimeProvider(Now);
        var binder = CreateBinder(clock);
        var candidateId = Issue(binder, Movie);

        // act
        clock.Advance(Ttl);
        var resolved = binder.TryResolve(candidateId, Movie, out _);

        // assert
        resolved.ShouldBeFalse();
        binder.Count.ShouldBe(0);
    }

    [Fact]
    public void Issue_NonPositiveTtl_BindingExpiresImmediately()
    {
        // arrange
        var binder = new SubtitleCandidateBinder(new MutableTimeProvider(Now), new Random(5), () => TimeSpan.Zero, () => SubtitlesCapacity);
        var candidateId = Issue(binder, Movie);

        // act
        var resolved = binder.TryResolve(candidateId, Movie, out _);

        // assert
        resolved.ShouldBeFalse();
    }

    [Fact]
    public void Issue_AfterTwoExpirations_PurgesBothExpiredBindings()
    {
        // arrange
        var clock = new MutableTimeProvider(Now);
        var binder = CreateBinder(clock);
        var first = Issue(binder, Movie);
        var second = Issue(binder, Movie);

        // act
        clock.Advance(Ttl);
        var third = Issue(binder, Movie);

        // assert
        binder.Count.ShouldBe(1);
        binder.TryResolve(first, Movie, out _).ShouldBeFalse();
        binder.TryResolve(second, Movie, out _).ShouldBeFalse();
        binder.TryResolve(third, Movie, out _).ShouldBeTrue();
    }

    [Fact]
    public void Issue_BeyondCapacity_EvictsEarliestExpiryRatherThanEarliestIssued()
    {
        // arrange
        var clock = new MutableTimeProvider(Now);
        var ttls = new Queue<TimeSpan>([TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(10)]);
        var binder = new SubtitleCandidateBinder(clock, new Random(7), () => ttls.Dequeue(), () => 2);
        var latestExpiry = Issue(binder, Movie);
        var earliestExpiry = Issue(binder, Movie);

        // act
        clock.Advance(TimeSpan.FromSeconds(1));
        var third = Issue(binder, Movie);

        // assert
        binder.Count.ShouldBe(2);
        binder.TryResolve(latestExpiry, Movie, out _).ShouldBeTrue();
        binder.TryResolve(earliestExpiry, Movie, out _).ShouldBeFalse();
        binder.TryResolve(third, Movie, out _).ShouldBeTrue();
    }

    [Fact]
    public void IssueRankedBatch_OverCapacity_IssuesOnlyHighestRankedRows()
    {
        // arrange
        var binder = new SubtitleCandidateBinder(new MutableTimeProvider(Now), new Random(7), () => Ttl, () => 2);
        var rows = Enumerable.Range(1, 5).Select(index => Row(index)).ToArray();

        // act
        var issued = binder.IssueRankedBatch(Movie, "pt-BR", rows);

        // assert
        issued.Count.ShouldBe(2);
        issued[0].Candidate.FileId.ShouldBe(1);
        issued[1].Candidate.FileId.ShouldBe(2);
        binder.Count.ShouldBe(2);
    }

    [Fact]
    public void IssueRankedBatch_OverCapacity_EveryIssuedTokenResolvesImmediately()
    {
        // arrange
        var binder = new SubtitleCandidateBinder(new MutableTimeProvider(Now), new Random(11), () => Ttl, () => 2);
        var rows = Enumerable.Range(1, 5).Select(index => Row(index)).ToArray();

        // act
        var issued = binder.IssueRankedBatch(Movie, "pt-BR", rows);

        // assert
        foreach (var binding in issued)
        {
            binder.TryResolve(binding.CandidateId, Movie, out _).ShouldBeTrue();
        }

        binder.Count.ShouldBe(2);
    }

    [Fact]
    public void IssueRankedBatch_FullStore_EvictsOnlyOlderBindingsBeforeBinding()
    {
        // arrange
        var binder = new SubtitleCandidateBinder(new MutableTimeProvider(Now), new Random(13), () => Ttl, () => 2);
        var older = Issue(binder, Movie);
        var newer = Issue(binder, Movie);
        var rows = Enumerable.Range(1, 2).Select(index => Row(index)).ToArray();

        // act
        var issued = binder.IssueRankedBatch(Movie, "pt-BR", rows);

        // assert
        binder.TryResolve(older, Movie, out _).ShouldBeFalse();
        binder.TryResolve(newer, Movie, out _).ShouldBeFalse();
        foreach (var binding in issued)
        {
            binder.TryResolve(binding.CandidateId, Movie, out _).ShouldBeTrue();
        }

        binder.Count.ShouldBe(2);
    }

    [Fact]
    public void IssueRankedBatch_CollidingFileReferences_StayIsolatedByBoundProvider()
    {
        // arrange
        var binder = new SubtitleCandidateBinder(new MutableTimeProvider(Now), new Random(17), () => Ttl, () => 2);
        var sharedReference = "the-same-opaque-file-reference";
        SubtitleCandidateBindingRequest[] rows =
        [
            Row(1, "provider-a", sharedReference),
            Row(2, "provider-b", sharedReference),
        ];

        // act
        var issued = binder.IssueRankedBatch(Movie, "pt-BR", rows);

        // assert
        issued[0].CandidateId.ShouldNotBe(issued[1].CandidateId);
        binder.TryResolve(issued[0].CandidateId, Movie, "provider-a", out var first).ShouldBeTrue();
        binder.TryResolve(issued[1].CandidateId, Movie, "provider-b", out var second).ShouldBeTrue();
        first.ShouldNotBeNull().FileReference.ShouldBe(sharedReference);
        second.ShouldNotBeNull().FileReference.ShouldBe(sharedReference);
        binder.TryResolve(issued[0].CandidateId, Movie, "provider-b", out _).ShouldBeFalse();
        binder.TryResolve(issued[1].CandidateId, Movie, "provider-a", out _).ShouldBeFalse();
    }

    [Fact]
    public void IssueRankedBatch_OverCapacity_LogsOnlyTruncationCount()
    {
        // arrange
        var logger = new RecordingLogger();
        var binder = new SubtitleCandidateBinder(new MutableTimeProvider(Now), new Random(19), () => Ttl, () => 2, logger);
        SubtitleCandidateBindingRequest[] rows =
        [
            Row(1, "provider-a", "file-reference-a"),
            Row(2, "provider-b", "file-reference-b"),
            Row(3, "provider-a", "file-reference-c"),
            Row(4, "provider-b", "file-reference-d"),
        ];

        // act
        var issued = binder.IssueRankedBatch(Movie, "pt-BR", rows);

        // assert
        issued.Count.ShouldBe(2);
        logger.Messages.ShouldHaveSingleItem().ShouldBe("Subtitle candidate batch truncated 2");
    }

    [Fact]
    public void IssueRankedBatch_UsesInjectedTimeForExpiry()
    {
        // arrange
        var clock = new MutableTimeProvider(Now);
        var binder = new SubtitleCandidateBinder(clock, new Random(23), () => Ttl, () => 2);
        var issued = binder.IssueRankedBatch(Movie, "pt-BR", [Row(1), Row(2)]);

        // act
        clock.Advance(Ttl + TimeSpan.FromSeconds(1));

        // assert
        foreach (var binding in issued)
        {
            binder.TryResolve(binding.CandidateId, Movie, out _).ShouldBeFalse();
        }

        binder.Count.ShouldBe(0);
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(2, 5)]
    [InlineData(3, 7)]
    [InlineData(5, 12)]
    public void IssueRankedBatch_StaysBoundedAndProviderBound(int capacity, int rowCount)
    {
        // arrange
        var binder = new SubtitleCandidateBinder(new MutableTimeProvider(Now), new Random(29), () => Ttl, () => capacity);
        var rows = Enumerable.Range(1, rowCount)
            .Select(index => Row(index, index % 2 == 0 ? "provider-b" : "provider-a", $"file-{index}"))
            .ToArray();

        // act
        var issued = binder.IssueRankedBatch(Movie, "pt-BR", rows);

        // assert
        issued.Count.ShouldBe(Math.Min(capacity, rowCount));
        binder.Count.ShouldBeLessThanOrEqualTo(capacity);
        foreach (var binding in issued)
        {
            binder.TryResolve(binding.CandidateId, Movie, binding.ProviderId, out var resolved).ShouldBeTrue();
            resolved.ShouldNotBeNull().FileReference.ShouldBe(binding.FileReference);
            resolved.ProviderId.ShouldBe(binding.ProviderId);
        }
    }

    [Fact]
    public void IssueRankedBatch_AcrossProvidersAndPreferredLanguagesAtFullCapacity_KeepsHighestRankedBoundRows()
    {
        // arrange
        var binder = new SubtitleCandidateBinder(new MutableTimeProvider(Now), new Random(37), () => Ttl, () => 3);

        // act
        var english = binder.IssueRankedBatch(
            Movie,
            "en",
            [Row(1), Row(2, "provider-b")]);
        var portuguese = binder.IssueRankedBatch(
            Movie,
            "pt-BR",
            [
                Row(3), Row(4, "provider-b"), Row(5),
                Row(6, "provider-b"), Row(7),
            ]);

        // assert
        english.Count.ShouldBe(2);
        portuguese.Count.ShouldBe(3);
        binder.Count.ShouldBe(3);
        foreach (var binding in english)
        {
            binder.TryResolve(binding.CandidateId, Movie, out _).ShouldBeFalse();
        }

        foreach (var binding in portuguese)
        {
            binder.TryResolve(binding.CandidateId, Movie, binding.ProviderId, out var resolved).ShouldBeTrue();
            resolved.ShouldNotBeNull().ProviderId.ShouldBe(binding.ProviderId);
            resolved.FileReference.ShouldBe(binding.FileReference);
            resolved.Language.ShouldBe("pt-BR");
        }

        portuguese.Select(binding => binding.Candidate.FileId).ShouldBe([3, 4, 5]);
    }

    [Fact]
    public void IssueRankedBatch_WithDeterministicRandomness_ProducesTheSameOpaqueToken()
    {
        // arrange
        var first = new SubtitleCandidateBinder(new MutableTimeProvider(Now), new Random(41), () => Ttl, () => 2);
        var second = new SubtitleCandidateBinder(new MutableTimeProvider(Now), new Random(41), () => Ttl, () => 2);

        // act
        var firstBinding = first.Issue(Movie, "pt-BR", Candidate(), "Dune.2021.1080p");
        var secondBinding = second.Issue(Movie, "pt-BR", Candidate(), "Dune.2021.1080p");

        // assert
        secondBinding.ShouldBe(firstBinding);
    }

    [Fact]
    public void IssueRankedBatch_KeepsPerRowLastKnownQuota()
    {
        // arrange
        var binder = new SubtitleCandidateBinder(new MutableTimeProvider(Now), new Random(43), () => Ttl, () => 2);
        var row = new SubtitleCandidateBindingRequest(
            Candidate(),
            "Dune.2021.1080p",
            new SubtitleQuota(0, null));

        // act
        var issued = binder.IssueRankedBatch(Movie, "pt-BR", [row]);

        // assert
        issued.ShouldHaveSingleItem().LastKnownQuota.IsExhausted.ShouldBeTrue();
    }

    [Fact]
    public void CreateBinder_NullLogger_Throws()
    {
        // act
        // ReSharper disable once NullableWarningSuppressionIsUsed deliberate null exercises the guard
        var act = () => new SubtitleCandidateBinder(TimeProvider.System, new Random(3), () => Ttl, () => 1, null!);

        // assert
        Should.Throw<ArgumentNullException>(act);
    }

    [Fact]
    public void IssueRankedBatch_NullInputs_Throw()
    {
        // arrange
        var binder = CreateBinder();

        // act + assert
        // ReSharper disable once NullableWarningSuppressionIsUsed deliberate nulls exercise the guards
        Should.Throw<ArgumentNullException>(() => binder.IssueRankedBatch(null!, "en", []));
        Should.Throw<ArgumentException>(() => binder.IssueRankedBatch(Movie, "  ", []));
        // ReSharper disable once NullableWarningSuppressionIsUsed deliberate nulls exercise the guards
        Should.Throw<ArgumentNullException>(() => binder.IssueRankedBatch(Movie, "en", null!));
        // ReSharper disable once NullableWarningSuppressionIsUsed deliberate nulls exercise the guards
        Should.Throw<ArgumentNullException>(() => binder.IssueRankedBatch(
            Movie, "en", [new SubtitleCandidateBindingRequest(null!, "release")]));
    }

    [Fact]
    public void IssueRankedBatch_AfterExpiry_PurgesStaleBindings()
    {
        // arrange
        var clock = new MutableTimeProvider(Now);
        var binder = new SubtitleCandidateBinder(clock, new Random(3), () => Ttl, () => 10);
        binder.IssueRankedBatch(Movie, "en", [Row(1), Row(2)]);

        // act
        clock.Advance(Ttl + TimeSpan.FromMinutes(1));
        var issued = binder.IssueRankedBatch(Movie, "en", [Row(3)]);

        // assert
        issued.ShouldHaveSingleItem();
        binder.Count.ShouldBe(1);
    }

    [Fact]
    public void TryResolve_BlankProviderId_Throws()
    {
        // arrange
        var binder = CreateBinder();
        var candidateId = Issue(binder, Movie);

        // act + assert
        Should.Throw<ArgumentException>(() => binder.TryResolve(candidateId, Movie, "  ", out _));
    }

    [Fact]
    public void IssueRankedBatch_WithoutTruncation_LogsNoWarning()
    {
        // arrange
        var logger = new RecordingLogger();
        var binder = new SubtitleCandidateBinder(new MutableTimeProvider(Now), new Random(3), () => Ttl, () => 5, logger);

        // act
        binder.IssueRankedBatch(Movie, "en", [Row(1), Row(2)]);

        // assert
        logger.Messages.ShouldBeEmpty();
    }

    [Fact]
    public void IssueRankedBatch_NullReleaseName_FallsBackToEmpty()
    {
        // arrange
        var binder = CreateBinder();

        // act
        // ReSharper disable once NullableWarningSuppressionIsUsed deliberate null exercises the fallback
        var issued = binder.IssueRankedBatch(Movie, "en", [new SubtitleCandidateBindingRequest(Candidate(), null!)]);

        // assert
        issued.ShouldHaveSingleItem().ReleaseName.ShouldBeEmpty();
    }

    [Fact]
    public void IssueRankedBatch_RowWithoutQuota_InheritsTheBatchQuota()
    {
        // arrange
        var binder = CreateBinder();
        var batchQuota = new SubtitleQuota(7, null);

        // act
        var issued = binder.IssueRankedBatch(Movie, "en", [Row(1)], batchQuota);

        // assert
        issued.ShouldHaveSingleItem().LastKnownQuota.ShouldBe(batchQuota);
    }

    [Fact]
    public void IssueRankedBatch_PreservesRowReleaseNames()
    {
        // arrange
        var binder = CreateBinder();

        // act
        var issued = binder.IssueRankedBatch(Movie, "en", [Row(1), Row(2, "provider-b")]);

        // assert
        issued.Select(binding => binding.ReleaseName).ShouldBe(["Dune.2021.1", "Dune.2021.2"]);
    }

    [Fact]
    public void IssueRankedBatch_AssignsIncreasingSequences()
    {
        // arrange
        var binder = CreateBinder();

        // act
        var issued = binder.IssueRankedBatch(Movie, "en", [Row(1), Row(2)]);

        // assert
        issued.Select(binding => binding.IssuedSequence).ShouldBe([1L, 2L]);
    }

    [Fact]
    public void Issue_AssignsIncreasingSequencesFromOne()
    {
        // arrange
        var binder = CreateBinder();
        var firstId = Issue(binder, Movie);
        var secondId = Issue(binder, Movie);

        // act
        binder.TryResolve(firstId, Movie, out var first).ShouldBeTrue();
        binder.TryResolve(secondId, Movie, out var second).ShouldBeTrue();

        // assert
        first.ShouldNotBeNull().IssuedSequence.ShouldBe(1);
        second.ShouldNotBeNull().IssuedSequence.ShouldBe(2);
    }

    private static SubtitleCandidateBinder CreateBinder(TimeProvider? clock = null) =>
        new(clock ?? new MutableTimeProvider(Now), new Random(3), () => Ttl, () => SubtitlesCapacity);

    private static string Issue(SubtitleCandidateBinder binder, MovieId movieId) =>
        binder.Issue(movieId, "pt-BR", Candidate(), "Dune.2021.1080p");

    private static SubtitleCandidate Candidate() =>
        new(FileId: 101, Language: "pt-BR", DownloadCount: 12, MatchesMovieHash: true, ReleaseName: "Dune.2021.1080p");

    private static SubtitleCandidateBindingRequest Row(
        int index,
        string providerId = "provider-a",
        string? fileReference = null) =>
        new(
            new SubtitleCandidate(index, "pt-BR", index, false, $"Dune.2021.{index}")
            {
                ProviderId = providerId,
                FileReference = fileReference ?? $"file-{index}",
            },
            $"Dune.2021.{index}");

    private sealed class RecordingLogger : ILogger<SubtitleCandidateBinder>
    {
        public List<string> Messages { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull =>
            null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            Messages.Add(formatter(state, exception));
    }

    private sealed class MutableTimeProvider(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset current = start;

        public override DateTimeOffset GetUtcNow() => current;

        public void Advance(TimeSpan delta) => current = current.Add(delta);
    }
}
