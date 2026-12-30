using Hangfire;
using Lingarr.Core.Data;
using Lingarr.Core.Enum;
using Lingarr.Core.Interfaces;
using Lingarr.Server.Filters;
using Lingarr.Server.Interfaces.Services.Subtitle;
using Lingarr.Server.Models.Extraction;
using Lingarr.Server.Services.Subtitle;
using Microsoft.EntityFrameworkCore;

namespace Lingarr.Server.Jobs;

/// <summary>
/// Extracts the embedded text subtitles of one movie or episode, started by hand from the interface.
/// It runs on its own queue with a single worker, so extractions run one at a time and never hold up translations.
/// </summary>
public class ExtractionJob
{
    public const string QueueName = "extraction";

    private readonly LingarrDbContext _dbContext;
    private readonly ISubtitleExtractionRunner _runner;
    private readonly IExtractionQueueService _queue;
    private readonly ILogger<ExtractionJob> _logger;

    public ExtractionJob(
        LingarrDbContext dbContext,
        ISubtitleExtractionRunner runner,
        IExtractionQueueService queue,
        ILogger<ExtractionJob> logger)
    {
        _dbContext = dbContext;
        _runner = runner;
        _queue = queue;
        _logger = logger;
    }

    [AutomaticRetry(Attempts = 0, OnAttemptsExceeded = AttemptsExceededAction.Delete)]
    [Queue(QueueName)]
    public async Task Execute(MediaType mediaType, int mediaId, CancellationToken cancellationToken)
    {
        var title = $"{mediaType} {mediaId}";
        var jobId = JobContextFilter.GetCurrentJobId();
        try
        {
            var media = await LoadMedia(mediaType, mediaId, cancellationToken);
            if (media != null)
            {
                title = media.Value.Title;
            }

            if (!await _queue.MarkRunning(mediaType, mediaId, title, string.IsNullOrEmpty(jobId) ? null : jobId))
            {
                return;
            }

            if (media == null || string.IsNullOrEmpty(media.Value.Media.Path) || string.IsNullOrEmpty(media.Value.Media.FileName))
            {
                await _queue.MarkFinished(mediaType, mediaId, new ExtractionRunResult(ExtractionOutcome.NoVideoFile));
                return;
            }

            var result = await _runner.Run(media.Value.Media.Path, media.Value.Media.FileName, cancellationToken);
            await _queue.MarkFinished(mediaType, mediaId, result);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            if (_queue.IsCancelRequested(mediaType, mediaId))
            {
                await _queue.MarkFinished(mediaType, mediaId, new ExtractionRunResult(ExtractionOutcome.Cancelled));
                return;
            }

            // Nobody cancelled it: Lingarr is shutting down, or the startup cleanup removed the job.
            // Queue it again so the extraction is not lost.
            if (await _queue.Requeue(mediaType, mediaId, title, string.IsNullOrEmpty(jobId) ? null : jobId))
            {
                _logger.LogInformation(
                    "Subtitle extraction for |Green|{Title}|/Green| was interrupted, queued it again", title);
            }
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Subtitle extraction failed for |Red|{Title}|/Red|", title);
            await _queue.MarkFinished(
                mediaType, mediaId, new ExtractionRunResult(ExtractionOutcome.Failed), exception.Message);
        }
    }

    private async Task<(IMedia Media, string Title)?> LoadMedia(
        MediaType mediaType, int mediaId, CancellationToken cancellationToken)
    {
        switch (mediaType)
        {
            case MediaType.Movie:
                var movie = await _dbContext.Movies.FindAsync([mediaId], cancellationToken);
                return movie == null ? null : (movie, movie.Title);
            case MediaType.Episode:
                var episode = await _dbContext.Episodes
                    .Include(item => item.Season).ThenInclude(season => season.Show)
                    .FirstOrDefaultAsync(item => item.Id == mediaId, cancellationToken);
                return episode == null ? null : (episode, EpisodeTitle.Format(episode));
            default:
                return null;
        }
    }
}
