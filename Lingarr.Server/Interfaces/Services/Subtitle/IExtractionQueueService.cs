using Lingarr.Core.Enum;
using Lingarr.Server.Models.Extraction;

namespace Lingarr.Server.Interfaces.Services.Subtitle;

/// <summary>
/// Tracks manual subtitle extractions and queues them as background jobs that run one at a time.
/// </summary>
public interface IExtractionQueueService
{
    /// <summary>
    /// Queues an extraction job for each media item that is not already queued or running.
    /// </summary>
    /// <param name="mediaType">Movie or Episode.</param>
    /// <param name="media">The media ids with the titles to show in the queue.</param>
    Task<ExtractionEnqueueResult> Enqueue(MediaType mediaType, IReadOnlyList<(int Id, string Title)> media);

    /// <summary>
    /// Queues a new job for an item whose job stopped without finishing, such as during a restart.
    /// </summary>
    /// <param name="jobId">The interrupted job; nothing happens when the item now belongs to another job.</param>
    /// <returns>False when the item was cancelled, finished or taken over, and was not queued again.</returns>
    Task<bool> Requeue(MediaType mediaType, int mediaId, string title, string? jobId);

    /// <summary>
    /// Returns the queued and running items, and the ones that finished in the last hour. Items whose
    /// job ended without reporting back are marked as failed first.
    /// </summary>
    ExtractionQueueSnapshot GetSnapshot();

    /// <summary>
    /// Cancels a queued or running extraction.
    /// </summary>
    /// <returns>False when the item is not queued or running.</returns>
    Task<bool> Cancel(MediaType mediaType, int mediaId);

    /// <summary>
    /// Whether someone cancelled this item, or asked to cancel it while running.
    /// </summary>
    bool IsCancelRequested(MediaType mediaType, int mediaId);

    /// <summary>
    /// Marks an item as running, adding it when it is not tracked yet.
    /// </summary>
    /// <param name="jobId">The Hangfire job id, so a job queued earlier for the same item does not run.</param>
    /// <returns>False when the item was cancelled, or belongs to another job, and this job should not run.</returns>
    Task<bool> MarkRunning(MediaType mediaType, int mediaId, string title, string? jobId);

    /// <summary>
    /// Records the result of an extraction.
    /// </summary>
    Task MarkFinished(MediaType mediaType, int mediaId, ExtractionRunResult result, string? error = null);

    /// <summary>
    /// Adds a job that was still waiting in Hangfire when Lingarr started.
    /// </summary>
    void Restore(MediaType mediaType, int mediaId, string title, string jobId);
}
