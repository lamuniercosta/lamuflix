// ReSharper disable NullableWarningSuppressionIsUsed
// Targeted test/API-contract suppressions: null-forgiving assertions, captured scripted state, and Phase 4 DTO fields.
using System;
using System.IO;
using System.Linq;
using LamuFlix.Infrastructure.Streaming;

namespace LamuFlix.UnitTests.Streaming;

public sealed class HlsSegmentStoreTests
{
    private static readonly DateTimeOffset StartedAt = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly HlsMediaKey First = new(new string('a', 64), 0);
    private static readonly HlsMediaKey Second = new(new string('b', 64), 0);

    [Fact]
    public void StartupWipe_WithActiveWriter_ThrowsAndKeepsExistingMedia()
    {
        // arrange
        using var root = new HlsTempRoot();
        var store = new HlsSegmentStore(root.Path, new ManualTimeProvider(StartedAt));
        store.WriteFinal(First, "seg-0.m4s", [1, 2, 3]);
        store.BeginWriter(First, Guid.NewGuid());

        // act
        var threw = Should.Throw<InvalidOperationException>(() => store.StartupWipe());

        // assert
        threw.Message.ShouldContain("writer");
        File.Exists(store.SegmentPath(First, 0)).ShouldBeTrue();
    }

    [Fact]
    public void StartupWipe_AfterWritersStop_DeletesMediaButKeepsSidecars()
    {
        // arrange
        using var root = new HlsTempRoot();
        var store = new HlsSegmentStore(root.Path, new ManualTimeProvider(StartedAt));
        var writer = Guid.NewGuid();
        store.WriteFinal(First, "init.mp4", [1]);
        store.BeginWriter(First, writer);
        store.EndWriter(First, writer);
        Directory.CreateDirectory(store.SidecarRoot);
        var sidecar = Path.Combine(store.SidecarRoot, "sidecar.json");
        File.WriteAllText(sidecar, "{}");

        // act
        store.StartupWipe();

        // assert
        Directory.Exists(store.Directory(First)).ShouldBeFalse();
        File.Exists(sidecar).ShouldBeTrue();
        store.TotalBytes.ShouldBe(new FileInfo(sidecar).Length);
        store.Keys.ShouldBeEmpty();
    }

    [Fact]
    public void TryResolveFinalFile_OnlyServesFinalNamedFilesInsideAuthorizedDirectory()
    {
        // arrange
        using var root = new HlsTempRoot();
        var store = new HlsSegmentStore(root.Path, new ManualTimeProvider(StartedAt));
        store.WriteFinal(First, "seg-2.m4s", [1, 2]);
        var temp = store.TempPath(First, "seg-3.m4s.part");
        Directory.CreateDirectory(Path.GetDirectoryName(temp)!);
        File.WriteAllBytes(temp, [3, 4]);
        Directory.CreateDirectory(store.SidecarRoot);
        var sidecar = Path.Combine(store.SidecarRoot, "sidecar.json");
        File.WriteAllText(sidecar, "{}");

        // act
        var final = store.TryResolveFinalFile(First, "seg-2.m4s", out var finalPath);
        var tempServed = store.TryResolveFinalFile(First, "seg-3.m4s.part", out _);
        var missing = store.TryResolveFinalFile(First, "seg-4.m4s", out _);
        var traversal = store.TryResolveFinalFile(First, ".." + Path.DirectorySeparatorChar + "sidecar.json", out _);
        var crossMovie = store.TryResolveFinalFile(Second, "seg-2.m4s", out _);

        // assert
        final.ShouldBeTrue();
        finalPath.ShouldBe(store.SegmentPath(First, 2));
        tempServed.ShouldBeFalse();
        missing.ShouldBeFalse();
        traversal.ShouldBeFalse();
        crossMovie.ShouldBeFalse();
    }

    [Fact]
    public void Reservations_GlobalAccountingTracksFinalTempAndReservedBytes()
    {
        // arrange
        using var root = new HlsTempRoot();
        var store = new HlsSegmentStore(root.Path, new ManualTimeProvider(StartedAt));
        store.WriteFinal(First, "init.mp4", new byte[100]);
        var temp = store.TempPath(First, "segment.part");
        Directory.CreateDirectory(Path.GetDirectoryName(temp)!);
        File.WriteAllBytes(temp, new byte[50]);

        // act
        store.ReserveTemp(First, temp);
        var withTemp = store.TotalBytes;
        store.ReleaseTemp(First, temp);
        var afterRelease = store.TotalBytes;

        // assert
        withTemp.ShouldBe(150);
        afterRelease.ShouldBe(100);
    }

    [Fact]
    public void DeleteIdle_AfterSixtyMinutes_RemovesDirectoryAndIdleState()
    {
        // arrange
        using var root = new HlsTempRoot();
        var clock = new ManualTimeProvider(StartedAt);
        var store = new HlsSegmentStore(root.Path, clock);
        store.WriteFinal(First, "seg-0.m4s", [1]);
        store.Touch(First);
        clock.Advance(TimeSpan.FromMinutes(61));

        // act
        store.DeleteIdle(TimeSpan.FromMinutes(60));

        // assert
        store.IsIdleTracked(First).ShouldBeFalse();
        Directory.Exists(store.Directory(First)).ShouldBeFalse();
    }

    [Fact]
    public void DeleteIdle_WithActiveRun_KeepsDirectory()
    {
        // arrange
        using var root = new HlsTempRoot();
        var clock = new ManualTimeProvider(StartedAt);
        var store = new HlsSegmentStore(root.Path, clock);
        store.WriteFinal(First, "seg-0.m4s", [1]);
        store.Touch(First);
        var writer = Guid.NewGuid();
        store.BeginWriter(First, writer);
        clock.Advance(TimeSpan.FromMinutes(61));

        // act
        store.DeleteIdle(TimeSpan.FromMinutes(60));

        // assert
        Directory.Exists(store.Directory(First)).ShouldBeTrue();
        store.EndWriter(First, writer);
        store.DeleteIdle(TimeSpan.FromMinutes(60));
        Directory.Exists(store.Directory(First)).ShouldBeFalse();
    }

    [Fact]
    public void EvictionCandidate_SelectsLeastRecentlyRequestedIdleDirectory()
    {
        // arrange
        using var root = new HlsTempRoot();
        var clock = new ManualTimeProvider(StartedAt);
        var store = new HlsSegmentStore(root.Path, clock);
        store.WriteFinal(First, "seg-0.m4s", [1]);
        store.Touch(First);
        clock.Advance(TimeSpan.FromSeconds(1));
        store.WriteFinal(Second, "seg-0.m4s", [2]);
        store.Touch(Second);

        // act
        var victim = store.EvictionCandidate();

        // assert
        victim.ShouldBe(First);
        store.DeleteDirectory(victim!.Value);
        store.Keys.ShouldBe([Second]);
        store.EvictionCandidate().ShouldBe(Second);
    }

    [Fact]
    public void EvictionCandidate_WithOnlyActiveWriters_ReturnsNull()
    {
        // arrange
        using var root = new HlsTempRoot();
        var store = new HlsSegmentStore(root.Path, new ManualTimeProvider(StartedAt));
        store.WriteFinal(First, "seg-0.m4s", [1]);
        store.Touch(First);
        store.BeginWriter(First, Guid.NewGuid());

        // act
        var victim = store.EvictionCandidate();

        // assert
        victim.ShouldBeNull();
    }

    [Fact]
    public void TrimBeyond_RequestedRange_DeletesOtherFinalSegments()
    {
        // arrange
        using var root = new HlsTempRoot();
        var store = new HlsSegmentStore(root.Path, new ManualTimeProvider(StartedAt));
        store.WriteFinal(First, "init.mp4", [0]);
        for (var index = 0; index < 6; index++)
        {
            store.WriteFinal(First, "seg-" + index + ".m4s", new byte[10]);
        }

        // act
        store.Trim(First, keepFrom: 4, keepThrough: 5);

        // assert
        Directory.GetFiles(store.Directory(First)).Select(Path.GetFileName).Order().ShouldBe(
            ["init.mp4", "seg-4.m4s", "seg-5.m4s"]);
        store.TotalBytes.ShouldBe(21);
    }

    [Fact]
    public void TotalBytes_IncludesSidecarsInScratchAccounting()
    {
        // arrange
        using var root = new HlsTempRoot();
        var store = new HlsSegmentStore(root.Path, new ManualTimeProvider(StartedAt));
        store.WriteFinal(First, "seg-0.m4s", new byte[10]);
        var sidecar = Path.Combine(store.SidecarRoot, "version.json");
        File.WriteAllText(sidecar, new string('x', 7));

        // act
        var total = store.TotalBytes;

        // assert
        total.ShouldBe(17);
    }

    [Fact]
    public void SidecarsOldestFirst_OrdersByLastWriteTime()
    {
        // arrange
        using var root = new HlsTempRoot();
        var store = new HlsSegmentStore(root.Path, new ManualTimeProvider(StartedAt));
        var older = Path.Combine(store.SidecarRoot, "older.json");
        var newer = Path.Combine(store.SidecarRoot, "newer.json");
        File.WriteAllText(newer, "{}");
        File.SetLastWriteTimeUtc(newer, StartedAt.UtcDateTime.AddMinutes(2));
        File.WriteAllText(older, "{}");
        File.SetLastWriteTimeUtc(older, StartedAt.UtcDateTime.AddMinutes(1));

        // act
        var sidecars = store.SidecarsOldestFirst();

        // assert
        sidecars.ShouldBe([older, newer]);
        HlsSegmentStore.DeleteSidecar(sidecars[0]);
        File.Exists(older).ShouldBeFalse();
        File.Exists(newer).ShouldBeTrue();
        store.SidecarsOldestFirst().ShouldBe([newer]);
    }

    [Fact]
    public void AudioOrdinal_SeparatesMediaDirectories()
    {
        // arrange
        using var root = new HlsTempRoot();
        var store = new HlsSegmentStore(root.Path, new ManualTimeProvider(StartedAt));
        var other = First with { AudioOrdinal = 1 };

        // act
        store.WriteFinal(First, "seg-0.m4s", [1]);
        store.WriteFinal(other, "seg-0.m4s", [2]);

        // assert
        store.Directory(First).ShouldNotBe(store.Directory(other));
        store.Keys.Count.ShouldBe(2);
    }
}
