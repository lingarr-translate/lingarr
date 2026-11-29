using Lingarr.Server.Models.Extraction;

namespace Lingarr.Server.Interfaces.Services.Subtitle;

/// <summary>
/// Runs a manual extraction for one video and works out what happened.
/// </summary>
public interface ISubtitleExtractionRunner
{
    /// <summary>
    /// Extracts the embedded text subtitles of a video and reports the outcome.
    /// </summary>
    /// <param name="directory">The folder of the video.</param>
    /// <param name="fileName">The video file name without extension.</param>
    /// <param name="cancellationToken">Stops ffprobe or ffmpeg when cancelled.</param>
    Task<ExtractionRunResult> Run(string directory, string fileName, CancellationToken cancellationToken);
}
