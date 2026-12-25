using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Lingarr.Core.Data;
using Lingarr.Server.Interfaces.Services.Integration;
using Lingarr.Server.Interfaces.Services.Sync;
using Lingarr.Server.Models.Integrations;
using Lingarr.Server.Services;
using Lingarr.Server.Services.Sync;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Lingarr.Server.Tests.Services.Sync;

public class ShowSyncServiceIncludeTests : IDisposable
{
    private const int SonarrShowId = 1;

    private readonly SqliteConnection _connection;
    private readonly LingarrDbContext _context;
    private readonly Mock<ISonarrService> _sonarrService = new();
    private readonly Dictionary<int, List<SonarrEpisode>> _episodesBySeason = new();
    private readonly ShowSyncService _service;

    public ShowSyncServiceIncludeTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<LingarrDbContext>()
            .UseSqlite(_connection)
            .Options;

        _context = new LingarrDbContext(options);
        _context.Database.EnsureCreated();

        _sonarrService
            .Setup(service => service.GetEpisodes(SonarrShowId, It.IsAny<int>()))
            .ReturnsAsync((int _, int seasonNumber) =>
                _episodesBySeason.TryGetValue(seasonNumber, out var episodes) ? episodes.ToList() : []);
        _sonarrService
            .Setup(service => service.GetEpisodePath(It.IsAny<int>()))
            .ReturnsAsync((int episodeId) => new SonarrEpisodePath
            {
                EpisodeFile = new SonarrEpisodeFile { Path = $"/tv/Show/Season 1/episode-{episodeId}.mkv" }
            });

        var pathConversionService = new PathConversionService(_context);
        _service = new ShowSyncService(
            _context,
            new ShowSync(_context, new Mock<IImageSync>().Object),
            new SeasonSync(_context, _sonarrService.Object, pathConversionService, NullLogger<SeasonSync>.Instance),
            new EpisodeSync(_sonarrService.Object, pathConversionService),
            NullLogger<ShowSyncService>.Instance);
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private void AddEpisode(int id, int seasonNumber, int episodeNumber)
    {
        if (!_episodesBySeason.TryGetValue(seasonNumber, out var episodes))
        {
            episodes = [];
            _episodesBySeason[seasonNumber] = episodes;
        }

        episodes.Add(new SonarrEpisode
        {
            Id = id,
            EpisodeNumber = episodeNumber,
            SeasonNumber = seasonNumber,
            Title = $"Episode {episodeNumber}",
            HasFile = true
        });
    }

    private SonarrShow CreateShow() => new()
    {
        Id = SonarrShowId,
        Title = "Show",
        Path = "/tv/Show",
        Added = "2026-01-01T00:00:00Z",
        SeasonFolder = true,
        Seasons = _episodesBySeason.Keys.Select(number => new SonarrSeason { SeasonNumber = number }).ToList()
    };

    private async Task SetShowInclude(bool include)
    {
        var show = await _context.Shows.SingleAsync();
        show.IncludeInTranslation = include;
        foreach (var season in await _context.Seasons.ToListAsync())
        {
            season.IncludeInTranslation = include;
        }
        foreach (var episode in await _context.Episodes.ToListAsync())
        {
            episode.IncludeInTranslation = include;
        }
        await _context.SaveChangesAsync();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SyncShow_NewShow_UsesDefaultInclude(bool defaultInclude)
    {
        AddEpisode(101, seasonNumber: 1, episodeNumber: 1);

        await _service.SyncShow(CreateShow(), defaultInclude);

        Assert.Equal(defaultInclude, (await _context.Shows.SingleAsync()).IncludeInTranslation);
        Assert.Equal(defaultInclude, (await _context.Seasons.SingleAsync()).IncludeInTranslation);
        Assert.Equal(defaultInclude, (await _context.Episodes.SingleAsync()).IncludeInTranslation);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SyncShows_NewEpisodeAndSeason_InheritShowInclude(bool showInclude)
    {
        AddEpisode(101, seasonNumber: 1, episodeNumber: 1);
        await _service.SyncShows([CreateShow()], defaultInclude: !showInclude);
        await SetShowInclude(showInclude);

        AddEpisode(102, seasonNumber: 1, episodeNumber: 2);
        AddEpisode(201, seasonNumber: 2, episodeNumber: 1);
        await _service.SyncShows([CreateShow()], defaultInclude: !showInclude);

        Assert.Equal(showInclude, (await _context.Seasons.SingleAsync(s => s.SeasonNumber == 2)).IncludeInTranslation);
        Assert.Equal(showInclude, (await _context.Episodes.SingleAsync(e => e.SonarrId == 102)).IncludeInTranslation);
        Assert.Equal(showInclude, (await _context.Episodes.SingleAsync(e => e.SonarrId == 201)).IncludeInTranslation);
    }

    [Fact]
    public async Task SyncShow_NewEpisodeInExcludedSeason_InheritsSeasonInclude()
    {
        AddEpisode(101, seasonNumber: 1, episodeNumber: 1);
        AddEpisode(201, seasonNumber: 2, episodeNumber: 1);
        await _service.SyncShow(CreateShow(), defaultInclude: true);

        var excludedSeason = await _context.Seasons.Include(s => s.Episodes).SingleAsync(s => s.SeasonNumber == 1);
        excludedSeason.IncludeInTranslation = false;
        excludedSeason.Episodes.ForEach(episode => episode.IncludeInTranslation = false);
        await _context.SaveChangesAsync();

        AddEpisode(102, seasonNumber: 1, episodeNumber: 2);
        AddEpisode(202, seasonNumber: 2, episodeNumber: 2);
        await _service.SyncShow(CreateShow(), defaultInclude: true);

        Assert.False((await _context.Episodes.SingleAsync(e => e.SonarrId == 102)).IncludeInTranslation);
        Assert.True((await _context.Episodes.SingleAsync(e => e.SonarrId == 202)).IncludeInTranslation);
    }
}
