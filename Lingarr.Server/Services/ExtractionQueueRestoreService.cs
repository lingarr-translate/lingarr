using Hangfire;
using Hangfire.States;
using Lingarr.Core.Data;
using Lingarr.Core.Enum;
using Lingarr.Server.Interfaces.Services.Subtitle;
using Lingarr.Server.Jobs;
using Lingarr.Server.Services.Subtitle;
using Microsoft.EntityFrameworkCore;

namespace Lingarr.Server.Services;

/// <summary>
/// After a restart, puts the extraction jobs that are still waiting in Hangfire back into the
/// extraction queue, so the interface shows them again.
/// </summary>
public class ExtractionQueueRestoreService : IHostedService
{
    private readonly JobStorage _jobStorage;
    private readonly IExtractionQueueService _queue;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ExtractionQueueRestoreService> _logger;

    public ExtractionQueueRestoreService(
        JobStorage jobStorage,
        IExtractionQueueService queue,
        IServiceScopeFactory scopeFactory,
        ILogger<ExtractionQueueRestoreService> logger)
    {
        _jobStorage = jobStorage;
        _queue = queue;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            var monitor = _jobStorage.GetMonitoringApi();
            // The SQLite storage lists queue rows of deleted jobs as enqueued too, so check the state.
            var waiting = monitor.EnqueuedJobs(ExtractionJob.QueueName, 0, 1000)
                .Where(pair => pair.Value.State == EnqueuedState.StateName)
                .Select(pair => (JobId: pair.Key, pair.Value.Job, Interrupted: false));
            // A job still processing at startup was cut off by a crash. Its old job is removed by the
            // startup cleanup in ScheduleService, so it gets a new one.
            var interrupted = monitor.ProcessingJobs(0, 1000)
                .Select(pair => (JobId: pair.Key, pair.Value.Job, Interrupted: true));
            var jobs = waiting.Concat(interrupted)
                .Where(job => job.Job?.Type == typeof(ExtractionJob) && job.Job.Args.Count >= 2)
                .Select(job => (job.JobId, MediaType: (MediaType)job.Job.Args[0], MediaId: Convert.ToInt32(job.Job.Args[1]), job.Interrupted))
                .ToList();
            if (jobs.Count == 0)
            {
                return;
            }

            using var scope = _scopeFactory.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<LingarrDbContext>();
            var movieIds = jobs.Where(job => job.MediaType == MediaType.Movie).Select(job => job.MediaId).ToList();
            var episodeIds = jobs.Where(job => job.MediaType == MediaType.Episode).Select(job => job.MediaId).ToList();
            var movieTitles = await dbContext.Movies
                .Where(movie => movieIds.Contains(movie.Id))
                .ToDictionaryAsync(movie => movie.Id, movie => movie.Title, cancellationToken);
            var episodeTitles = await dbContext.Episodes
                .Include(episode => episode.Season).ThenInclude(season => season.Show)
                .Where(episode => episodeIds.Contains(episode.Id))
                .ToDictionaryAsync(episode => episode.Id, EpisodeTitle.Format, cancellationToken);

            foreach (var job in jobs)
            {
                var titles = job.MediaType == MediaType.Movie ? movieTitles : episodeTitles;
                var title = titles.GetValueOrDefault(job.MediaId) ?? $"{job.MediaType} {job.MediaId}";
                try
                {
                    if (job.Interrupted)
                    {
                        await _queue.Enqueue(job.MediaType, [(job.MediaId, title)]);
                    }
                    else
                    {
                        _queue.Restore(job.MediaType, job.MediaId, title, job.JobId);
                    }
                }
                catch (Exception exception)
                {
                    _logger.LogWarning(exception, "Could not restore the subtitle extraction for {Title}", title);
                }
            }

            _logger.LogInformation("Restored |Orange|{Count}|/Orange| queued subtitle extractions", jobs.Count);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Could not restore the subtitle extraction queue");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
