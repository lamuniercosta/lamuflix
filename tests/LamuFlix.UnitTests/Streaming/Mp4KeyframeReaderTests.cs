// ReSharper disable NullableWarningSuppressionIsUsed
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;
using LamuFlix.Infrastructure.Streaming;

namespace LamuFlix.UnitTests.Streaming;

public sealed class Mp4KeyframeReaderTests
{
    [Fact]
    public void TryRead_BasicFile_ReadsKeyframesAndDuration()
    {
        // arrange
        var bytes = Mp4Fixture.Create();

        // act
        var result = Mp4KeyframeReader.TryRead(new EbmlMemorySource(bytes));

        // assert
        result.Status.ShouldBe(Mp4ReadStatus.Ok, result.Reason);
        result.Index!.Keyframes.ShouldBe([0, 4], tolerance: 0.000001);
        result.Index.Duration.ShouldBe(8, tolerance: 0.000001);
    }

    [Fact]
    public void TryRead_SamplesAfterLastKeyframe_ReadsIndex()
    {
        // arrange
        var track = new Mp4TrackSpec { SyncSamples = [1] };
        var bytes = Mp4Fixture.Create(new Mp4FileSpec { Tracks = [track] });

        // act
        var result = Mp4KeyframeReader.TryRead(new EbmlMemorySource(bytes));

        // assert
        result.Status.ShouldBe(Mp4ReadStatus.Ok, result.Reason);
        result.Index!.Keyframes.ShouldBe([0], tolerance: 0.000001);
        result.Index.Duration.ShouldBe(8, tolerance: 0.000001);
    }

    [Fact]
    public void TryRead_SubtitleEndsAfterVideo_ReturnsUnusable() =>
        ShouldBeUnusable(OtherTrackFile("text", [(9, 1000)]));

    [Fact]
    public void TryRead_SubtitleEndsHalfSecondAfterVideo_ReturnsUnusable() =>
        ShouldBeUnusable(OtherTrackFile("text", [(8, 1000), (1, 500)]));

    [Fact]
    public void TryRead_TimecodeEndsAfterVideo_ReturnsUnusable() =>
        ShouldBeUnusable(OtherTrackFile("tmcd", [(9, 1000)]));

    [Fact]
    public void TryRead_SubtitleEndsBeforeVideo_ReadsIndex()
    {
        // arrange
        var bytes = OtherTrackFile("text", [(7, 1000)]);

        // act
        var result = Mp4KeyframeReader.TryRead(new EbmlMemorySource(bytes));

        // assert
        result.Status.ShouldBe(Mp4ReadStatus.Ok, result.Reason);
        result.Index!.Duration.ShouldBe(8, tolerance: 0.000001);
    }

    [Fact]
    public void TryRead_TimecodeEndsWithVideo_ReadsIndex()
    {
        // arrange
        var bytes = OtherTrackFile("tmcd", [(8, 1000)]);

        // act
        var result = Mp4KeyframeReader.TryRead(new EbmlMemorySource(bytes));

        // assert
        result.Status.ShouldBe(Mp4ReadStatus.Ok, result.Reason);
        result.Index!.Duration.ShouldBe(8, tolerance: 0.000001);
    }

    [Fact]
    public void TryRead_SoundEndsAfterVideo_ReadsIndexWithSoundDuration()
    {
        // arrange
        var bytes = OtherTrackFile("soun", [(10, 1000)]);

        // act
        var result = Mp4KeyframeReader.TryRead(new EbmlMemorySource(bytes));

        // assert
        result.Status.ShouldBe(Mp4ReadStatus.Ok, result.Reason);
        result.Index!.Duration.ShouldBe(10, tolerance: 0.000001);
    }

    private static byte[] OtherTrackFile(string handler, List<(uint Count, uint Delta)> deltas) =>
        Mp4Fixture.Create(new Mp4FileSpec
        {
            Tracks =
            [
                new Mp4TrackSpec(),
                new Mp4TrackSpec { Handler = handler, Deltas = deltas, SyncSamples = null },
            ],
        });

    [Fact]
    public void TryRead_TooManyTopLevelBoxes_ReturnsUnusable()
    {
        // arrange
        var valid = Mp4Fixture.Create();
        var prefix = new byte[10_001 * 8];
        for (var index = 0; index < 10_001; index++)
        {
            prefix.AsSpan(index * 8, 4).Clear();
            prefix[(index * 8) + 3] = 8;
            Encoding.ASCII.GetBytes("free").CopyTo(prefix, (index * 8) + 4);
        }

        var bytes = new byte[prefix.Length + valid.Length];
        prefix.CopyTo(bytes, 0);
        valid.CopyTo(bytes, prefix.Length);

        // act
        var result = Mp4KeyframeReader.TryRead(new EbmlMemorySource(bytes));

        // assert
        result.Status.ShouldBe(Mp4ReadStatus.Unusable, result.Reason);
    }

    [Fact]
    public void TryRead_TooManyMoovBoxes_ReturnsUnusable() =>
        ShouldBeUnusable(Mp4Fixture.Create(new Mp4FileSpec { MoovFreeBoxes = 10_001 }));

    [Fact]
    public void TryRead_MoovAtFront_ReadsIndex()
    {
        // arrange
        var bytes = Mp4Fixture.Create(new Mp4FileSpec { MoovAtFront = true });

        // act
        var result = Mp4KeyframeReader.TryRead(new EbmlMemorySource(bytes));

        // assert
        result.Status.ShouldBe(Mp4ReadStatus.Ok, result.Reason);
        result.Index!.Keyframes.ShouldBe([0, 4], tolerance: 0.000001);
    }

    [Fact]
    public void TryRead_LargeSizeMdat_ReadsIndex()
    {
        // arrange
        var bytes = Mp4Fixture.Create(new Mp4FileSpec { LargeMdat = true });

        // act
        var result = Mp4KeyframeReader.TryRead(new EbmlMemorySource(bytes));

        // assert
        result.Status.ShouldBe(Mp4ReadStatus.Ok, result.Reason);
        result.Index!.Duration.ShouldBe(8, tolerance: 0.000001);
    }

    [Fact]
    public void TryRead_MdatToEndOfFile_ReadsIndex()
    {
        // arrange
        var bytes = Mp4Fixture.Create(new Mp4FileSpec { MoovAtFront = true, MdatToEndOfFile = true });

        // act
        var result = Mp4KeyframeReader.TryRead(new EbmlMemorySource(bytes));

        // assert
        result.Status.ShouldBe(Mp4ReadStatus.Ok, result.Reason);
        result.Index!.Keyframes.ShouldBe([0, 4], tolerance: 0.000001);
    }

    [Fact]
    public void TryRead_FreeBoxPrefix_ReadsIndex()
    {
        // arrange
        byte[] prefix = [0, 0, 0, 11, (byte)'f', (byte)'r', (byte)'e', (byte)'e', 1, 2, 3];
        var bytes = new byte[prefix.Length + Mp4Fixture.Create().Length];
        prefix.CopyTo(bytes, 0);
        Mp4Fixture.Create().CopyTo(bytes, prefix.Length);

        // act
        var result = Mp4KeyframeReader.TryRead(new EbmlMemorySource(bytes));

        // assert
        result.Status.ShouldBe(Mp4ReadStatus.Ok, result.Reason);
    }

    [Fact]
    public void TryRead_LargeSizeMoov_ReadsIndex()
    {
        // arrange
        var spec = new Mp4FileSpec { MoovAtFront = true };
        var normal = Mp4Fixture.Create(spec);
        var bytes = ToLargeMoov(normal);

        // act
        var result = Mp4KeyframeReader.TryRead(new EbmlMemorySource(bytes));

        // assert
        result.Status.ShouldBe(Mp4ReadStatus.Ok, result.Reason);
        result.Index!.Keyframes.ShouldBe([0, 4], tolerance: 0.000001);
    }

    [Fact]
    public void TryRead_CompositionOffsetsVersion0_AddsOffsets()
    {
        // arrange
        var track = new Mp4TrackSpec
        {
            Deltas = [(4, 1000)],
            CompositionOffsets = [(1, 500), (1, 1500), (1, 500), (1, 0)],
            SyncSamples = [1, 3],
        };
        var bytes = Mp4Fixture.Create(new Mp4FileSpec { Tracks = [track] });

        // act
        var result = Mp4KeyframeReader.TryRead(new EbmlMemorySource(bytes));

        // assert
        result.Status.ShouldBe(Mp4ReadStatus.Ok, result.Reason);
        result.Index!.Keyframes.ShouldBe([0.5, 2.5], tolerance: 0.000001);
        result.Index.Duration.ShouldBe(4, tolerance: 0.000001);
    }

    [Fact]
    public void TryRead_SignedCompositionOffsetsWithEdit_SkipsPreEditKeyframe()
    {
        // arrange
        var track = new Mp4TrackSpec
        {
            Deltas = [(4, 1000)],
            CompositionVersion = 1,
            CompositionOffsets = [(1, -500), (1, 500), (1, -500), (1, 0)],
            SyncSamples = [1, 2, 4],
            Edits = [new Mp4EditSpec(4000, 1000)],
        };
        var bytes = Mp4Fixture.Create(new Mp4FileSpec { Tracks = [track] });

        // act
        var result = Mp4KeyframeReader.TryRead(new EbmlMemorySource(bytes));

        // assert
        result.Status.ShouldBe(Mp4ReadStatus.Ok, result.Reason);
        result.Index!.Keyframes.ShouldBe([0.5, 2], tolerance: 0.000001);
        result.Index.Duration.ShouldBe(4, tolerance: 0.000001);
    }

    [Fact]
    public void TryRead_EditMediaTimeShift_RemovesInitialOffset()
    {
        // arrange
        var track = new Mp4TrackSpec
        {
            CompositionOffsets = [(8, 2000)],
            Edits = [new Mp4EditSpec(8000, 2000)],
        };
        var bytes = Mp4Fixture.Create(new Mp4FileSpec { Tracks = [track] });

        // act
        var result = Mp4KeyframeReader.TryRead(new EbmlMemorySource(bytes));

        // assert
        result.Status.ShouldBe(Mp4ReadStatus.Ok, result.Reason);
        result.Index!.Keyframes.ShouldBe([0, 4], tolerance: 0.000001);
        result.Index.Duration.ShouldBe(8, tolerance: 0.000001);
    }

    [Fact]
    public void TryRead_LeadingEmptyEdit_AddsOffsetToKeysAndDuration()
    {
        // arrange
        var track = new Mp4TrackSpec { Edits = [new Mp4EditSpec(1500, -1), new Mp4EditSpec(8000, 0)] };
        var bytes = Mp4Fixture.Create(new Mp4FileSpec { Tracks = [track] });

        // act
        var result = Mp4KeyframeReader.TryRead(new EbmlMemorySource(bytes));

        // assert
        result.Status.ShouldBe(Mp4ReadStatus.Ok, result.Reason);
        result.Index!.Keyframes.ShouldBe([1.5, 5.5], tolerance: 0.000001);
        result.Index.Duration.ShouldBe(9.5, tolerance: 0.000001);
    }

    [Fact]
    public void TryRead_EditListVersion1_ReadsIndex()
    {
        // arrange
        var track = new Mp4TrackSpec { EditVersion = 1, Edits = [new Mp4EditSpec(8000, 1000)] };
        var bytes = Mp4Fixture.Create(new Mp4FileSpec { Tracks = [track] });

        // act
        var result = Mp4KeyframeReader.TryRead(new EbmlMemorySource(bytes));

        // assert
        result.Status.ShouldBe(Mp4ReadStatus.Ok, result.Reason);
        result.Index!.Keyframes.ShouldBe([3], tolerance: 0.000001);
        result.Index.Duration.ShouldBe(8, tolerance: 0.000001);
    }

    [Fact]
    public void TryRead_Version1Headers_ReadTimescales()
    {
        // arrange
        var track = new Mp4TrackSpec { MediaVersion = 1 };
        var bytes = Mp4Fixture.Create(new Mp4FileSpec { MovieVersion = 1, Tracks = [track] });

        // act
        var result = Mp4KeyframeReader.TryRead(new EbmlMemorySource(bytes));

        // assert
        result.Status.ShouldBe(Mp4ReadStatus.Ok, result.Reason);
        result.Index!.Keyframes.ShouldBe([0, 4], tolerance: 0.000001);
    }

    [Fact]
    public void TryRead_AudioEmptyEditDominatesDuration_UsesNearConversion()
    {
        // arrange
        var video = new Mp4TrackSpec { Deltas = [(2, 1000)], SyncSamples = [1] };
        var audio = new Mp4TrackSpec
        {
            Handler = "soun",
            Timescale = 44100,
            Deltas = [(100, 441)],
            SyncSamples = null,
            Edits = [new Mp4EditSpec(1509, -1), new Mp4EditSpec(1000, 0)],
        };
        var bytes = Mp4Fixture.Create(new Mp4FileSpec { Tracks = [video, audio] });

        // act
        var result = Mp4KeyframeReader.TryRead(new EbmlMemorySource(bytes));

        // assert
        result.Status.ShouldBe(Mp4ReadStatus.Ok, result.Reason);
        result.Index!.Keyframes.ShouldBe([0], tolerance: 0.000001);
        result.Index.Duration.ShouldBe(2.509002, tolerance: 0.000001);
    }

    [Fact]
    public void TryRead_SegmentLongerThanMedia_CapsDurationAtSampleDuration()
    {
        // arrange
        var track = new Mp4TrackSpec { Edits = [new Mp4EditSpec(12000, 0)] };
        var bytes = Mp4Fixture.Create(new Mp4FileSpec { Tracks = [track] });

        // act
        var result = Mp4KeyframeReader.TryRead(new EbmlMemorySource(bytes));

        // assert
        result.Status.ShouldBe(Mp4ReadStatus.Ok, result.Reason);
        result.Index!.Duration.ShouldBe(8, tolerance: 0.000001);
    }

    [Fact]
    public void TryRead_FirstVideoTrackWins()
    {
        // arrange
        var audio = new Mp4TrackSpec { Handler = "soun", SyncSamples = null };
        var secondVideo = new Mp4TrackSpec { SyncSamples = [2] };
        var bytes = Mp4Fixture.Create(new Mp4FileSpec { Tracks = [audio, new Mp4TrackSpec(), secondVideo] });

        // act
        var result = Mp4KeyframeReader.TryRead(new EbmlMemorySource(bytes));

        // assert
        result.Status.ShouldBe(Mp4ReadStatus.Ok, result.Reason);
        result.Index!.Keyframes.ShouldBe([0, 4], tolerance: 0.000001);
    }

    [Fact]
    public void TryRead_KeyExactlyAtEditEnd_IsExcluded()
    {
        // arrange
        var track = new Mp4TrackSpec { Edits = [new Mp4EditSpec(4000, 0)] };
        var bytes = Mp4Fixture.Create(new Mp4FileSpec { Tracks = [track] });

        // act
        var result = Mp4KeyframeReader.TryRead(new EbmlMemorySource(bytes));

        // assert
        result.Status.ShouldBe(Mp4ReadStatus.Ok, result.Reason);
        result.Index!.Keyframes.ShouldBe([0], tolerance: 0.000001);
        result.Index.Duration.ShouldBe(4, tolerance: 0.000001);
    }

    [Fact]
    public void TryRead_KeyExactlyAtDuration_IsAllowed()
    {
        // arrange
        var track = new Mp4TrackSpec
        {
            Deltas = [(4, 1000)],
            CompositionOffsets = [(3, 0), (1, 1000)],
            SyncSamples = [4],
        };
        var bytes = Mp4Fixture.Create(new Mp4FileSpec { Tracks = [track] });

        // act
        var result = Mp4KeyframeReader.TryRead(new EbmlMemorySource(bytes));

        // assert
        result.Status.ShouldBe(Mp4ReadStatus.Ok, result.Reason);
        result.Index!.Keyframes.ShouldBe([4], tolerance: 0.000001);
        result.Index.Duration.ShouldBe(4, tolerance: 0.000001);
    }

    [Fact]
    public void TryRead_NearMicrosecondRounding_MatchesFfprobePrint()
    {
        // arrange
        var track = new Mp4TrackSpec
        {
            Timescale = 15360,
            Deltas = [(180, 512)],
            CompositionOffsets = [(178, 0), (1, 512), (1, 0)],
            SyncSamples = [179],
            Edits = [new Mp4EditSpec(92160, 512)],
        };
        var bytes = Mp4Fixture.Create(new Mp4FileSpec { MovieTimescale = 15360, Tracks = [track] });

        // act
        var result = Mp4KeyframeReader.TryRead(new EbmlMemorySource(bytes));

        // assert
        result.Status.ShouldBe(Mp4ReadStatus.Ok, result.Reason);
        result.Index!.Keyframes.ShouldBe([5.933333], tolerance: 0.000001);
        result.Index.Duration.ShouldBe(6, tolerance: 0.000001);
    }

    [Fact]
    public void TryRead_ZeroCountDeltaEntries_AreIgnored()
    {
        // arrange
        var track = new Mp4TrackSpec { Deltas = [(0, 999), (4, 1000), (0, 5)], SyncSamples = [1] };
        var bytes = Mp4Fixture.Create(new Mp4FileSpec { Tracks = [track] });

        // act
        var result = Mp4KeyframeReader.TryRead(new EbmlMemorySource(bytes));

        // assert
        result.Status.ShouldBe(Mp4ReadStatus.Ok, result.Reason);
        result.Index!.Keyframes.ShouldBe([0], tolerance: 0.000001);
        result.Index.Duration.ShouldBe(4, tolerance: 0.000001);
    }

    [Fact]
    public void TryRead_FragmentedMovie_ReturnsUnusable() =>
        ShouldBeUnusable(Mp4Fixture.Create(new Mp4FileSpec { FragmentedMovie = true }));

    [Fact]
    public void TryRead_FragmentedMoof_ReturnsUnusable() =>
        ShouldBeUnusable(Mp4Fixture.Create(new Mp4FileSpec { FragmentedMoof = true }));

    [Fact]
    public void TryRead_FragmentedMoofAtFront_ReturnsUnusable() =>
        ShouldBeUnusable(Mp4Fixture.Create(new Mp4FileSpec { MoovAtFront = true, FragmentedMoof = true }));

    [Fact]
    public void TryRead_MissingSyncSamples_ReturnsUnusable() =>
        ShouldBeUnusable(Mp4Fixture.Create(new Mp4FileSpec { Tracks = [new Mp4TrackSpec { SyncSamples = null }] }));

    [Fact]
    public void TryRead_EmptySyncSamples_ReturnsUnusable() =>
        ShouldBeUnusable(Mp4Fixture.Create(new Mp4FileSpec { Tracks = [new Mp4TrackSpec { SyncSamples = [] }] }));

    [Fact]
    public void TryRead_NoVideoTrack_ReturnsUnusable() =>
        ShouldBeUnusable(Mp4Fixture.Create(new Mp4FileSpec
        {
            Tracks = [new Mp4TrackSpec { Handler = "soun", SyncSamples = null }],
        }));

    [Fact]
    public void TryRead_MultipleMediaEdits_ReturnsUnusable() =>
        ShouldBeUnusable(Mp4Fixture.Create(new Mp4FileSpec
        {
            Tracks = [new Mp4TrackSpec { Edits = [new Mp4EditSpec(4000, 0), new Mp4EditSpec(4000, 4000)] }],
        }));

    [Fact]
    public void TryRead_NonUnitEditRate_ReturnsUnusable() =>
        ShouldBeUnusable(Mp4Fixture.Create(new Mp4FileSpec
        {
            Tracks = [new Mp4TrackSpec { Edits = [new Mp4EditSpec(8000, 0, RateInteger: 2)] }],
        }));

    [Fact]
    public void TryRead_FractionalEditRate_ReturnsUnusable() =>
        ShouldBeUnusable(Mp4Fixture.Create(new Mp4FileSpec
        {
            Tracks = [new Mp4TrackSpec { Edits = [new Mp4EditSpec(8000, 0, RateFraction: 1)] }],
        }));

    [Fact]
    public void TryRead_AllEmptyEdits_ReturnsUnusable() =>
        ShouldBeUnusable(Mp4Fixture.Create(new Mp4FileSpec
        {
            Tracks = [new Mp4TrackSpec { Edits = [new Mp4EditSpec(1000, -1)] }],
        }));

    [Fact]
    public void TryRead_TrailingEmptyEdit_ReturnsUnusable() =>
        ShouldBeUnusable(Mp4Fixture.Create(new Mp4FileSpec
        {
            Tracks = [new Mp4TrackSpec { Edits = [new Mp4EditSpec(8000, 0), new Mp4EditSpec(1000, -1)] }],
        }));

    [Fact]
    public void TryRead_RapSampleGroup_ReturnsUnusable() =>
        ShouldBeUnusable(Mp4Fixture.Create(new Mp4FileSpec { Tracks = [new Mp4TrackSpec { RapGroup = true }] }));

    [Fact]
    public void TryRead_RapSampleDescription_ReturnsUnusable() =>
        ShouldBeUnusable(Mp4Fixture.Create(new Mp4FileSpec { Tracks = [new Mp4TrackSpec { RapDescription = true }] }));

    [Fact]
    public void TryRead_DecodingCountDisagrees_ReturnsUnusable() =>
        ShouldBeUnusable(Mp4Fixture.Create(new Mp4FileSpec { Tracks = [new Mp4TrackSpec { SampleCount = 7 }] }));

    [Fact]
    public void TryRead_CompositionCountDisagrees_ReturnsUnusable() =>
        ShouldBeUnusable(Mp4Fixture.Create(new Mp4FileSpec
        {
            Tracks = [new Mp4TrackSpec { CompositionOffsets = [(2, 0)] }],
        }));

    [Fact]
    public void TryRead_SyncSampleZero_ReturnsUnusable() =>
        ShouldBeUnusable(Mp4Fixture.Create(new Mp4FileSpec { Tracks = [new Mp4TrackSpec { SyncSamples = [0, 1] }] }));

    [Fact]
    public void TryRead_SyncSampleBeyondCount_ReturnsUnusable() =>
        ShouldBeUnusable(Mp4Fixture.Create(new Mp4FileSpec { Tracks = [new Mp4TrackSpec { SyncSamples = [9] }] }));

    [Fact]
    public void TryRead_SyncSamplesDecreasing_ReturnsUnusable() =>
        ShouldBeUnusable(Mp4Fixture.Create(new Mp4FileSpec { Tracks = [new Mp4TrackSpec { SyncSamples = [5, 1] }] }));

    [Fact]
    public void TryRead_SyncSamplesDuplicated_ReturnsUnusable() =>
        ShouldBeUnusable(Mp4Fixture.Create(new Mp4FileSpec { Tracks = [new Mp4TrackSpec { SyncSamples = [1, 1, 5] }] }));

    [Fact]
    public void TryRead_MediaDurationDiffers_UsesSampleTableDuration()
    {
        // arrange
        var bytes = Mp4Fixture.Create(new Mp4FileSpec { Tracks = [new Mp4TrackSpec { MediaDuration = 7000 }] });

        // act
        var result = Mp4KeyframeReader.TryRead(new EbmlMemorySource(bytes));

        // assert
        result.Status.ShouldBe(Mp4ReadStatus.Ok, result.Reason);
        result.Index!.Keyframes.ShouldBe([0, 4], tolerance: 0.000001);
        result.Index.Duration.ShouldBe(8, tolerance: 0.000001);
    }

    [Fact]
    public void TryRead_MissingSampleSizes_ReturnsUnusable() =>
        ShouldBeUnusable(Mp4Fixture.Create(new Mp4FileSpec { Tracks = [new Mp4TrackSpec { OmitSampleSizes = true }] }));

    [Fact]
    public void TryRead_NegativePresentation_ReturnsUnusable() =>
        ShouldBeUnusable(Mp4Fixture.Create(new Mp4FileSpec
        {
            Tracks =
            [new Mp4TrackSpec
            {
                Deltas = [(2, 1000)],
                CompositionVersion = 1,
                CompositionOffsets = [(1, -500), (1, 0)],
                SyncSamples = [1],
            }],
        }));

    [Fact]
    public void TryRead_UnsortedKeyframes_ReturnsUnusable() =>
        ShouldBeUnusable(Mp4Fixture.Create(new Mp4FileSpec
        {
            Tracks =
            [new Mp4TrackSpec
            {
                Deltas = [(4, 1000)],
                CompositionOffsets = [(1, 3000), (3, 0)],
                SyncSamples = [1, 2],
            }],
        }));

    [Fact]
    public void TryRead_LastKeyframeAfterDuration_ReturnsUnusable() =>
        ShouldBeUnusable(Mp4Fixture.Create(new Mp4FileSpec
        {
            Tracks =
            [new Mp4TrackSpec
            {
                Deltas = [(4, 1000)],
                CompositionOffsets = [(3, 0), (1, 9000)],
                SyncSamples = [4],
            }],
        }));

    [Fact]
    public void TryRead_NoKeyframeInEdit_ReturnsUnusable() =>
        ShouldBeUnusable(Mp4Fixture.Create(new Mp4FileSpec
        {
            Tracks = [new Mp4TrackSpec { Edits = [new Mp4EditSpec(1000, 7000)] }],
        }));

    [Fact]
    public void TryRead_MissingMovieHeader_ReturnsUnusable() =>
        ShouldBeUnusable(Mp4Fixture.Create(new Mp4FileSpec { OmitMovieHeader = true }));

    [Fact]
    public void TryRead_ZeroMovieTimescale_ReturnsUnusable() =>
        ShouldBeUnusable(Mp4Fixture.Create(new Mp4FileSpec { MovieTimescale = 0 }));

    [Fact]
    public void TryRead_ZeroMediaTimescale_ReturnsUnusable() =>
        ShouldBeUnusable(Mp4Fixture.Create(new Mp4FileSpec { Tracks = [new Mp4TrackSpec { Timescale = 0 }] }));

    [Fact]
    public void TryRead_DeclaredDeltaEntriesBeyondBox_ReturnsUnusable() =>
        ShouldBeUnusable(Mp4Fixture.Create(new Mp4FileSpec
        {
            Tracks = [new Mp4TrackSpec { Deltas = [(8, 1000)], DeclaredDeltaEntries = 5 }],
        }));

    [Fact]
    public void TryRead_UnsupportedCompositionVersion_ReturnsUnusable() =>
        ShouldBeUnusable(Mp4Fixture.Create(new Mp4FileSpec
        {
            Tracks = [new Mp4TrackSpec { CompositionVersion = 2, CompositionOffsets = [(8, 0)] }],
        }));

    [Fact]
    public void TryRead_UnsupportedEditVersion_ReturnsUnusable() =>
        ShouldBeUnusable(Mp4Fixture.Create(new Mp4FileSpec
        {
            Tracks = [new Mp4TrackSpec { EditVersion = 2, Edits = [new Mp4EditSpec(8000, 0)] }],
        }));

    [Fact]
    public void TryRead_UnsupportedMediaVersion_ReturnsUnusable() =>
        ShouldBeUnusable(Mp4Fixture.Create(new Mp4FileSpec { Tracks = [new Mp4TrackSpec { MediaVersion = 2 }] }));

    [Fact]
    public void TryRead_UnsupportedMovieVersion_ReturnsUnusable() =>
        ShouldBeUnusable(Mp4Fixture.Create(new Mp4FileSpec { MovieVersion = 2 }));

    [Fact]
    public void TryRead_DuplicateMoov_ReturnsUnusable() =>
        ShouldBeUnusable(Mp4Fixture.Create(new Mp4FileSpec { DuplicateMoov = true }));

    [Fact]
    public void TryRead_SampleCountOverLimit_ReturnsUnusable() =>
        ShouldBeUnusable(Mp4Fixture.Create(new Mp4FileSpec
        {
            Tracks = [new Mp4TrackSpec { Deltas = [(8_000_001, 1)], SyncSamples = [1] }],
        }));

    [Fact]
    public void TryRead_SampleCountAtLimit_ReadsIndex()
    {
        // arrange
        var bytes = Mp4Fixture.Create(new Mp4FileSpec
        {
            Tracks = [new Mp4TrackSpec { Deltas = [(8_000_000, 1)], SyncSamples = [1] }],
        });

        // act
        var result = Mp4KeyframeReader.TryRead(new EbmlMemorySource(bytes));

        // assert
        result.Status.ShouldBe(Mp4ReadStatus.Ok, result.Reason);
        result.Index!.Keyframes.ShouldBe([0], tolerance: 0.000001);
        result.Index.Duration.ShouldBe(8000, tolerance: 0.000001);
    }

    [Fact]
    public void TryRead_TableExactlyAtLimit_ReadsIndex()
    {
        // arrange
        var bytes = Mp4Fixture.Create(new Mp4FileSpec
        {
            Tracks = [new Mp4TrackSpec { DecodingTimePaddingEntries = 4_194_302 }],
        });

        // act
        var result = Mp4KeyframeReader.TryRead(new EbmlMemorySource(bytes));

        // assert
        result.Status.ShouldBe(Mp4ReadStatus.Ok, result.Reason);
        result.Index!.Duration.ShouldBe(8, tolerance: 0.000001);
    }

    [Fact]
    public void TryRead_TableOverLimit_ReturnsUnusable() =>
        ShouldBeUnusable(Mp4Fixture.Create(new Mp4FileSpec
        {
            Tracks = [new Mp4TrackSpec { DecodingTimePaddingEntries = 4_194_303 }],
        }));

    [Fact]
    public void TryRead_BoxPastParent_ReturnsUnusable()
    {
        // arrange
        var bytes = Mp4Fixture.Create();
        var offset = IndexOfType(bytes, "stts");
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(offset - 4), 4_000_000_000u);

        // act
        var result = Mp4KeyframeReader.TryRead(new EbmlMemorySource(bytes));

        // assert
        result.Status.ShouldBe(Mp4ReadStatus.Unusable);
    }

    [Fact]
    public void TryRead_TruncatedFile_ReturnsUnusable()
    {
        // arrange
        var bytes = Mp4Fixture.Create()[..100];

        // act
        var result = Mp4KeyframeReader.TryRead(new EbmlMemorySource(bytes));

        // assert
        result.Status.ShouldNotBe(Mp4ReadStatus.Ok);
    }

    [Fact]
    public void TryRead_UnknownFirstBox_ReturnsNotMp4()
    {
        // arrange
        var bytes = Encoding.ASCII.GetBytes("hello world, this is not a movie file");

        // act
        var result = Mp4KeyframeReader.TryRead(new EbmlMemorySource(bytes));

        // assert
        result.Status.ShouldBe(Mp4ReadStatus.NotMp4);
    }

    [Fact]
    public void TryRead_EbmlBytes_ReturnsNotMp4()
    {
        // arrange
        byte[] bytes = [0x1A, 0x45, 0xDF, 0xA3, 0x42, 0x86, 0x81, 0x01, 0x42, 0xF7, 0x81, 0x01];

        // act
        var result = Mp4KeyframeReader.TryRead(new EbmlMemorySource(bytes));

        // assert
        result.Status.ShouldBe(Mp4ReadStatus.NotMp4);
    }

    [Fact]
    public void TryRead_EmptyFile_ReturnsUnusable()
    {
        // act
        var result = Mp4KeyframeReader.TryRead(new EbmlMemorySource([]));

        // assert
        result.Status.ShouldBe(Mp4ReadStatus.Unusable);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(7)]
    public void TryRead_ShortFile_ReturnsNotOk(int length)
    {
        // arrange
        var bytes = Mp4Fixture.Create()[..length];

        // act
        var result = Mp4KeyframeReader.TryRead(new EbmlMemorySource(bytes));

        // assert
        result.Status.ShouldNotBe(Mp4ReadStatus.Ok);
    }

    [Fact]
    public void TryRead_MissingMoov_ReturnsUnusable()
    {
        // arrange
        byte[] bytes = [0, 0, 0, 8, (byte)'f', (byte)'r', (byte)'e', (byte)'e'];

        // act
        var result = Mp4KeyframeReader.TryRead(new EbmlMemorySource(bytes));

        // assert
        result.Status.ShouldBe(Mp4ReadStatus.Unusable);
    }

    [Fact]
    public void TryRead_SourceThrowsMalformed_ReturnsFixedReason()
    {
        // arrange
        var source = new ThrowingSource();

        // act
        var result = Mp4KeyframeReader.TryRead(source);

        // assert
        result.Status.ShouldBe(Mp4ReadStatus.Invalid);
        result.Reason.ShouldBe("Malformed MP4 data.");
    }

    private sealed class ThrowingSource : IEbmlByteSource
    {
        public long Length => 1024;

        public int Read(long offset, Span<byte> destination) => throw new IOException("boom detail");

        public void Dispose()
        {
        }
    }

    private static void ShouldBeUnusable(byte[] bytes)
    {
        var result = Mp4KeyframeReader.TryRead(new EbmlMemorySource(bytes));
        result.Status.ShouldBe(Mp4ReadStatus.Unusable, result.Reason);
        result.Index.ShouldBeNull();
    }

    private static int IndexOfType(byte[] bytes, string type)
    {
        var needle = Encoding.ASCII.GetBytes(type);
        for (var index = 4; index + needle.Length <= bytes.Length; index++)
        {
            if (bytes.AsSpan(index, needle.Length).SequenceEqual(needle))
            {
                return index;
            }
        }

        throw new InvalidOperationException("Box type not found.");
    }

    private static byte[] ToLargeMoov(byte[] bytes)
    {
        var offset = IndexOfType(bytes, "moov");
        var size = BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(offset - 4));
        var result = new byte[bytes.Length + 8];
        bytes.AsSpan(0, offset - 4).CopyTo(result);
        result.AsSpan(offset - 4, 4).Clear();
        result[offset - 1] = 1;
        Encoding.ASCII.GetBytes("moov").CopyTo(result, offset);
        BinaryPrimitives.WriteUInt64BigEndian(result.AsSpan(offset + 4), size + 8UL);
        bytes.AsSpan(offset + 4).CopyTo(result.AsSpan(offset + 12));
        return result;
    }
}
