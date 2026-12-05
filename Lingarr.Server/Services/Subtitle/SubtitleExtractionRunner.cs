using System.Text.Json;
using Lingarr.Server.Interfaces.Services;
using Lingarr.Server.Interfaces.Services.Subtitle;
using Lingarr.Server.Models.Extraction;

namespace Lingarr.Server.Services.Subtitle;

/// <inheritdoc />
public class SubtitleExtractionRunner : ISubtitleExtractionRunner
{
    // Kept in step with SubtitleExtractionService, which stays as upstream wrote it.
    private static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mkv", ".mp4", ".m4v", ".mov", ".avi", ".webm"
    };

    private static readonly HashSet<string> TextCodecs = new(StringComparer.OrdinalIgnoreCase)
    {
        "subrip", "srt", "ass", "ssa", "mov_text", "tx3g", "webvtt", "text"
    };

    private static readonly HashSet<string> SubtitleExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".srt", ".ass"
    };

    private readonly ISubtitleExtractionService _subtitleExtractionService;
    private readonly IFfmpegService _ffmpegService;
    private readonly IProcessRunner _processRunner;

    public SubtitleExtractionRunner(
        ISubtitleExtractionService subtitleExtractionService,
        IFfmpegService ffmpegService,
        IProcessRunner processRunner)
    {
        _subtitleExtractionService = subtitleExtractionService;
        _ffmpegService = ffmpegService;
        _processRunner = processRunner;
    }

    /// <inheritdoc />
    public async Task<ExtractionRunResult> Run(string directory, string fileName, CancellationToken cancellationToken)
    {
        var mediaPath = FindMediaFile(directory, fileName);
        if (mediaPath == null)
        {
            return new ExtractionRunResult(ExtractionOutcome.NoVideoFile);
        }

        var codecs = await GetSubtitleCodecs(mediaPath, cancellationToken);
        if (codecs.Count == 0)
        {
            return new ExtractionRunResult(ExtractionOutcome.NoEmbeddedSubtitles);
        }

        if (!codecs.Any(TextCodecs.Contains))
        {
            return new ExtractionRunResult(ExtractionOutcome.OnlyImageSubtitles);
        }

        var before = CountSubtitleFiles(directory, fileName);
        await _subtitleExtractionService.ExtractSubtitles(directory, fileName, cancellationToken);
        var extracted = CountSubtitleFiles(directory, fileName) - before;

        return extracted > 0
            ? new ExtractionRunResult(ExtractionOutcome.Extracted, extracted)
            : new ExtractionRunResult(ExtractionOutcome.NothingNew);
    }

    private async Task<List<string>> GetSubtitleCodecs(string mediaPath, CancellationToken cancellationToken)
    {
        string[] arguments = ["-v", "error", "-select_streams", "s", "-show_entries", "stream=index,codec_name", "-of", "json", mediaPath];
        var result = await _processRunner.Run(_ffmpegService.FfprobePath, arguments, cancellationToken);
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException($"ffprobe failed for '{mediaPath}': {result.Error.Trim()}");
        }

        var output = JsonSerializer.Deserialize<ProbeOutput>(result.Output) ?? new ProbeOutput();
        return output.Streams.Select(stream => stream.CodecName ?? "unknown").ToList();
    }

    private static string? FindMediaFile(string directory, string fileName)
    {
        if (!Directory.Exists(directory))
        {
            return null;
        }

        return Directory.EnumerateFiles(directory)
            .Where(file => VideoExtensions.Contains(Path.GetExtension(file)))
            .FirstOrDefault(file => Path.GetFileNameWithoutExtension(file) == fileName);
    }

    private static int CountSubtitleFiles(string directory, string fileName)
    {
        return Directory.EnumerateFiles(directory)
            .Select(Path.GetFileName)
            .Count(name => name != null
                           && name.StartsWith(fileName + ".", StringComparison.Ordinal)
                           && SubtitleExtensions.Contains(Path.GetExtension(name)));
    }
}
