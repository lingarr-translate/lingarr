using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Lingarr.Core.Data;
using Lingarr.Core.Entities;
using Lingarr.Core.Enum;
using Lingarr.Server.Controllers;
using Lingarr.Server.Interfaces.Services;
using Lingarr.Server.Interfaces.Services.Subtitle;
using Lingarr.Server.Models.Api;
using Lingarr.Server.Models.Extraction;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;

namespace Lingarr.Server.Tests.Controllers;

public class SubtitleControllerExtractTests
{
    private readonly Mock<ISubtitleExtractionService> _extraction = new();
    private readonly Mock<IExtractionQueueService> _queue = new();
    private IReadOnlyList<(int Id, string Title)>? _enqueued;

    private static LingarrDbContext BuildContext()
    {
        var options = new DbContextOptionsBuilder<LingarrDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new LingarrDbContext(options);
    }

    private static Movie CreateMovie(int id, string? path, string? fileName) => new()
    {
        Id = id,
        RadarrId = id,
        Title = $"Movie {id}",
        FileName = fileName,
        Path = path,
        DateAdded = DateTimeOffset.UtcNow
    };

    private SubtitleController CreateController(LingarrDbContext context, bool ffmpegInstalled = true)
    {
        _extraction.Setup(service => service.IsAvailable()).Returns(ffmpegInstalled);
        _queue
            .Setup(queue => queue.Enqueue(It.IsAny<MediaType>(), It.IsAny<IReadOnlyList<(int Id, string Title)>>()))
            .Callback<MediaType, IReadOnlyList<(int Id, string Title)>>((_, media) => _enqueued = media)
            .ReturnsAsync((MediaType _, IReadOnlyList<(int Id, string Title)> media) =>
                new ExtractionEnqueueResult(media.Count, 0));
        return new SubtitleController(Mock.Of<ISubtitleService>(), context, _extraction.Object, _queue.Object);
    }

    [Fact]
    public async Task ExtractSubtitles_ForMovies_QueuesTheRequestedMoviesThatHaveAFile()
    {
        await using var context = BuildContext();
        context.Movies.AddRange(
            CreateMovie(1, "/movies/a", "a"),
            CreateMovie(2, "/movies/b", "b"),
            CreateMovie(3, null, null),
            CreateMovie(4, "/movies/d", "d"));
        await context.SaveChangesAsync();
        var controller = CreateController(context);

        var result = await controller.ExtractSubtitles(
            new ExtractSubtitlesRequest { MediaIds = [1, 2, 3], MediaType = MediaType.Movie },
            CancellationToken.None);

        var accepted = Assert.IsType<AcceptedResult>(result.Result);
        Assert.Equal(new ExtractionEnqueueResult(2, 0), accepted.Value);
        Assert.Equal([(1, "Movie 1"), (2, "Movie 2")], _enqueued!.OrderBy(item => item.Id));
    }

    [Fact]
    public async Task ExtractSubtitles_ForEpisodes_QueuesThemInOrderWithShowAndEpisodeInTheTitle()
    {
        await using var context = BuildContext();
        var show = new Show
        {
            Id = 1, SonarrId = 1, Title = "Show", Path = "/tv/show", DateAdded = DateTimeOffset.UtcNow
        };
        var season = new Season { Id = 1, SeasonNumber = 1, Path = "/tv/show/s1", Show = show };
        context.Episodes.AddRange(
            new Episode
            {
                Id = 8, SonarrId = 8, EpisodeNumber = 2, Title = "Second",
                Path = "/tv/show/s1", FileName = "second", Season = season
            },
            new Episode
            {
                Id = 7, SonarrId = 7, EpisodeNumber = 1, Title = "Pilot",
                Path = "/tv/show/s1", FileName = "pilot", Season = season
            });
        await context.SaveChangesAsync();
        var controller = CreateController(context);

        await controller.ExtractSubtitles(
            new ExtractSubtitlesRequest { MediaIds = [8, 7], MediaType = MediaType.Episode },
            CancellationToken.None);

        Assert.Equal([(7, "Show S01E01 Pilot"), (8, "Show S01E02 Second")], _enqueued);
    }

    [Fact]
    public async Task ExtractSubtitles_WithoutFfmpeg_ReturnsConflict()
    {
        await using var context = BuildContext();
        var controller = CreateController(context, ffmpegInstalled: false);

        var result = await controller.ExtractSubtitles(
            new ExtractSubtitlesRequest { MediaIds = [1], MediaType = MediaType.Movie },
            CancellationToken.None);

        Assert.IsType<ConflictObjectResult>(result.Result);
        Assert.Null(_enqueued);
    }

    [Fact]
    public async Task ExtractSubtitles_ForSeason_ReturnsBadRequest()
    {
        await using var context = BuildContext();
        var controller = CreateController(context);

        var result = await controller.ExtractSubtitles(
            new ExtractSubtitlesRequest { MediaIds = [1], MediaType = MediaType.Season },
            CancellationToken.None);

        Assert.IsType<BadRequestObjectResult>(result.Result);
    }

    [Fact]
    public async Task CancelExtraction_ReturnsNotFoundWhenNothingIsQueued()
    {
        await using var context = BuildContext();
        var controller = CreateController(context);
        _queue.Setup(queue => queue.Cancel(MediaType.Movie, 1)).ReturnsAsync(true);

        Assert.IsType<NoContentResult>(await controller.CancelExtraction(MediaType.Movie, 1));
        Assert.IsType<NotFoundResult>(await controller.CancelExtraction(MediaType.Movie, 2));
    }
}
