using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using MediaBrowser.Controller.IO;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.MediaEncoding;
using MediaBrowser.MediaEncoding.Attachments;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.IO;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Jellyfin.MediaEncoding.Tests.Attachments;

public sealed class AttachmentExtractorTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("jellyfin-attachments-").FullName;

    public static bool HasFfmpeg => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("FFMPEG_PATH"));

    [Theory]
    [InlineData(MediaStreamType.EmbeddedImage, "png", null)]
    [InlineData(MediaStreamType.Video, "png", "image/png")]
    [InlineData(MediaStreamType.Video, "mjpeg", null)]
    public async Task BulkExtraction_PictureOnly_DoesNotStartFfmpeg(MediaStreamType type, string codec, string? mimeType)
    {
        var source = CreateSource(type, codec, mimeType);
        var encoder = new Mock<IMediaEncoder>(MockBehavior.Strict);
        encoder.Setup(x => x.GetInputArgument(source.Path, source)).Returns("\"input.mkv\"");
        using var extractor = CreateExtractor(encoder.Object);

        await extractor.ExtractAllAttachments(source.Path, source, TestContext.Current.CancellationToken);

        encoder.VerifyGet(x => x.EncoderPath, Times.Never);
        Assert.Empty(Directory.GetFiles(_directory));
    }

    [Fact(SkipUnless = nameof(HasFfmpeg), Skip = "Set FFMPEG_PATH to run attachment extraction with ffmpeg.")]
    public async Task BulkExtraction_CoverAndFont_ExtractsFontWithoutFailingOnCover()
    {
        var source = CreateSource(MediaStreamType.EmbeddedImage, "png", "image/png");
        source.Path = Path.GetFullPath("Test Data/Attachments/cover-and-font.mkv");
        source.MediaStreams = new List<MediaStream>(source.MediaStreams) { new() { Index = 0, Type = MediaStreamType.Video } };
        source.MediaAttachments = new List<MediaAttachment>(source.MediaAttachments) { new() { Index = 4, Codec = "ttf", FileName = "Test.ttf" } };
        var encoder = new Mock<IMediaEncoder>(MockBehavior.Strict);
        encoder.Setup(x => x.GetInputArgument(source.Path, source)).Returns("\"" + source.Path + "\"");
        encoder.SetupGet(x => x.EncoderPath).Returns(Environment.GetEnvironmentVariable("FFMPEG_PATH")!);
        using var extractor = CreateExtractor(encoder.Object);

        await extractor.ExtractAllAttachments(source.Path, source, TestContext.Current.CancellationToken);

        Assert.False(File.Exists(Path.Combine(_directory, "TAG.png")));
        Assert.Equal("Jellyfin attachment extraction regression fixture\n", await File.ReadAllTextAsync(Path.Combine(_directory, "Test.ttf"), TestContext.Current.CancellationToken));
        // An already extracted font must not launch another process on a playback retry.
        await extractor.ExtractAllAttachments(source.Path, source, TestContext.Current.CancellationToken);
        encoder.VerifyGet(x => x.EncoderPath, Times.Once);
    }

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private static MediaSourceInfo CreateSource(MediaStreamType type, string codec, string? mimeType) => new()
    {
        Id = "857d10e05c639061dd9b88a5abfdd13e",
        Path = "input.mkv",
        MediaStreams = new List<MediaStream> { new() { Index = 3, Type = type, Codec = codec } },
        MediaAttachments = new List<MediaAttachment> { new() { Index = 3, Codec = codec, MimeType = mimeType, FileName = "TAG.png" } }
    };

    private AttachmentExtractor CreateExtractor(IMediaEncoder encoder)
    {
        var paths = new Mock<IPathManager>(MockBehavior.Strict);
        paths.Setup(x => x.GetAttachmentFolderPath(It.IsAny<string>())).Returns(_directory);
        paths.Setup(x => x.GetAttachmentPath(It.IsAny<string>(), It.IsAny<string>()))
            .Returns((string id, string name) => Path.Combine(_directory, name));
        var files = new Mock<IFileSystem>();
        files.Setup(x => x.DeleteFile(It.IsAny<string>())).Callback((string path) => File.Delete(path));
        return new AttachmentExtractor(NullLogger<AttachmentExtractor>.Instance, files.Object, encoder, Mock.Of<IMediaSourceManager>(), paths.Object);
    }
}
