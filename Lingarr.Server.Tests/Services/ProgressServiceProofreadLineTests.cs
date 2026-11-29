using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Lingarr.Core.Data;
using Lingarr.Core.Entities;
using Lingarr.Core.Enum;
using Lingarr.Server.Hubs;
using Lingarr.Server.Services;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;

namespace Lingarr.Server.Tests.Services;

public class ProgressServiceProofreadLineTests : IDisposable
{
    private readonly LingarrDbContext _dbContext;
    private readonly ProgressService _progressService;
    private readonly TranslationRequest _translationRequest;
    private object? _sentPayload;

    public ProgressServiceProofreadLineTests()
    {
        var options = new DbContextOptionsBuilder<LingarrDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;
        _dbContext = new LingarrDbContext(options);

        var clientProxyMock = new Mock<IClientProxy>();
        clientProxyMock
            .Setup(clientProxy => clientProxy.SendCoreAsync(
                It.IsAny<string>(),
                It.IsAny<object?[]>(),
                It.IsAny<CancellationToken>()))
            .Callback((string _, object?[] arguments, CancellationToken _) => _sentPayload = arguments[0])
            .Returns(Task.CompletedTask);
        var hubClientsMock = new Mock<IHubClients>();
        hubClientsMock
            .Setup(hubClients => hubClients.Group(It.IsAny<string>()))
            .Returns(clientProxyMock.Object);
        var hubContextMock = new Mock<IHubContext<TranslationRequestsHub>>();
        hubContextMock
            .Setup(hubContext => hubContext.Clients)
            .Returns(hubClientsMock.Object);

        _progressService = new ProgressService(hubContextMock.Object, _dbContext);
        _translationRequest = new TranslationRequest
        {
            Title = "Movie",
            SourceLanguage = "en",
            TargetLanguage = "nl",
            MediaType = MediaType.Movie,
            Status = TranslationStatus.Completed
        };
        _dbContext.TranslationRequests.Add(_translationRequest);
        _dbContext.SaveChanges();
    }

    [Fact]
    public async Task EmitProofreadLine_FromProofreadJob_SetsProofreadChanged()
    {
        await AddLine(false);

        await _progressService.EmitProofreadLine(_translationRequest, 1, "Hello", "Hallo", "openai", fromProofreadJob: true);

        var line = await _dbContext.TranslationRequestLines.SingleAsync(TestContext.Current.CancellationToken);
        Assert.True(line.ProofreadChanged);
        Assert.Equal("Hallo", line.Target);
        Assert.Equal(true, ReadSentProofreadChanged());
    }

    [Fact]
    public async Task EmitProofreadLine_AppliedByHandOnChangedLine_KeepsProofreadChanged()
    {
        await AddLine(true);

        await _progressService.EmitProofreadLine(_translationRequest, 1, "Hello", "Hoi", "manual", fromProofreadJob: false);

        var line = await _dbContext.TranslationRequestLines.SingleAsync(TestContext.Current.CancellationToken);
        Assert.True(line.ProofreadChanged);
        Assert.Equal("Hoi", line.Target);
        Assert.Equal(true, ReadSentProofreadChanged());
    }

    [Fact]
    public async Task EmitProofreadLine_AppliedByHandWithoutStoredLine_InsertsUnchangedLine()
    {
        await _progressService.EmitProofreadLine(_translationRequest, 1, "Hello", "Hoi", "manual", fromProofreadJob: false);

        var line = await _dbContext.TranslationRequestLines.SingleAsync(TestContext.Current.CancellationToken);
        Assert.False(line.ProofreadChanged);
        Assert.Equal(false, ReadSentProofreadChanged());
    }

    private async Task AddLine(bool proofreadChanged)
    {
        _dbContext.TranslationRequestLines.Add(new TranslationRequestLine
        {
            TranslationRequestId = _translationRequest.Id,
            Position = 1,
            Source = "Hello",
            Target = "Hallo daar",
            Service = "openai",
            ProofreadChanged = proofreadChanged
        });
        await _dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private object? ReadSentProofreadChanged()
    {
        Assert.NotNull(_sentPayload);
        return _sentPayload.GetType().GetProperties()
            .Single(property => property.Name == "ProofreadChanged")
            .GetValue(_sentPayload);
    }

    public void Dispose()
    {
        _dbContext.Dispose();
        GC.SuppressFinalize(this);
    }
}
