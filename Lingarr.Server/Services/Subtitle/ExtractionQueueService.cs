using Hangfire;
using Hangfire.States;
using Lingarr.Core.Enum;
using Lingarr.Server.Hubs;
using Lingarr.Server.Interfaces.Services.Subtitle;
using Lingarr.Server.Jobs;
using Lingarr.Server.Models.Extraction;
using Microsoft.AspNetCore.SignalR;

namespace Lingarr.Server.Services.Subtitle;

/// <inheritdoc />
public class ExtractionQueueService : IExtractionQueueService
{
    public const string HubGroup = "Extraction";
    public const string HubEvent = "ExtractionUpdated";
    private static readonly TimeSpan FinishedRetention = TimeSpan.FromHours(1);
    // A job is only checked against Hangfire once it had time to be picked up and report back.
    private static readonly TimeSpan ReconcileGrace = TimeSpan.FromMinutes(1);

    private readonly Dictionary<string, ExtractionQueueItem> _items = new();
    private readonly object _lock = new();
    private readonly IBackgroundJobClient _backgroundJobClient;
    private readonly JobStorage _jobStorage;
    private readonly IHubContext<JobProgressHub> _hubContext;
    private readonly ILogger<ExtractionQueueService> _logger;
    private readonly TimeProvider _time;
    private long _version;

    public ExtractionQueueService(
        IBackgroundJobClient backgroundJobClient,
        JobStorage jobStorage,
        IHubContext<JobProgressHub> hubContext,
        ILogger<ExtractionQueueService> logger,
        TimeProvider time)
    {
        _backgroundJobClient = backgroundJobClient;
        _jobStorage = jobStorage;
        _hubContext = hubContext;
        _logger = logger;
        _time = time;
        // Versions start from the clock so they keep going up across restarts; a browser that was
        // open during a restart still holds versions from before it.
        _version = time.GetUtcNow().ToUnixTimeMilliseconds() * 1000;
    }

    /// <inheritdoc />
    public async Task<ExtractionEnqueueResult> Enqueue(MediaType mediaType, IReadOnlyList<(int Id, string Title)> media)
    {
        var queued = 0;
        var alreadyQueued = 0;
        foreach (var (id, title) in media)
        {
            if (await Add(mediaType, id, title, skipWhenActive: true))
            {
                queued++;
            }
            else
            {
                alreadyQueued++;
            }
        }

        return new ExtractionEnqueueResult(queued, alreadyQueued);
    }

    /// <inheritdoc />
    public async Task<bool> Requeue(MediaType mediaType, int mediaId, string title, string? jobId)
    {
        lock (_lock)
        {
            // A cancelled, finished or replaced item is not brought back by a job that lost it.
            if (!_items.TryGetValue(Key(mediaType, mediaId), out var item) || !item.IsActive
                || item.CancelRequested || (jobId != null && item.JobId != null && item.JobId != jobId))
            {
                return false;
            }
        }

        await Add(mediaType, mediaId, title, skipWhenActive: false);
        return true;
    }

    /// <inheritdoc />
    public ExtractionQueueSnapshot GetSnapshot()
    {
        List<ExtractionQueueItem> candidates;
        lock (_lock)
        {
            var now = _time.GetUtcNow();
            foreach (var key in _items.Where(pair => pair.Value.FinishedAt < now - FinishedRetention)
                         .Select(pair => pair.Key).ToList())
            {
                _items.Remove(key);
            }

            candidates = _items.Values.Where(item => MayBeAbandoned(item, now)).ToList();
        }

        // Job states are read outside the lock, so a slow database never blocks the worker.
        var abandoned = candidates.Where(IsJobGone).ToList();
        var failed = new List<ExtractionQueueItem>();
        ExtractionQueueSnapshot snapshot;
        lock (_lock)
        {
            foreach (var candidate in abandoned)
            {
                var key = Key(candidate.MediaType, candidate.MediaId);
                // Only when nothing changed since the check; the job may have reported meanwhile.
                if (_items.TryGetValue(key, out var current) && current.Version == candidate.Version)
                {
                    current = Change(current, value => value with
                    {
                        State = ExtractionState.Finished,
                        Outcome = ExtractionOutcome.Failed,
                        Error = "The job stopped without reporting a result, possibly because Lingarr restarted",
                        FinishedAt = _time.GetUtcNow()
                    });
                    _items[key] = current;
                    failed.Add(current);
                }
            }

            snapshot = new ExtractionQueueSnapshot(_version, _items.Values.OrderBy(item => item.QueuedAt).ToList());
        }

        foreach (var item in failed)
        {
            _ = Broadcast(item);
        }

        return snapshot;
    }

    /// <inheritdoc />
    public async Task<bool> Cancel(MediaType mediaType, int mediaId)
    {
        ExtractionQueueItem? item;
        lock (_lock)
        {
            var key = Key(mediaType, mediaId);
            if (!_items.TryGetValue(key, out item) || !item.IsActive)
            {
                return false;
            }

            // A queued job is gone once deleted. A running job notices the deletion through its
            // cancellation token within a few seconds, stops ffmpeg and finishes as cancelled.
            item = Change(item, current => current.State == ExtractionState.Queued
                ? current with
                {
                    State = ExtractionState.Finished,
                    Outcome = ExtractionOutcome.Cancelled,
                    FinishedAt = _time.GetUtcNow()
                }
                : current with { CancelRequested = true });
            _items[key] = item;
        }

        // Without a job id the job is still being created; Add deletes it when it sees the cancel.
        if (item.JobId != null)
        {
            _backgroundJobClient.Delete(item.JobId);
        }

        await Broadcast(item);
        return true;
    }

    /// <inheritdoc />
    public bool IsCancelRequested(MediaType mediaType, int mediaId)
    {
        lock (_lock)
        {
            return _items.TryGetValue(Key(mediaType, mediaId), out var item)
                   && (item.CancelRequested || item.Outcome == ExtractionOutcome.Cancelled);
        }
    }

    /// <inheritdoc />
    public async Task<bool> MarkRunning(MediaType mediaType, int mediaId, string title, string? jobId)
    {
        ExtractionQueueItem item;
        lock (_lock)
        {
            var key = Key(mediaType, mediaId);
            _items.TryGetValue(key, out var existing);
            if (existing != null && (existing.Outcome == ExtractionOutcome.Cancelled
                                     || (jobId != null && existing.JobId != null && existing.JobId != jobId)))
            {
                return false;
            }

            item = Change(
                existing ?? new ExtractionQueueItem
                {
                    MediaType = mediaType, MediaId = mediaId, Title = title, QueuedAt = _time.GetUtcNow()
                },
                current => current with
                {
                    State = ExtractionState.Running,
                    JobId = current.JobId ?? jobId,
                    StartedAt = _time.GetUtcNow(),
                    Outcome = null,
                    FinishedAt = null
                });
            _items[key] = item;
        }

        await Broadcast(item);
        return true;
    }

    /// <inheritdoc />
    public async Task MarkFinished(MediaType mediaType, int mediaId, ExtractionRunResult result, string? error = null)
    {
        ExtractionQueueItem? item;
        lock (_lock)
        {
            var key = Key(mediaType, mediaId);
            if (!_items.TryGetValue(key, out item))
            {
                return;
            }

            item = Change(item, current => current with
            {
                State = ExtractionState.Finished,
                Outcome = result.Outcome,
                ExtractedCount = result.ExtractedCount,
                Error = error,
                CancelRequested = false,
                FinishedAt = _time.GetUtcNow()
            });
            _items[key] = item;
        }

        await Broadcast(item);
    }

    /// <inheritdoc />
    public void Restore(MediaType mediaType, int mediaId, string title, string jobId)
    {
        lock (_lock)
        {
            var key = Key(mediaType, mediaId);
            if (!_items.ContainsKey(key))
            {
                _items[key] = Change(
                    new ExtractionQueueItem
                    {
                        MediaType = mediaType, MediaId = mediaId, Title = title, JobId = jobId, QueuedAt = _time.GetUtcNow()
                    },
                    current => current);
            }
        }
    }

    /// <summary>
    /// Stores a queued item, then creates its job. The item exists before the job, so a job that
    /// starts right away finds it.
    /// </summary>
    /// <returns>False when the item was already queued or running and skipWhenActive is set.</returns>
    private async Task<bool> Add(MediaType mediaType, int mediaId, string title, bool skipWhenActive)
    {
        var key = Key(mediaType, mediaId);
        ExtractionQueueItem item;
        lock (_lock)
        {
            if (skipWhenActive && _items.TryGetValue(key, out var existing) && existing.IsActive)
            {
                return false;
            }

            item = Change(
                new ExtractionQueueItem { MediaType = mediaType, MediaId = mediaId, Title = title, QueuedAt = _time.GetUtcNow() },
                current => current);
            _items[key] = item;
        }

        string jobId;
        try
        {
            jobId = _backgroundJobClient.Enqueue<ExtractionJob>(job =>
                job.Execute(mediaType, mediaId, CancellationToken.None));
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Could not queue the subtitle extraction for {Title}", title);
            await MarkFinished(mediaType, mediaId, new ExtractionRunResult(ExtractionOutcome.Failed),
                "The extraction could not be queued");
            throw;
        }

        var cancelledMeanwhile = false;
        lock (_lock)
        {
            if (_items.TryGetValue(key, out var current) && current.JobId == null)
            {
                cancelledMeanwhile = current.Outcome == ExtractionOutcome.Cancelled;
                item = Change(current, value => value with { JobId = jobId });
                _items[key] = item;
            }
        }

        if (cancelledMeanwhile)
        {
            _backgroundJobClient.Delete(jobId);
        }

        await Broadcast(item);
        return true;
    }

    private static bool MayBeAbandoned(ExtractionQueueItem item, DateTimeOffset now)
    {
        return item.IsActive && !item.CancelRequested && item.JobId != null
               && (item.StartedAt ?? item.QueuedAt) <= now - ReconcileGrace;
    }

    /// <summary>
    /// Whether the Hangfire job of an item that is still queued or running here is gone or done,
    /// which happens when Lingarr stops mid-job or someone deletes the job elsewhere.
    /// </summary>
    private bool IsJobGone(ExtractionQueueItem item)
    {
        try
        {
            using var connection = _jobStorage.GetConnection();
            var state = connection.GetStateData(item.JobId!)?.Name;
            return state == null
                   || state == DeletedState.StateName
                   || state == SucceededState.StateName
                   || state == FailedState.StateName;
        }
        catch (Exception exception)
        {
            _logger.LogDebug(exception, "Could not read the state of job {JobId}", item.JobId);
            return false;
        }
    }

    // Must be called inside the lock.
    private ExtractionQueueItem Change(ExtractionQueueItem item, Func<ExtractionQueueItem, ExtractionQueueItem> change)
    {
        return change(item) with { Version = ++_version };
    }

    private async Task Broadcast(ExtractionQueueItem item)
    {
        try
        {
            await _hubContext.Clients.Group(HubGroup).SendAsync(HubEvent, item);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Could not send the extraction update for {Title}", item.Title);
        }
    }

    private static string Key(MediaType mediaType, int mediaId) => $"{mediaType}:{mediaId}";
}
