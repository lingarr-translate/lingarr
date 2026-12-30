using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Hangfire;
using Hangfire.Common;
using Hangfire.States;
using Hangfire.Storage;
using Lingarr.Core.Enum;
using Lingarr.Server.Hubs;
using Lingarr.Server.Jobs;
using Lingarr.Server.Models.Extraction;
using Lingarr.Server.Services.Subtitle;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Lingarr.Server.Tests.Services.Subtitle;

public class ExtractionQueueServiceTests
{
    private sealed class ManualTime : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private readonly Mock<IBackgroundJobClient> _jobClient = new();
    private readonly Dictionary<string, string?> _jobStates = new();
    private readonly List<ExtractionQueueItem> _broadcasts = [];
    private readonly List<Job> _createdJobs = [];
    private readonly ManualTime _time = new();
    private readonly ExtractionQueueService _queue;

    public ExtractionQueueServiceTests()
    {
        _jobClient
            .Setup(client => client.Create(It.IsAny<Job>(), It.IsAny<IState>()))
            .Callback<Job, IState>((job, _) => _createdJobs.Add(job))
            .Returns(() => $"job-{_createdJobs.Count}");
        _jobClient
            .Setup(client => client.ChangeState(It.IsAny<string>(), It.IsAny<IState>(), It.IsAny<string>()))
            .Returns(true);

        var connection = new Mock<IStorageConnection>();
        connection
            .Setup(storage => storage.GetStateData(It.IsAny<string>()))
            .Returns((string jobId) => _jobStates.TryGetValue(jobId, out var state)
                ? state == null ? null : new StateData { Name = state }
                : new StateData { Name = EnqueuedState.StateName });
        var jobStorage = new Mock<JobStorage>();
        jobStorage.Setup(storage => storage.GetConnection()).Returns(connection.Object);

        var clientProxy = new Mock<IClientProxy>();
        clientProxy
            .Setup(proxy => proxy.SendCoreAsync(
                ExtractionQueueService.HubEvent, It.IsAny<object?[]>(), It.IsAny<CancellationToken>()))
            .Callback<string, object?[], CancellationToken>((_, args, _) => _broadcasts.Add((ExtractionQueueItem)args[0]!))
            .Returns(Task.CompletedTask);
        var hubClients = new Mock<IHubClients>();
        hubClients.Setup(clients => clients.Group(ExtractionQueueService.HubGroup)).Returns(clientProxy.Object);
        var hubContext = new Mock<IHubContext<JobProgressHub>>();
        hubContext.Setup(context => context.Clients).Returns(hubClients.Object);

        _queue = new ExtractionQueueService(
            _jobClient.Object, jobStorage.Object, hubContext.Object, NullLogger<ExtractionQueueService>.Instance, _time);
    }

    private IReadOnlyList<ExtractionQueueItem> Items => _queue.GetSnapshot().Items;

    [Fact]
    public async Task Enqueue_QueuesOneJobPerItemOnTheExtractionQueue()
    {
        var result = await _queue.Enqueue(MediaType.Movie, [(1, "A"), (2, "B")]);

        Assert.Equal(new ExtractionEnqueueResult(2, 0), result);
        Assert.Equal(2, _createdJobs.Count);
        Assert.All(_createdJobs, job => Assert.Equal(typeof(ExtractionJob), job.Type));
        Assert.Equal(1, _createdJobs[0].Args[1]);
        Assert.Equal(["A", "B"], Items.Select(item => item.Title));
        Assert.All(Items, item => Assert.Equal(ExtractionState.Queued, item.State));
        Assert.Equal("job-1", Items[0].JobId);
    }

    [Fact]
    public async Task Enqueue_SkipsItemsThatAreQueuedOrRunning()
    {
        await _queue.Enqueue(MediaType.Movie, [(1, "A"), (2, "B")]);
        await _queue.MarkRunning(MediaType.Movie, 2, "B", "job-2");

        var result = await _queue.Enqueue(MediaType.Movie, [(1, "A"), (2, "B"), (3, "C")]);

        Assert.Equal(new ExtractionEnqueueResult(1, 2), result);
        Assert.Equal(3, _createdJobs.Count);
    }

    [Fact]
    public async Task Enqueue_QueuesAFinishedItemAgain()
    {
        await _queue.Enqueue(MediaType.Episode, [(5, "E")]);
        await _queue.MarkRunning(MediaType.Episode, 5, "E", "job-1");
        await _queue.MarkFinished(MediaType.Episode, 5, new ExtractionRunResult(ExtractionOutcome.Extracted, 2));

        var result = await _queue.Enqueue(MediaType.Episode, [(5, "E")]);

        Assert.Equal(new ExtractionEnqueueResult(1, 0), result);
        Assert.Equal(ExtractionState.Queued, Assert.Single(Items).State);
    }

    [Fact]
    public async Task Enqueue_WhenHangfireFails_MarksTheItemFailedAndRethrows()
    {
        _jobClient
            .Setup(client => client.Create(It.IsAny<Job>(), It.IsAny<IState>()))
            .Throws(new InvalidOperationException("database is locked"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => _queue.Enqueue(MediaType.Movie, [(1, "A")]));

        var item = Assert.Single(Items);
        Assert.Equal(ExtractionOutcome.Failed, item.Outcome);
    }

    [Fact]
    public async Task MarkRunning_ForAnOlderJobOfTheSameItem_RefusesIt()
    {
        await _queue.Enqueue(MediaType.Movie, [(1, "A")]);

        Assert.False(await _queue.MarkRunning(MediaType.Movie, 1, "A", "job-old"));
        Assert.True(await _queue.MarkRunning(MediaType.Movie, 1, "A", "job-1"));
    }

    [Fact]
    public async Task MarkRunning_UntrackedItem_AddsIt()
    {
        Assert.True(await _queue.MarkRunning(MediaType.Movie, 4, "Restored", "job-9"));
        Assert.Equal("Restored", Assert.Single(Items).Title);
    }

    [Fact]
    public async Task Cancel_QueuedItem_DeletesTheJobAndFinishesAsCancelled()
    {
        await _queue.Enqueue(MediaType.Movie, [(1, "A")]);

        Assert.True(await _queue.Cancel(MediaType.Movie, 1));

        var item = Assert.Single(Items);
        Assert.Equal(ExtractionState.Finished, item.State);
        Assert.Equal(ExtractionOutcome.Cancelled, item.Outcome);
        _jobClient.Verify(client => client.ChangeState("job-1", It.IsAny<DeletedState>(), It.IsAny<string>()));
        Assert.False(await _queue.MarkRunning(MediaType.Movie, 1, "A", "job-1"));
    }

    [Fact]
    public async Task Cancel_RunningItem_DeletesTheJobAndWaitsForItToStop()
    {
        await _queue.Enqueue(MediaType.Movie, [(1, "A")]);
        await _queue.MarkRunning(MediaType.Movie, 1, "A", "job-1");

        Assert.True(await _queue.Cancel(MediaType.Movie, 1));

        var item = Assert.Single(Items);
        Assert.Equal(ExtractionState.Running, item.State);
        Assert.True(_queue.IsCancelRequested(MediaType.Movie, 1));
        _jobClient.Verify(client => client.ChangeState("job-1", It.IsAny<DeletedState>(), It.IsAny<string>()));
    }

    [Fact]
    public async Task Cancel_UnknownOrFinishedItem_ReturnsFalse()
    {
        Assert.False(await _queue.Cancel(MediaType.Movie, 9));
        await _queue.Enqueue(MediaType.Movie, [(1, "A")]);
        await _queue.MarkFinished(MediaType.Movie, 1, new ExtractionRunResult(ExtractionOutcome.NothingNew));
        Assert.False(await _queue.Cancel(MediaType.Movie, 1));
    }

    [Fact]
    public async Task Requeue_GivesTheItemANewJob()
    {
        await _queue.Enqueue(MediaType.Movie, [(1, "A")]);
        await _queue.MarkRunning(MediaType.Movie, 1, "A", "job-1");

        Assert.True(await _queue.Requeue(MediaType.Movie, 1, "A", "job-1"));

        var item = Assert.Single(Items);
        Assert.Equal(ExtractionState.Queued, item.State);
        Assert.Equal("job-2", item.JobId);
    }

    [Fact]
    public async Task Requeue_DoesNotBringBackACancelledItem()
    {
        await _queue.Enqueue(MediaType.Movie, [(1, "A")]);
        await _queue.Cancel(MediaType.Movie, 1);

        Assert.True(_queue.IsCancelRequested(MediaType.Movie, 1));
        Assert.False(await _queue.Requeue(MediaType.Movie, 1, "A", "job-1"));
        Assert.Equal(ExtractionOutcome.Cancelled, Assert.Single(Items).Outcome);
        Assert.Single(_createdJobs);
    }

    [Fact]
    public async Task Requeue_FromAJobThatNoLongerOwnsTheItem_DoesNothing()
    {
        await _queue.Enqueue(MediaType.Movie, [(1, "A")]);

        Assert.False(await _queue.Requeue(MediaType.Movie, 1, "A", "job-old"));
        Assert.Equal("job-1", Assert.Single(Items).JobId);
    }

    [Fact]
    public async Task Versions_StartFromTheClock_SoTheyKeepGoingUpAcrossRestarts()
    {
        await _queue.Enqueue(MediaType.Movie, [(1, "A")]);
        Assert.True(Assert.Single(Items).Version > _time.Now.ToUnixTimeMilliseconds());
    }

    [Fact]
    public async Task StateChanges_AreBroadcastWithIncreasingVersions()
    {
        await _queue.Enqueue(MediaType.Movie, [(1, "A")]);
        await _queue.MarkRunning(MediaType.Movie, 1, "A", "job-1");
        await _queue.MarkFinished(MediaType.Movie, 1, new ExtractionRunResult(ExtractionOutcome.OnlyImageSubtitles));

        Assert.Equal(
            [ExtractionState.Queued, ExtractionState.Running, ExtractionState.Finished],
            _broadcasts.Select(item => item.State));
        Assert.Equal(ExtractionOutcome.OnlyImageSubtitles, _broadcasts[^1].Outcome);
        Assert.Equal(_broadcasts.Select(item => item.Version).OrderBy(version => version), _broadcasts.Select(item => item.Version));
        Assert.Equal(_broadcasts[^1].Version, _queue.GetSnapshot().Version);
    }

    [Fact]
    public async Task GetSnapshot_MarksItemsWhoseJobIsGoneAsFailed()
    {
        await _queue.Enqueue(MediaType.Movie, [(1, "A"), (2, "B")]);
        _jobStates["job-1"] = DeletedState.StateName;

        Assert.All(Items, item => Assert.True(item.IsActive));
        _time.Now += TimeSpan.FromMinutes(2);
        var items = Items;

        Assert.Equal(ExtractionOutcome.Failed, items[0].Outcome);
        Assert.Equal(ExtractionState.Queued, items[1].State);
    }

    [Fact]
    public async Task GetSnapshot_DropsItemsFinishedMoreThanAnHourAgo()
    {
        await _queue.Enqueue(MediaType.Movie, [(1, "A")]);
        await _queue.MarkFinished(MediaType.Movie, 1, new ExtractionRunResult(ExtractionOutcome.NothingNew));

        _time.Now += TimeSpan.FromMinutes(61);

        Assert.Empty(Items);
    }

    [Fact]
    public void Restore_AddsAQueuedItemWithItsExistingJob()
    {
        _queue.Restore(MediaType.Episode, 3, "Show S01E01 Pilot", "job-77");

        var item = Assert.Single(Items);
        Assert.Equal(("job-77", ExtractionState.Queued), (item.JobId, item.State));
        Assert.Empty(_createdJobs);
    }
}
