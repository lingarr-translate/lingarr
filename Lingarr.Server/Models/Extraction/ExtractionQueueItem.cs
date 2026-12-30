using Lingarr.Core.Enum;

namespace Lingarr.Server.Models.Extraction;

public enum ExtractionState
{
    Queued,
    Running,
    Finished
}

public enum ExtractionOutcome
{
    Extracted,
    NothingNew,
    OnlyImageSubtitles,
    NoEmbeddedSubtitles,
    NoVideoFile,
    Cancelled,
    Failed
}

/// <summary>
/// A movie or episode in the manual extraction queue, as shown in the interface.
/// </summary>
public record ExtractionQueueItem
{
    public required MediaType MediaType { get; init; }
    public required int MediaId { get; init; }
    public required string Title { get; init; }
    public ExtractionState State { get; init; } = ExtractionState.Queued;
    public ExtractionOutcome? Outcome { get; init; }
    public int ExtractedCount { get; init; }
    public string? Error { get; init; }
    public bool CancelRequested { get; init; }
    public string? JobId { get; init; }
    public required DateTimeOffset QueuedAt { get; init; }
    public DateTimeOffset? StartedAt { get; init; }
    public DateTimeOffset? FinishedAt { get; init; }

    /// <summary>
    /// Goes up with every change, so the interface can keep the newest copy when a live update
    /// and a fetched list arrive out of order.
    /// </summary>
    public long Version { get; init; }

    public bool IsActive => State != ExtractionState.Finished;
}

public record ExtractionRunResult(ExtractionOutcome Outcome, int ExtractedCount = 0);

public record ExtractionEnqueueResult(int Queued, int AlreadyQueued);

/// <summary>
/// The queue at one moment. Items missing from it that are at or below <see cref="Version"/> are gone.
/// </summary>
public record ExtractionQueueSnapshot(long Version, IReadOnlyList<ExtractionQueueItem> Items);
