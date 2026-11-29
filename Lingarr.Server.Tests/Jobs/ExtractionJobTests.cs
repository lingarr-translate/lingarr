using System;
using System.Threading;
using System.Threading.Tasks;
using Lingarr.Core.Data;
using Lingarr.Core.Entities;
using Lingarr.Core.Enum;
using Lingarr.Server.Interfaces.Services.Subtitle;
using Lingarr.Server.Jobs;
using Lingarr.Server.Models.Extraction;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Lingarr.Server.Tests.Jobs;

public class ExtractionJobTests
{
    private readonly Mock<ISubtitleExtractionRunner> _runner = new();
    private readonly Mock<IExtractionQueueService> _queue = new();

    private async Task<ExtractionJob> CreateJob(string? path = "/movies/a", string? fileName = "a")
    {
        var context = new LingarrDbContext(new DbContextOptionsBuilder<LingarrDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);
        context.Movies.Add(new Movie
        {
            Id = 1, RadarrId = 1, Title = "A", Path = path, FileName = fileName, DateAdded = DateTimeOffset.UtcNow
        });
        await context.SaveChangesAsync();
        _queue.Setup(queue => queue.MarkRunning(MediaType.Movie, 1, "A", It.IsAny<string?>())).ReturnsAsync(true);
        return new ExtractionJob(context, _runner.Object, _queue.Object, NullLogger<ExtractionJob>.Instance);
    }

    [Fact]
    public async Task Execute_RecordsTheRunnerResult()
    {
        var job = await CreateJob();
        var expected = new ExtractionRunResult(ExtractionOutcome.Extracted, 1);
        _runner.Setup(runner => runner.Run("/movies/a", "a", It.IsAny<CancellationToken>())).ReturnsAsync(expected);

        await job.Execute(MediaType.Movie, 1, CancellationToken.None);

        _queue.Verify(queue => queue.MarkFinished(MediaType.Movie, 1, expected, null));
    }

    [Fact]
    public async Task Execute_WhenCancelledBeforeStarting_DoesNotRun()
    {
        var job = await CreateJob();
        _queue.Setup(queue => queue.MarkRunning(MediaType.Movie, 1, "A", It.IsAny<string?>())).ReturnsAsync(false);

        await job.Execute(MediaType.Movie, 1, CancellationToken.None);

        _runner.Verify(
            runner => runner.Run(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _queue.Verify(
            queue => queue.MarkFinished(It.IsAny<MediaType>(), It.IsAny<int>(), It.IsAny<ExtractionRunResult>(), It.IsAny<string?>()),
            Times.Never);
    }

    private void RunnerCancelsWith(CancellationTokenSource cancellation)
    {
        _runner
            .Setup(runner => runner.Run("/movies/a", "a", It.IsAny<CancellationToken>()))
            .Returns<string, string, CancellationToken>((_, _, token) =>
            {
                cancellation.Cancel();
                token.ThrowIfCancellationRequested();
                return Task.FromResult(new ExtractionRunResult(ExtractionOutcome.Extracted, 1));
            });
    }

    [Fact]
    public async Task Execute_WhenTheUserCancels_FinishesAsCancelled()
    {
        var job = await CreateJob();
        using var cancellation = new CancellationTokenSource();
        RunnerCancelsWith(cancellation);
        _queue.Setup(queue => queue.IsCancelRequested(MediaType.Movie, 1)).Returns(true);

        await job.Execute(MediaType.Movie, 1, cancellation.Token);

        _queue.Verify(queue => queue.MarkFinished(
            MediaType.Movie, 1, new ExtractionRunResult(ExtractionOutcome.Cancelled, 0), null));
        _queue.Verify(queue => queue.Requeue(It.IsAny<MediaType>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string?>()), Times.Never);
    }

    [Fact]
    public async Task Execute_WhenStoppedWithoutACancelRequest_QueuesItAgain()
    {
        var job = await CreateJob();
        using var cancellation = new CancellationTokenSource();
        RunnerCancelsWith(cancellation);

        await job.Execute(MediaType.Movie, 1, cancellation.Token);

        _queue.Verify(queue => queue.Requeue(MediaType.Movie, 1, "A", It.IsAny<string?>()));
        _queue.Verify(
            queue => queue.MarkFinished(It.IsAny<MediaType>(), It.IsAny<int>(), It.IsAny<ExtractionRunResult>(), It.IsAny<string?>()),
            Times.Never);
    }

    [Fact]
    public async Task Execute_WhenTheRunnerFails_FinishesAsFailedWithTheMessage()
    {
        var job = await CreateJob();
        _runner
            .Setup(runner => runner.Run("/movies/a", "a", It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("ffprobe failed"));

        await job.Execute(MediaType.Movie, 1, CancellationToken.None);

        _queue.Verify(queue => queue.MarkFinished(
            MediaType.Movie, 1, new ExtractionRunResult(ExtractionOutcome.Failed, 0), "ffprobe failed"));
    }

    [Fact]
    public async Task Execute_ForAnEpisode_UsesTheShowAndEpisodeInTheTitle()
    {
        var context = new LingarrDbContext(new DbContextOptionsBuilder<LingarrDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);
        var show = new Show { Id = 1, SonarrId = 1, Title = "Show", Path = "/tv", DateAdded = DateTimeOffset.UtcNow };
        var season = new Season { Id = 1, SeasonNumber = 2, Path = "/tv/s2", Show = show };
        context.Episodes.Add(new Episode
        {
            Id = 5, SonarrId = 5, EpisodeNumber = 3, Title = "Third", Path = "/tv/s2", FileName = "e3", Season = season
        });
        await context.SaveChangesAsync();
        var job = new ExtractionJob(context, _runner.Object, _queue.Object, NullLogger<ExtractionJob>.Instance);

        await job.Execute(MediaType.Episode, 5, CancellationToken.None);

        _queue.Verify(queue => queue.MarkRunning(MediaType.Episode, 5, "Show S02E03 Third", It.IsAny<string?>()));
    }

    [Fact]
    public async Task Execute_WithoutAFile_FinishesAsNoVideoFile()
    {
        var job = await CreateJob(path: null, fileName: null);

        await job.Execute(MediaType.Movie, 1, CancellationToken.None);

        _queue.Verify(queue => queue.MarkFinished(
            MediaType.Movie, 1, new ExtractionRunResult(ExtractionOutcome.NoVideoFile, 0), null));
    }
}
