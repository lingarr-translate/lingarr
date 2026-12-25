using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Lingarr.Contracts.Models;
using Lingarr.Contracts.Models.Batch;
using Lingarr.Contracts.Translation;
using Lingarr.Core.Configuration;
using Lingarr.Core.Data;
using Lingarr.Core.Entities;
using Lingarr.Core.Enum;
using Lingarr.Server.Interfaces.Services;
using Lingarr.Server.Interfaces.Services.Translation;
using Lingarr.Server.Jobs;
using Lingarr.Server.Models;
using Lingarr.Server.Models.FileSystem;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Lingarr.Server.Tests.Jobs;

public class TranslationJobResumeTests : IDisposable
{
    private const string SubtitlePath = "/media/example.en.srt";

    private readonly SqliteConnection _connection;
    private readonly LingarrDbContext _context;
    private readonly Mock<ISubtitleService> _subtitleServiceMock = new();
    private readonly Mock<IStatisticsService> _statisticsServiceMock = new();
    private readonly List<string> _translatedSources = [];
    private List<SubtitleItem> _writtenSubtitles = [];

    public TranslationJobResumeTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _context = new LingarrDbContext(new DbContextOptionsBuilder<LingarrDbContext>()
            .UseSqlite(_connection)
            .Options);
        _context.Database.EnsureCreated();

        _subtitleServiceMock
            .Setup(service => service.WriteSubtitles(
                It.IsAny<string>(), It.IsAny<List<SubtitleItem>>(), It.IsAny<bool>()))
            .Callback((string _, List<SubtitleItem> subtitles, bool _) => _writtenSubtitles = subtitles)
            .Returns(Task.CompletedTask);
        _subtitleServiceMock
            .Setup(service => service.CreateFilePath(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
            .Returns("/media/example.nl.srt");
    }

    [Fact]
    public async Task Execute_StoredLinesNumberedByCaller_TranslatesSubtitlesWithTheirOwnText()
    {
        // A content API caller numbered the lines from zero, the subtitle file numbers them from one.
        var request = await SeedRequest((0, "First", "Eerste"), (1, "Second", "Tweede"), (2, "Third", "Derde"));
        SetSubtitles(Subtitle(1, "First"), Subtitle(2, "Second"), Subtitle(3, "Third"), Subtitle(4, "Fourth"));

        await CreateJob().Execute(request, CancellationToken.None);

        Assert.Equal(
            ["new:First", "new:Second", "new:Third", "new:Fourth"],
            _writtenSubtitles.Select(subtitle => Assert.Single(subtitle.TranslatedLines)));
        Assert.Empty(await _context.TranslationRequestLines.AsNoTracking().ToListAsync(CancellationToken.None));
        _statisticsServiceMock.Verify(service => service.UpdateTranslationStatisticsFromSubtitles(
            It.IsAny<TranslationRequest>(),
            It.IsAny<string>(),
            It.IsAny<string?>(),
            It.Is<List<SubtitleItem>>(subtitles => subtitles.Count == 4)));
    }

    [Fact]
    public async Task Execute_StoredLinesMatchTheFile_TranslatesOnlyTheRemainingSubtitles()
    {
        var request = await SeedRequest((1, "First", "Eerste"), (2, "Second", "Tweede"));
        SetSubtitles(Subtitle(1, "First"), Subtitle(2, "Second"), Subtitle(3, "Third"));

        await CreateJob().Execute(request, CancellationToken.None);

        Assert.Equal(
            ["Eerste", "Tweede", "new:Third"],
            _writtenSubtitles.Select(subtitle => Assert.Single(subtitle.TranslatedLines)));
        Assert.Equal(["Third"], _translatedSources);
        Assert.Equal(2, await _context.TranslationRequestLines.CountAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Execute_SeveralStoredLinesForOnePosition_ReusesTheLatestMatchAndDropsTheRest()
    {
        var request = await SeedRequest(
            (1, "First", "Eerste (oud)"), (1, "First", "Eerste"), (1, "Second", "Tweede"));
        SetSubtitles(Subtitle(1, "First"), Subtitle(2, "Second"));

        await CreateJob().Execute(request, CancellationToken.None);

        Assert.Equal(
            ["Eerste", "new:Second"],
            _writtenSubtitles.Select(subtitle => Assert.Single(subtitle.TranslatedLines)));
        var storedLine = Assert.Single(
            await _context.TranslationRequestLines.AsNoTracking().ToListAsync(CancellationToken.None));
        Assert.Equal("Eerste", storedLine.Target);
    }

    [Theory]
    [InlineData("Hello there")]
    [InlineData("Hello\nthere")]
    [InlineData("<i>Hello</i> there")]
    public async Task Execute_StoredSourceDiffersOnlyInFormatting_ReusesTheTranslation(string storedSource)
    {
        var request = await SeedRequest((1, storedSource, "Hallo daar"));
        SetSubtitles(Subtitle(1, "<i>Hello</i>", "there"), Subtitle(2, "Second"));

        await CreateJob().Execute(request, CancellationToken.None);

        Assert.Equal(["Hallo daar"], _writtenSubtitles[0].TranslatedLines);
        Assert.Equal(["Second"], _translatedSources);
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private async Task<TranslationRequest> SeedRequest(params (int Position, string Source, string Target)[] lines)
    {
        var request = new TranslationRequest
        {
            Title = "Example",
            SourceLanguage = "en",
            TargetLanguage = "nl",
            SubtitleToTranslate = SubtitlePath,
            MediaType = MediaType.Movie,
            Status = TranslationStatus.Pending
        };
        _context.TranslationRequests.Add(request);
        await _context.SaveChangesAsync();

        _context.TranslationRequestLines.AddRange(lines.Select(line => new TranslationRequestLine
        {
            TranslationRequestId = request.Id,
            Position = line.Position,
            Source = line.Source,
            Target = line.Target
        }));
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();
        return request;
    }

    private void SetSubtitles(params SubtitleItem[] subtitles)
    {
        _subtitleServiceMock
            .Setup(service => service.ReadSubtitles(SubtitlePath))
            .ReturnsAsync(subtitles.ToList());
    }

    private static SubtitleItem Subtitle(int position, params string[] lines)
    {
        return new SubtitleItem
        {
            Position = position,
            StartTime = position * 1000,
            EndTime = position * 1000 + 900,
            Lines = lines.ToList(),
            PlaintextLines = lines.ToList()
        };
    }

    private TranslationJob CreateJob()
    {
        var settingServiceMock = new Mock<ISettingService>();
        settingServiceMock
            .Setup(service => service.GetSettings(It.IsAny<IEnumerable<string>>()))
            .ReturnsAsync((IEnumerable<string> keys) => keys.ToDictionary(
                key => key,
                key => key == SettingKeys.Translation.UseBatchTranslation ? "true" : "false"));

        var instanceServiceMock = new Mock<ITranslationServiceInstanceService>();
        instanceServiceMock
            .Setup(service => service.GetInstances())
            .ReturnsAsync([new TranslationServiceInstance { Id = 1, Provider = "openai", Name = "openai" }]);

        var translationServiceMock = new Mock<ITranslationService>();
        translationServiceMock
            .Setup(service => service.GetLanguagePair(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string source, string target, CancellationToken _) =>
                new LanguagePair { Source = source, Target = target, Tier = MatchTier.Exact });
        var batchServiceMock = translationServiceMock.As<IBatchTranslationService>();
        batchServiceMock
            .Setup(service => service.TranslateBatchAsync(
                It.IsAny<List<BatchSubtitleItem>>(),
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((List<BatchSubtitleItem> items, string _, string _, CancellationToken _) =>
            {
                _translatedSources.AddRange(items.Select(item => item.Line));
                return items.ToDictionary(item => item.Position, item => $"new:{item.Line}");
            });

        var factoryMock = new Mock<ITranslationServiceFactory>();
        factoryMock
            .Setup(factory => factory.CreateTranslationServices(It.IsAny<IReadOnlyList<TranslationServiceInstance>>()))
            .Returns([new TranslationServiceEntry("openai", translationServiceMock.Object, batchServiceMock.Object)]);

        var requestServiceMock = new Mock<ITranslationRequestService>();
        requestServiceMock
            .Setup(service => service.UpdateTranslationRequest(
                It.IsAny<TranslationRequest>(), It.IsAny<TranslationStatus>(), It.IsAny<string?>()))
            .Returns((TranslationRequest request, TranslationStatus _, string? _) =>
                _context.TranslationRequests.SingleAsync(stored => stored.Id == request.Id));

        return new TranslationJob(
            NullLogger<TranslationJob>.Instance,
            settingServiceMock.Object,
            _context,
            Mock.Of<IProgressService>(),
            _subtitleServiceMock.Object,
            Mock.Of<IScheduleService>(),
            _statisticsServiceMock.Object,
            factoryMock.Object,
            instanceServiceMock.Object,
            requestServiceMock.Object,
            Mock.Of<ITranslationRequestEventService>());
    }
}
