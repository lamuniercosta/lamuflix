using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Domain;
using LamuFlix.Core.Options;
using LamuFlix.Core.Pipeline;
using LamuFlix.Core.Ports;
using LamuFlix.Infrastructure.FileSystem;
using Microsoft.Extensions.Hosting;
using NSubstitute;

namespace LamuFlix.UnitTests.FileSystem;

public sealed class SubtitleSidecarStoreTests
{
    private const string MovieFolder = "Heat (1995)";
    private const string PrimaryFileName = "Heat.1995.1080p.mkv";
    private const string SidecarFileName = "Heat.1995.1080p.srt";
    private const int ServingBound = 4096;

    [Fact]
    public async Task ExistsAsync_ExactBasenameSidecarPresent_ReturnsTrue()
    {
        // arrange
        using var library = new TemporaryDirectory();
        library.WriteFile(Path.Combine(MovieFolder, PrimaryFileName), PrimaryPayload());
        library.WriteFile(Path.Combine(MovieFolder, SidecarFileName), SidecarPayload());
        var store = CreateStore(library.Root);
        var ct = TestContext.Current.CancellationToken;

        // act
        var exists = await store.ExistsAsync(new LibraryPath(MovieFolder), PrimaryFileName, ct);

        // assert
        exists.ShouldBeTrue();
    }

    [Fact]
    public async Task ExistsAsync_OnlyLanguageSuffixedSidecars_ReturnsFalse()
    {
        // arrange
        using var library = new TemporaryDirectory();
        library.WriteFile(Path.Combine(MovieFolder, PrimaryFileName), PrimaryPayload());
        library.WriteFile(Path.Combine(MovieFolder, "Heat.1995.1080p.en.srt"), SidecarPayload());
        library.WriteFile(Path.Combine(MovieFolder, "Heat.1995.1080p.pob.srt"), SidecarPayload());
        var store = CreateStore(library.Root);
        var ct = TestContext.Current.CancellationToken;

        // act
        var exists = await store.ExistsAsync(new LibraryPath(MovieFolder), PrimaryFileName, ct);

        // assert
        exists.ShouldBeFalse();
    }

    [Fact]
    public async Task ExistsAsync_MissingFolder_ThrowsNotFound()
    {
        // arrange
        using var library = new TemporaryDirectory();
        var store = CreateStore(library.Root);
        var ct = TestContext.Current.CancellationToken;

        // act
        var act = () => store.ExistsAsync(new LibraryPath("Absent (1999)"), PrimaryFileName, ct);

        // assert
        await Should.ThrowAsync<NotFoundException>(act);
    }

    [Fact]
    public async Task ReadAsync_ExactBasenameSidecar_ReturnsExactBytes()
    {
        // arrange
        using var library = new TemporaryDirectory();
        var expected = SidecarPayload();
        library.WriteFile(Path.Combine(MovieFolder, PrimaryFileName), PrimaryPayload());
        library.WriteFile(Path.Combine(MovieFolder, SidecarFileName), expected);
        var store = CreateStore(library.Root);
        var ct = TestContext.Current.CancellationToken;

        // act
        var bytes = await store.ReadAsync(new LibraryPath(MovieFolder), PrimaryFileName, ServingBound, ct);

        // assert
        bytes.ShouldBe(expected);
    }

    [Fact]
    public async Task ReadAsync_SidecarAbsent_ThrowsNotFound()
    {
        // arrange
        using var library = new TemporaryDirectory();
        library.WriteFile(Path.Combine(MovieFolder, PrimaryFileName), PrimaryPayload());
        var store = CreateStore(library.Root);
        var ct = TestContext.Current.CancellationToken;

        // act
        var act = () => store.ReadAsync(new LibraryPath(MovieFolder), PrimaryFileName, ServingBound, ct);

        // assert
        await Should.ThrowAsync<NotFoundException>(act);
    }

    [Fact]
    public async Task ReadAsync_PayloadExactlyAtBound_ReturnsBytes()
    {
        // arrange
        using var library = new TemporaryDirectory();
        var payload = SidecarPayload();
        library.WriteFile(Path.Combine(MovieFolder, PrimaryFileName), PrimaryPayload());
        library.WriteFile(Path.Combine(MovieFolder, SidecarFileName), payload);
        var store = CreateStore(library.Root);
        var ct = TestContext.Current.CancellationToken;

        // act
        var bytes = await store.ReadAsync(new LibraryPath(MovieFolder), PrimaryFileName, payload.Length, ct);

        // assert
        bytes.Length.ShouldBe(payload.Length);
    }

    [Fact]
    public async Task ReadAsync_PayloadOverBound_ThrowsValidation()
    {
        // arrange
        using var library = new TemporaryDirectory();
        var payload = SidecarPayload();
        library.WriteFile(Path.Combine(MovieFolder, PrimaryFileName), PrimaryPayload());
        library.WriteFile(Path.Combine(MovieFolder, SidecarFileName), payload);
        var store = CreateStore(library.Root);
        var ct = TestContext.Current.CancellationToken;

        // act
        var act = () => store.ReadAsync(new LibraryPath(MovieFolder), PrimaryFileName, payload.Length - 1, ct);

        // assert
        await Should.ThrowAsync<ValidationException>(act);
    }

    [Fact]
    public async Task ReadAsync_SidecarOutsideAuthorizedRoot_ThrowsAccessDenied()
    {
        // arrange
        using var library = new TemporaryDirectory();
        using var outside = new TemporaryDirectory();
        library.WriteFile(Path.Combine(MovieFolder, PrimaryFileName), PrimaryPayload());
        outside.WriteFile(Path.Combine(MovieFolder, SidecarFileName), SidecarPayload());
        var store = CreateStore(library.Root);
        var ct = TestContext.Current.CancellationToken;
        var outsideMovieFolder = Path.Combine(outside.Root, MovieFolder);

        // act
        var act = () => store.ReadAsync(
            new LibraryPath(outsideMovieFolder),
            PrimaryFileName,
            ServingBound,
            ct);

        // assert
        await Should.ThrowAsync<LibraryFileAccessDeniedException>(act);
    }

    [Fact]
    public async Task ReadAsync_LinkedSidecar_ThrowsAccessDeniedWithoutServingTargetBytes()
    {
        // arrange
        using var library = new TemporaryDirectory();
        using var outside = new TemporaryDirectory();
        library.WriteFile(Path.Combine(MovieFolder, PrimaryFileName), PrimaryPayload());
        var target = outside.WriteFile("outside.srt", SidecarPayload());
        CreateFileLinkOrFail(Path.Combine(library.Root, MovieFolder, SidecarFileName), target);
        var store = CreateStore(library.Root);
        var ct = TestContext.Current.CancellationToken;

        // act
        var act = () => store.ReadAsync(new LibraryPath(MovieFolder), PrimaryFileName, ServingBound, ct);

        // assert
        await Should.ThrowAsync<LibraryFileAccessDeniedException>(act);
    }

    [Fact]
    public async Task CreateAsync_AbsentSidecar_CreatesExactBasenameAtomicallyWithDeclaredUtf8Bytes()
    {
        // arrange
        using var library = new TemporaryDirectory();
        library.WriteFile(Path.Combine(MovieFolder, PrimaryFileName), PrimaryPayload());
        var store = CreateStore(library.Root);
        var ct = TestContext.Current.CancellationToken;
        var content = SidecarPayload();

        // act
        var result = await store.CreateAsync(new LibraryPath(MovieFolder), PrimaryFileName, content, ct);

        // assert
        result.ShouldBe(SubtitleSidecarWriteResult.Created);
        var created = Path.Combine(library.Root, MovieFolder, SidecarFileName);
        var written = await File.ReadAllBytesAsync(created, ct);
        written.ShouldBe(DeclaredSidecarPayload());
        Directory.GetFiles(Path.Combine(library.Root, MovieFolder), "*.tmp").ShouldBeEmpty();
    }

    [Fact]
    public async Task CreateAsync_ContentWithoutByteOrderMark_DeclaresUtf8()
    {
        // arrange
        using var library = new TemporaryDirectory();
        library.WriteFile(Path.Combine(MovieFolder, PrimaryFileName), PrimaryPayload());
        var store = CreateStore(library.Root);
        var ct = TestContext.Current.CancellationToken;
        var content = "1\n00:00:01,000 --> 00:00:02,000\nAção e atenção\n"u8.ToArray();

        // act
        await store.CreateAsync(new LibraryPath(MovieFolder), PrimaryFileName, content, ct);

        // assert
        var written = await File.ReadAllBytesAsync(
            Path.Combine(library.Root, MovieFolder, SidecarFileName), ct);
        written.Take(3).ShouldBe(new byte[] { 0xEF, 0xBB, 0xBF });
        written.Skip(3).ShouldBe(content);
    }

    [Fact]
    public async Task CreateAsync_ContentAlreadyDeclaredUtf8_KeepsASingleByteOrderMark()
    {
        // arrange
        using var library = new TemporaryDirectory();
        library.WriteFile(Path.Combine(MovieFolder, PrimaryFileName), PrimaryPayload());
        var store = CreateStore(library.Root);
        var ct = TestContext.Current.CancellationToken;
        var content = DeclaredSidecarPayload();

        // act
        await store.CreateAsync(new LibraryPath(MovieFolder), PrimaryFileName, content, ct);

        // assert
        var written = await File.ReadAllBytesAsync(
            Path.Combine(library.Root, MovieFolder, SidecarFileName), ct);
        written.ShouldBe(content);
    }

    [Fact]
    public async Task CreateAsync_Windows1252Content_LeavesBytesUndeclared()
    {
        // arrange
        using var library = new TemporaryDirectory();
        library.WriteFile(Path.Combine(MovieFolder, PrimaryFileName), PrimaryPayload());
        var store = CreateStore(library.Root);
        var ct = TestContext.Current.CancellationToken;
        var content = new byte[] { 0x31, 0x0A, 0x41, 0xE7, 0xE3, 0x6F, 0x0A };

        // act
        await store.CreateAsync(new LibraryPath(MovieFolder), PrimaryFileName, content, ct);

        // assert
        var written = await File.ReadAllBytesAsync(
            Path.Combine(library.Root, MovieFolder, SidecarFileName), ct);
        written.ShouldBe(content);
    }

    [Fact]
    public async Task CreateAsync_ExistingSidecar_ReturnsAlreadyPresentAndNeverOverwrites()
    {
        // arrange
        using var library = new TemporaryDirectory();
        var original = SidecarPayload();
        library.WriteFile(Path.Combine(MovieFolder, PrimaryFileName), PrimaryPayload());
        library.WriteFile(Path.Combine(MovieFolder, SidecarFileName), original);
        var store = CreateStore(library.Root);
        var ct = TestContext.Current.CancellationToken;

        // act
        var result = await store.CreateAsync(
            new LibraryPath(MovieFolder),
            PrimaryFileName,
            "replacement content"u8.ToArray(),
            ct);

        // assert
        result.ShouldBe(SubtitleSidecarWriteResult.AlreadyPresent);
        var preserved = await File.ReadAllBytesAsync(Path.Combine(library.Root, MovieFolder, SidecarFileName), ct);
        preserved.ShouldBe(original);
    }

    [Fact]
    public async Task CreateAsync_CancelledBeforeCreate_LeavesNoSidecarAndNoTempFile()
    {
        // arrange
        using var library = new TemporaryDirectory();
        library.WriteFile(Path.Combine(MovieFolder, PrimaryFileName), PrimaryPayload());
        var store = CreateStore(library.Root);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var token = cancellation.Token;

        // act
        var act = () => store.CreateAsync(
            new LibraryPath(MovieFolder),
            PrimaryFileName,
            SidecarPayload(),
            token);

        // assert
        await Should.ThrowAsync<OperationCanceledException>(act);
        var folder = Path.Combine(library.Root, MovieFolder);
        File.Exists(Path.Combine(folder, SidecarFileName)).ShouldBeFalse();
        Directory.GetFiles(folder, "*.tmp").ShouldBeEmpty();
    }

    [Fact]
    public async Task CreateAsync_FolderOutsideAuthorizedRoot_ThrowsAccessDeniedWithoutWriting()
    {
        // arrange
        using var library = new TemporaryDirectory();
        using var outside = new TemporaryDirectory();
        outside.WriteFile(Path.Combine(MovieFolder, PrimaryFileName), PrimaryPayload());
        var store = CreateStore(library.Root);
        var ct = TestContext.Current.CancellationToken;
        var outsideMovieFolder = Path.Combine(outside.Root, MovieFolder);

        // act
        var act = () => store.CreateAsync(
            new LibraryPath(outsideMovieFolder),
            PrimaryFileName,
            SidecarPayload(),
            ct);

        // assert
        await Should.ThrowAsync<LibraryFileAccessDeniedException>(act);
        Directory.GetFiles(Path.Combine(outside.Root, MovieFolder), "*.srt").ShouldBeEmpty();
    }

    [Fact]
    public async Task CreateAsync_PathTraversalFolder_ThrowsAccessDenied()
    {
        // arrange
        using var library = new TemporaryDirectory();
        library.WriteFile(Path.Combine(MovieFolder, PrimaryFileName), PrimaryPayload());
        var store = CreateStore(library.Root);
        var ct = TestContext.Current.CancellationToken;

        // act
        var act = () => store.CreateAsync(
            new LibraryPath(MovieFolder),
            "../../escape.mkv",
            SidecarPayload(),
            ct);

        // assert
        await Should.ThrowAsync<LibraryFileAccessDeniedException>(act);
        Directory.GetFiles(library.Root, "*.srt", SearchOption.AllDirectories).ShouldBeEmpty();
    }

    [Fact]
    public async Task CreateAsync_TraversalPrimaryFileName_ThrowsAccessDenied()
    {
        // arrange
        using var library = new TemporaryDirectory();
        library.WriteFile(Path.Combine(MovieFolder, PrimaryFileName), PrimaryPayload());
        var store = CreateStore(library.Root);
        var ct = TestContext.Current.CancellationToken;

        // act
        var act = () => store.CreateAsync(
            new LibraryPath(MovieFolder),
            "..",
            SidecarPayload(),
            ct);

        // assert
        await Should.ThrowAsync<LibraryFileAccessDeniedException>(act);
    }

    [Fact]
    public async Task CreateAsync_LinkedExistingSidecarTarget_FailsClosedWithoutWriting()
    {
        // arrange
        using var library = new TemporaryDirectory();
        using var outside = new TemporaryDirectory();
        library.WriteFile(Path.Combine(MovieFolder, PrimaryFileName), PrimaryPayload());
        var target = outside.WriteFile("outside.srt", SidecarPayload());
        CreateFileLinkOrFail(Path.Combine(library.Root, MovieFolder, SidecarFileName), target);
        var store = CreateStore(library.Root);
        var ct = TestContext.Current.CancellationToken;

        // act
        var act = () => store.CreateAsync(
            new LibraryPath(MovieFolder),
            PrimaryFileName,
            "replacement"u8.ToArray(),
            ct);

        // assert
        await Should.ThrowAsync<LibraryFileAccessDeniedException>(act);
        var targetContent = await File.ReadAllBytesAsync(target, ct);
        targetContent.ShouldBe(SidecarPayload());
    }

    [Fact]
    public async Task CreateAsync_MissingPrimaryVideo_ThrowsNotFoundWithoutWriting()
    {
        // arrange
        using var library = new TemporaryDirectory();
        Directory.CreateDirectory(Path.Combine(library.Root, MovieFolder));
        var store = CreateStore(library.Root);
        var ct = TestContext.Current.CancellationToken;

        // act
        var act = () => store.CreateAsync(
            new LibraryPath(MovieFolder),
            PrimaryFileName,
            SidecarPayload(),
            ct);

        // assert
        await Should.ThrowAsync<NotFoundException>(act);
        Directory.GetFiles(Path.Combine(library.Root, MovieFolder), "*.srt").ShouldBeEmpty();
    }

    [Fact]
    public async Task PublishToSubsAsync_MissingSubsFolder_CreatesItAndWritesTheBsPlayerName()
    {
        // arrange
        using var library = new TemporaryDirectory();
        library.WriteFile(Path.Combine(MovieFolder, PrimaryFileName), PrimaryPayload());
        var store = CreateStore(library.Root);
        var ct = TestContext.Current.CancellationToken;
        var content = SidecarPayload();

        // act
        var result = await store.PublishToSubsAsync(
            new LibraryPath(MovieFolder), PrimaryFileName, "pt-BR", content, 10, ct);

        // assert
        result.Outcome.ShouldBe(SubtitlePublishOutcome.Published);
        result.FileName.ShouldBe("Heat.1995.1080p-pt-BR.srt");
        var published = Path.Combine(library.Root, MovieFolder, "Subs", result.FileName);
        (await File.ReadAllBytesAsync(published, ct)).ShouldBe(DeclaredSidecarPayload());
    }

    [Fact]
    public async Task PublishToSubsAsync_Utf8ContentWithoutByteOrderMark_DeclaresUtf8OnDisk()
    {
        // arrange
        using var library = new TemporaryDirectory();
        library.WriteFile(Path.Combine(MovieFolder, PrimaryFileName), PrimaryPayload());
        var store = CreateStore(library.Root);
        var ct = TestContext.Current.CancellationToken;
        var content = "1\n00:00:01,000 --> 00:00:02,000\nAção e atenção\n"u8.ToArray();

        // act
        var result = await store.PublishToSubsAsync(
            new LibraryPath(MovieFolder), PrimaryFileName, "pt-BR", content, 10, ct);

        // assert
        result.Outcome.ShouldBe(SubtitlePublishOutcome.Published);
        var published = await File.ReadAllBytesAsync(
            Path.Combine(library.Root, MovieFolder, "Subs", result.FileName), ct);
        published.Take(3).ShouldBe(new byte[] { 0xEF, 0xBB, 0xBF });
        published.Skip(3).ShouldBe(content);
    }

    [Fact]
    public async Task PublishToSubsAsync_Windows1252Content_LeavesBytesUndeclared()
    {
        // arrange
        using var library = new TemporaryDirectory();
        library.WriteFile(Path.Combine(MovieFolder, PrimaryFileName), PrimaryPayload());
        var store = CreateStore(library.Root);
        var ct = TestContext.Current.CancellationToken;
        var content = new byte[] { 0x31, 0x0A, 0x41, 0xE7, 0xE3, 0x6F, 0x0A };

        // act
        var result = await store.PublishToSubsAsync(
            new LibraryPath(MovieFolder), PrimaryFileName, "pt-BR", content, 10, ct);

        // assert
        result.Outcome.ShouldBe(SubtitlePublishOutcome.Published);
        var published = await File.ReadAllBytesAsync(
            Path.Combine(library.Root, MovieFolder, "Subs", result.FileName), ct);
        published.ShouldBe(content);
    }

    [Fact]
    public async Task PublishToSubsAsync_ExistingTargets_UseTheNextFreeParenSlotWithoutOverwriting()
    {
        // arrange
        using var library = new TemporaryDirectory();
        library.WriteFile(Path.Combine(MovieFolder, PrimaryFileName), PrimaryPayload());
        var existing = SidecarPayload();
        library.WriteFile(Path.Combine(MovieFolder, "Subs", "Heat.1995.1080p-pt-BR.srt"), existing);
        library.WriteFile(Path.Combine(MovieFolder, "Subs", "Heat.1995.1080p-pt-BR(1).srt"), existing);
        var store = CreateStore(library.Root);
        var ct = TestContext.Current.CancellationToken;

        // act
        var result = await store.PublishToSubsAsync(
            new LibraryPath(MovieFolder), PrimaryFileName, "pt-BR", "new"u8.ToArray(), 10, ct);

        // assert
        result.Outcome.ShouldBe(SubtitlePublishOutcome.Published);
        result.FileName.ShouldBe("Heat.1995.1080p-pt-BR(2).srt");
        (await File.ReadAllBytesAsync(
            Path.Combine(library.Root, MovieFolder, "Subs", "Heat.1995.1080p-pt-BR.srt"), ct)).ShouldBe(existing);
        (await File.ReadAllBytesAsync(
            Path.Combine(library.Root, MovieFolder, "Subs", "Heat.1995.1080p-pt-BR(1).srt"), ct)).ShouldBe(existing);
    }

    [Fact]
    public async Task PublishToSubsAsync_AttemptCeilingExhausted_ReportsExhaustionAndLeavesNoStaging()
    {
        // arrange
        using var library = new TemporaryDirectory();
        library.WriteFile(Path.Combine(MovieFolder, PrimaryFileName), PrimaryPayload());
        library.WriteFile(Path.Combine(MovieFolder, "Subs", "Heat.1995.1080p-pt-BR.srt"), SidecarPayload());
        var store = CreateStore(library.Root);
        var ct = TestContext.Current.CancellationToken;

        // act
        var result = await store.PublishToSubsAsync(
            new LibraryPath(MovieFolder), PrimaryFileName, "pt-BR", "new"u8.ToArray(), 1, ct);

        // assert
        result.Outcome.ShouldBe(SubtitlePublishOutcome.AttemptsExhausted);
        result.FileName.ShouldBeEmpty();
        Directory.GetFiles(Path.Combine(library.Root, MovieFolder, "Subs"), "*").Length.ShouldBe(1);
    }

    [Fact]
    public async Task PublishToSubsAsync_NeverLeavesLeadingDotStagingFilesBehind()
    {
        // arrange
        using var library = new TemporaryDirectory();
        library.WriteFile(Path.Combine(MovieFolder, PrimaryFileName), PrimaryPayload());
        var store = CreateStore(library.Root);
        var ct = TestContext.Current.CancellationToken;

        // act
        await store.PublishToSubsAsync(
            new LibraryPath(MovieFolder), PrimaryFileName, "en", SidecarPayload(), 10, ct);

        // assert
        Directory.GetFiles(Path.Combine(library.Root, MovieFolder, "Subs"), ".*", SearchOption.TopDirectoryOnly)
            .ShouldBeEmpty();
    }

    [Fact]
    public async Task PublishToSubsAsync_CancelledBeforePublish_CleansOwnedStagingAndThrows()
    {
        // arrange
        using var library = new TemporaryDirectory();
        library.WriteFile(Path.Combine(MovieFolder, PrimaryFileName), PrimaryPayload());
        var store = CreateStore(library.Root);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var token = cancellation.Token;

        // act
        var act = () => store.PublishToSubsAsync(
            new LibraryPath(MovieFolder), PrimaryFileName, "en", SidecarPayload(), 10, token);

        // assert
        await Should.ThrowAsync<OperationCanceledException>(act);
        var subs = Path.Combine(library.Root, MovieFolder, "Subs");
        Directory.GetFiles(subs, "*", SearchOption.TopDirectoryOnly).ShouldBeEmpty();
    }

    [Fact]
    public async Task PublishToSubsAsync_FolderOutsideAuthorizedRoot_ThrowsAccessDeniedWithoutWriting()
    {
        // arrange
        using var library = new TemporaryDirectory();
        using var outside = new TemporaryDirectory();
        outside.WriteFile(Path.Combine(MovieFolder, PrimaryFileName), PrimaryPayload());
        var store = CreateStore(library.Root);
        var ct = TestContext.Current.CancellationToken;
        var outsideMovieFolder = Path.Combine(outside.Root, MovieFolder);

        // act
        var act = () => store.PublishToSubsAsync(
            new LibraryPath(outsideMovieFolder), PrimaryFileName, "en", SidecarPayload(), 10, ct);

        // assert
        await Should.ThrowAsync<LibraryFileAccessDeniedException>(act);
        Directory.Exists(Path.Combine(outsideMovieFolder, "Subs")).ShouldBeFalse();
    }

    [Fact]
    public async Task PublishToSubsAsync_LinkedSubsDirectory_RefusesBeforeWritingOutside()
    {
        // arrange
        using var library = new TemporaryDirectory();
        using var outside = new TemporaryDirectory();
        library.WriteFile(Path.Combine(MovieFolder, PrimaryFileName), PrimaryPayload());
        var target = Path.Combine(outside.Root, "outside-dir");
        Directory.CreateDirectory(target);
        CreateDirectoryLinkOrFail(Path.Combine(library.Root, MovieFolder, "Subs"), target);
        var store = CreateStore(library.Root);
        var ct = TestContext.Current.CancellationToken;

        // act
        var act = () => store.PublishToSubsAsync(
            new LibraryPath(MovieFolder), PrimaryFileName, "en", SidecarPayload(), 10, ct);

        // assert
        await Should.ThrowAsync<LibraryFileAccessDeniedException>(act);
        Directory.GetFiles(target).ShouldBeEmpty();
    }

    [Fact]
    public async Task PublishToSubsAsync_UnsafeLanguageCode_ThrowsAccessDenied()
    {
        // arrange
        using var library = new TemporaryDirectory();
        library.WriteFile(Path.Combine(MovieFolder, PrimaryFileName), PrimaryPayload());
        var store = CreateStore(library.Root);
        var ct = TestContext.Current.CancellationToken;

        // act
        var act = () => store.PublishToSubsAsync(
            new LibraryPath(MovieFolder), PrimaryFileName, "../escape", SidecarPayload(), 10, ct);

        // assert
        await Should.ThrowAsync<LibraryFileAccessDeniedException>(act);
        Directory.GetFiles(library.Root, "*.srt", SearchOption.AllDirectories).ShouldBeEmpty();
    }

    [Fact]
    public async Task PublishToSubsAsync_MissingMovieFolder_ThrowsNotFound()
    {
        // arrange
        using var library = new TemporaryDirectory();
        var store = CreateStore(library.Root);
        var ct = TestContext.Current.CancellationToken;

        // act
        var act = () => store.PublishToSubsAsync(
            new LibraryPath("Absent (1999)"), PrimaryFileName, "en", SidecarPayload(), 10, ct);

        // assert
        await Should.ThrowAsync<NotFoundException>(act);
    }

    private static SubtitleSidecarStore CreateStore(string rootPath)
    {
        var hostEnvironment = Substitute.For<IHostEnvironment>();
        hostEnvironment.ContentRootPath.Returns(rootPath);
        var reader = new LibraryFileReader(
            Microsoft.Extensions.Options.Options.Create(new LibraryOptions { RootPath = rootPath }),
            hostEnvironment);
        return new SubtitleSidecarStore(
            reader,
            Microsoft.Extensions.Options.Options.Create(new LibraryOptions { RootPath = rootPath }),
            hostEnvironment);
    }

    private static byte[] PrimaryPayload() => [0x1A, 0x45, 0xDF, 0xA3, 0x42];

    private static byte[] SidecarPayload() =>
        "1\n00:00:01,000 --> 00:00:02,000\nhello subtitle\n"u8.ToArray();

    private static byte[] DeclaredSidecarPayload() => [0xEF, 0xBB, 0xBF, .. SidecarPayload()];

    private static void CreateFileLinkOrFail(string linkPath, string targetPath)
    {
        try
        {
            File.CreateSymbolicLink(linkPath, targetPath);
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            Assert.Fail($"A real symlink fixture is mandatory for this proof but could not be created: {exception.Message}");
        }
    }

    private static void CreateDirectoryLinkOrFail(string linkPath, string targetPath)
    {
        try
        {
            Directory.CreateSymbolicLink(linkPath, targetPath);
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            Assert.Fail($"A real directory symlink fixture is mandatory for this proof but could not be created: {exception.Message}");
        }
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        public TemporaryDirectory()
        {
            Root = Path.Combine(
                Path.GetTempPath(),
                "lamuflix-subtitle-sidecar-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Root);
        }

        public string Root { get; }

        public string WriteFile(string relativePath, byte[] contents)
        {
            var fullPath = Path.Combine(Root, relativePath);
            var directory = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllBytes(fullPath, contents);
            return fullPath;
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Root, recursive: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Test cleanup is best effort.
            }
        }
    }
}
