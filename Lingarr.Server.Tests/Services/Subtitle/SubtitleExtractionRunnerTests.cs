using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Lingarr.Server.Interfaces.Services;
using Lingarr.Server.Interfaces.Services.Subtitle;
using Lingarr.Server.Models.Extraction;
using Lingarr.Server.Services.Subtitle;
using Moq;
using Xunit;

namespace Lingarr.Server.Tests.Services.Subtitle;

public class SubtitleExtractionRunnerTests : IDisposable
{
    private const string FfprobePath = "/ffmpeg/ffprobe";
    private const string FileName = "Movie (2020)";

    private readonly string _directory;
    private readonly Mock<ISubtitleExtractionService> _extraction = new();
    private readonly SubtitleExtractionRunner _runner;
    private string _probeOutput = """{ "streams": [] }""";
    private string[] _filesWrittenByExtraction = [];

    public SubtitleExtractionRunnerTests()
    {
        _directory = Path.Combine(Path.GetTempPath(), $"lingarr-runner-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_directory);

        var processRunner = new Mock<IProcessRunner>();
        processRunner
            .Setup(runner => runner.Run(FfprobePath, It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new ProcessResult(0, _probeOutput, ""));
        var ffmpeg = new Mock<IFfmpegService>();
        ffmpeg.Setup(service => service.FfprobePath).Returns(FfprobePath);
        _extraction
            .Setup(service => service.ExtractSubtitles(_directory, FileName, It.IsAny<CancellationToken>()))
            .Callback(() =>
            {
                foreach (var file in _filesWrittenByExtraction)
                {
                    File.WriteAllText(Path.Combine(_directory, file), "1\n00:00:01,000 --> 00:00:02,000\nHi\n");
                }
            })
            .ReturnsAsync(() => _filesWrittenByExtraction.Length > 0);

        _runner = new SubtitleExtractionRunner(_extraction.Object, ffmpeg.Object, processRunner.Object);
    }

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private void CreateVideo() => File.WriteAllText(Path.Combine(_directory, $"{FileName}.mkv"), "");

    private static string Streams(params string[] codecs) =>
        "{ \"streams\": [" + string.Join(",", Array.ConvertAll(codecs, codec => $"{{ \"index\": 2, \"codec_name\": \"{codec}\" }}")) + "] }";

    [Fact]
    public async Task Run_WithoutVideo_ReturnsNoVideoFile()
    {
        var result = await _runner.Run(_directory, FileName, CancellationToken.None);
        Assert.Equal(ExtractionOutcome.NoVideoFile, result.Outcome);
    }

    [Fact]
    public async Task Run_WithoutSubtitleStreams_ReturnsNoEmbeddedSubtitles()
    {
        CreateVideo();
        var result = await _runner.Run(_directory, FileName, CancellationToken.None);
        Assert.Equal(ExtractionOutcome.NoEmbeddedSubtitles, result.Outcome);
    }

    [Fact]
    public async Task Run_WithOnlyImageSubtitles_ReturnsOnlyImageSubtitlesWithoutRunningExtraction()
    {
        CreateVideo();
        _probeOutput = Streams("hdmv_pgs_subtitle", "dvd_subtitle");

        var result = await _runner.Run(_directory, FileName, CancellationToken.None);

        Assert.Equal(ExtractionOutcome.OnlyImageSubtitles, result.Outcome);
        _extraction.Verify(
            service => service.ExtractSubtitles(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Run_WritingSubtitles_ReturnsHowManyWereWritten()
    {
        CreateVideo();
        _probeOutput = Streams("subrip", "subrip", "hdmv_pgs_subtitle");
        _filesWrittenByExtraction = [$"{FileName}.en.srt", $"{FileName}.en.forced.srt"];

        var result = await _runner.Run(_directory, FileName, CancellationToken.None);

        Assert.Equal(new ExtractionRunResult(ExtractionOutcome.Extracted, 2), result);
    }

    [Fact]
    public async Task Run_WhenEverythingWasAlreadyExtracted_ReturnsNothingNew()
    {
        CreateVideo();
        File.WriteAllText(Path.Combine(_directory, $"{FileName}.en.srt"), "");
        _probeOutput = Streams("subrip");

        var result = await _runner.Run(_directory, FileName, CancellationToken.None);

        Assert.Equal(ExtractionOutcome.NothingNew, result.Outcome);
    }
}
