using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Lingarr.Core.Data;
using Lingarr.Core.Entities;
using Lingarr.Core.Enum;
using Lingarr.Server.Controllers;
using Lingarr.Server.Interfaces.Services;
using Lingarr.Server.Interfaces.Services.Subtitle;
using Lingarr.Server.Models.Api;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;

namespace Lingarr.Server.Tests.Controllers;

public class SubtitleControllerExtractTests
{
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

    private static (SubtitleController Controller, Mock<ISubtitleExtractionService> Extraction) CreateController(
        LingarrDbContext context,
        bool ffmpegInstalled = true)
    {
        var extraction = new Mock<ISubtitleExtractionService>();
        extraction.Setup(service => service.IsAvailable()).Returns(ffmpegInstalled);
        var controller = new SubtitleController(Mock.Of<ISubtitleService>(), context, extraction.Object);
        return (controller, extraction);
    }

    [Fact]
    public async Task ExtractSubtitles_ForMovies_ExtractsEachRequestedMovieWithAFile()
    {
        await using var context = BuildContext();
        context.Movies.AddRange(
            CreateMovie(1, "/movies/a", "a"),
            CreateMovie(2, "/movies/b", "b"),
            CreateMovie(3, null, null),
            CreateMovie(4, "/movies/d", "d"));
        await context.SaveChangesAsync();
        var (controller, extraction) = CreateController(context);
        extraction
            .Setup(service => service.ExtractSubtitles("/movies/a", "a", It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        extraction
            .Setup(service => service.ExtractSubtitles("/movies/b", "b", It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var result = await controller.ExtractSubtitles(
            new ExtractSubtitlesRequest { MediaIds = [1, 2, 3], MediaType = MediaType.Movie },
            CancellationToken.None);

        var response = Assert.IsType<ExtractSubtitlesResponse>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal(2, response.Processed);
        Assert.Equal(1, response.Extracted);
        extraction.Verify(
            service => service.ExtractSubtitles("/movies/d", "d", It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task ExtractSubtitles_ForEpisodes_UsesTheEpisodeFile()
    {
        await using var context = BuildContext();
        var show = new Show
        {
            Id = 1, SonarrId = 1, Title = "Show", Path = "/tv/show", DateAdded = DateTimeOffset.UtcNow
        };
        var season = new Season { Id = 1, SeasonNumber = 1, Path = "/tv/show/s1", Show = show };
        context.Episodes.Add(new Episode
        {
            Id = 7, SonarrId = 7, EpisodeNumber = 1, Title = "Pilot",
            Path = "/tv/show/s1", FileName = "pilot", Season = season
        });
        await context.SaveChangesAsync();
        var (controller, extraction) = CreateController(context);
        extraction
            .Setup(service => service.ExtractSubtitles("/tv/show/s1", "pilot", It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var result = await controller.ExtractSubtitles(
            new ExtractSubtitlesRequest { MediaIds = [7], MediaType = MediaType.Episode },
            CancellationToken.None);

        var response = Assert.IsType<ExtractSubtitlesResponse>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal(1, response.Extracted);
    }

    [Fact]
    public async Task ExtractSubtitles_WithoutFfmpeg_ReturnsConflict()
    {
        await using var context = BuildContext();
        var (controller, extraction) = CreateController(context, ffmpegInstalled: false);

        var result = await controller.ExtractSubtitles(
            new ExtractSubtitlesRequest { MediaIds = [1], MediaType = MediaType.Movie },
            CancellationToken.None);

        Assert.IsType<ConflictObjectResult>(result.Result);
        extraction.Verify(
            service => service.ExtractSubtitles(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task ExtractSubtitles_ForSeason_ReturnsBadRequest()
    {
        await using var context = BuildContext();
        var (controller, _) = CreateController(context);

        var result = await controller.ExtractSubtitles(
            new ExtractSubtitlesRequest { MediaIds = [1], MediaType = MediaType.Season },
            CancellationToken.None);

        Assert.IsType<BadRequestObjectResult>(result.Result);
    }
}
