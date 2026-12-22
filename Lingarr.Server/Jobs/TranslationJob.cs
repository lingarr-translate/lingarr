using Hangfire;
using Lingarr.Contracts.Exceptions;
using Lingarr.Contracts.Translation;
using Lingarr.Core.Configuration;
using Lingarr.Core.Data;
using Lingarr.Core.Entities;
using Lingarr.Core.Enum;
using Lingarr.Server.Filters;
using Lingarr.Server.Interfaces.Services;
using Lingarr.Server.Interfaces.Services.Translation;
using Lingarr.Server.Models.FileSystem;
using Lingarr.Server.Services;
using Lingarr.Server.Services.Subtitle;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi.Extensions;
using SubtitleValidationOptions = Lingarr.Server.Models.SubtitleValidationOptions;

namespace Lingarr.Server.Jobs;

public class TranslationJob
{
    private readonly ILogger<TranslationJob> _logger;
    private readonly ISettingService _settings;
    private readonly LingarrDbContext _dbContext;
    private readonly IProgressService _progressService;
    private readonly ISubtitleService _subtitleService;
    private readonly IScheduleService _scheduleService;
    private readonly IStatisticsService _statisticsService;
    private readonly ITranslationServiceFactory _translationServiceFactory;
    private readonly ITranslationServiceInstanceService _translationServiceInstanceService;
    private readonly ITranslationRequestService _translationRequestService;
    private readonly ITranslationRequestEventService _eventService;

    public TranslationJob(
        ILogger<TranslationJob> logger,
        ISettingService settings,
        LingarrDbContext dbContext,
        IProgressService progressService,
        ISubtitleService subtitleService,
        IScheduleService scheduleService,
        IStatisticsService statisticsService,
        ITranslationServiceFactory translationServiceFactory,
        ITranslationServiceInstanceService translationServiceInstanceService,
        ITranslationRequestService translationRequestService,
        ITranslationRequestEventService eventService)
    {
        _logger = logger;
        _settings = settings;
        _dbContext = dbContext;
        _progressService = progressService;
        _subtitleService = subtitleService;
        _scheduleService = scheduleService;
        _statisticsService = statisticsService;
        _translationServiceFactory = translationServiceFactory;
        _translationServiceInstanceService = translationServiceInstanceService;
        _translationRequestService = translationRequestService;
        _eventService = eventService;
    }

    [AutomaticRetry(Attempts = 0)]
    [Queue("translation")]
    public async Task Execute(
        TranslationRequest translationRequest,
        CancellationToken cancellationToken)
    {
        var jobName = JobContextFilter.GetCurrentJobTypeName();
        var jobId = JobContextFilter.GetCurrentJobId();

        try
        {
            await _scheduleService.UpdateJobState(jobName, JobStatus.Processing.GetDisplayName());
            cancellationToken.ThrowIfCancellationRequested();

            var storedStatus = await _dbContext.TranslationRequests
                .Where(storedRequest => storedRequest.Id == translationRequest.Id)
                .Select(storedRequest => (TranslationStatus?)storedRequest.Status)
                .FirstOrDefaultAsync(cancellationToken);
            if (storedStatus is null or TranslationStatus.Completed or TranslationStatus.Cancelled)
            {
                _logger.LogInformation(
                    "Skipping translation job for request {RequestId}, it is no longer runnable ({Status}).",
                    translationRequest.Id, storedStatus);
                return;
            }

            var request = await _translationRequestService.UpdateTranslationRequest(translationRequest,
                TranslationStatus.InProgress,
                jobId);
            await _eventService.LogEvent(request.Id, TranslationStatus.InProgress);
            await _translationRequestService.UpdateActiveCount();

            _logger.LogInformation("TranslateJob started for subtitle: |Green|{filePath}|/Green|",
                translationRequest.SubtitleToTranslate);
            var settings = await _settings.GetSettings([
                SettingKeys.Translation.FixOverlappingSubtitles,
                SettingKeys.Translation.StripSubtitleFormatting,
                SettingKeys.Translation.PreserveLineBreaks,
                SettingKeys.Translation.AddTranslatorInfo,

                SettingKeys.SubtitleValidation.ValidateSubtitles,
                SettingKeys.SubtitleValidation.MaxFileSizeBytes,
                SettingKeys.SubtitleValidation.MaxSubtitleLength,
                SettingKeys.SubtitleValidation.MinSubtitleLength,
                SettingKeys.SubtitleValidation.MinDurationMs,
                SettingKeys.SubtitleValidation.MaxDurationSecs,

                SettingKeys.Translation.AiContextBefore,
                SettingKeys.Translation.AiContextAfter,
                SettingKeys.Translation.AiContextUseTranslated,
                SettingKeys.Translation.UseBatchTranslation,
                SettingKeys.Translation.MaxBatchSize,
                SettingKeys.Translation.RemoveLanguageTag,
                SettingKeys.Translation.UseSubtitleTagging,
                SettingKeys.Translation.SubtitleTag
            ]);
            var instances = await _translationServiceInstanceService.GetInstances();
            var stripSubtitleFormatting = settings[SettingKeys.Translation.StripSubtitleFormatting] == "true";
            var preserveLineBreaks = settings[SettingKeys.Translation.PreserveLineBreaks] == "true";
            var addTranslatorInfo = settings[SettingKeys.Translation.AddTranslatorInfo] == "true";
            var validateSubtitles = settings[SettingKeys.SubtitleValidation.ValidateSubtitles] != "false";
            var removeLanguageTag = settings[SettingKeys.Translation.RemoveLanguageTag] != "false";

            var contextBefore = int.TryParse(settings[SettingKeys.Translation.AiContextBefore],
                out var linesBefore)
                ? linesBefore
                : 0;
            var contextAfter = int.TryParse(settings[SettingKeys.Translation.AiContextAfter],
                out var linesAfter)
                ? linesAfter
                : 0;
            var useTranslatedContext = settings[SettingKeys.Translation.AiContextUseTranslated] == "true";

            // validate subtitles
            if (validateSubtitles)
            {
                var validationOptions = new SubtitleValidationOptions
                {
                    // File size setting - default to 2MB if parsing fails
                    MaxFileSizeBytes = long.TryParse(settings[SettingKeys.SubtitleValidation.MaxFileSizeBytes],
                        out var maxFileSizeBytes)
                        ? maxFileSizeBytes
                        : 2 * 1024 * 1024,

                    // Maximum characters per subtitle - default to 500 if parsing fails
                    MaxSubtitleLength = int.TryParse(settings[SettingKeys.SubtitleValidation.MaxSubtitleLength],
                        out var maxSubtitleLength)
                        ? maxSubtitleLength
                        : 500,

                    // Minimum characters per subtitle - default to 1 if parsing fails
                    MinSubtitleLength = int.TryParse(settings[SettingKeys.SubtitleValidation.MinSubtitleLength],
                        out var minSubtitleLength)
                        ? minSubtitleLength
                        : 2,

                    // Minimum duration in milliseconds - default to 500ms if parsing fails
                    MinDurationMs = double.TryParse(settings[SettingKeys.SubtitleValidation.MinDurationMs],
                        out var minDurationMs)
                        ? minDurationMs
                        : 500,

                    // Maximum duration in seconds - default to 10s if parsing fails
                    MaxDurationSecs = double.TryParse(settings[SettingKeys.SubtitleValidation.MaxDurationSecs],
                        out var maxDurationSecs)
                        ? maxDurationSecs
                        : 10,

                    // Used to determine content length when
                    StripSubtitleFormatting = stripSubtitleFormatting
                };

                if (!_subtitleService.ValidateSubtitle(request.SubtitleToTranslate, validationOptions))
                {
                    _logger.LogWarning("Subtitle is not valid according to configured preferences.");
                    throw new TaskCanceledException("Subtitle is not valid according to configured preferences.");
                }
            }

            // translate subtitles
            var services = _translationServiceFactory.CreateTranslationServices(instances);
            if (services.Count == 0)
            {
                throw new TranslationException($"No usable translation services configured: [{string.Join(", ", instances.Select(instance => instance.Name))}]");
            }
            var serviceType = instances[0].Provider;
            var translationService = services[0].Service;
            var translator = new SubtitleTranslationService(services, _logger, _progressService, useTranslatedContext);
            var subtitles = await _subtitleService.ReadSubtitles(request.SubtitleToTranslate);

            var resumedPositions = await RestoreTranslatedLines(request, subtitles, cancellationToken);

            List<SubtitleItem> translatedSubtitles;
            if (settings[SettingKeys.Translation.UseBatchTranslation] == "true"
                && services.Any(entry => entry.Service is IBatchTranslationService))
            {
                var maxSize = int.TryParse(settings[SettingKeys.Translation.MaxBatchSize],
                    out var batchSize)
                    ? batchSize
                    : 10000;

                _logger.LogInformation(
                    "Using batch translation with max batch size: {maxBatchSize} for subtitle: {filePath}",
                    maxSize, translationRequest.SubtitleToTranslate);

                translatedSubtitles = await translator.TranslateSubtitlesBatch(
                    subtitles,
                    request,
                    stripSubtitleFormatting,
                    preserveLineBreaks,
                    maxSize,
                    cancellationToken);
            }
            else
            {
                if (contextBefore > 0 || contextAfter > 0)
                {
                    _logger.LogInformation(
                        "Using individual translation with context (before: {contextBefore}, after: {contextAfter}, translated context: {useTranslatedContext}) for subtitle: {filePath}",
                        contextBefore, contextAfter, useTranslatedContext, translationRequest.SubtitleToTranslate);
                }

                translatedSubtitles = await translator.TranslateSubtitles(
                    subtitles,
                    request,
                    stripSubtitleFormatting,
                    preserveLineBreaks,
                    contextBefore,
                    contextAfter,
                    cancellationToken
                );
            }

            if (settings[SettingKeys.Translation.FixOverlappingSubtitles] == "true")
            {
                translatedSubtitles = _subtitleService.FixOverlappingSubtitles(translatedSubtitles);
            }

            if (addTranslatorInfo)
            {
                _subtitleService.AddTranslatorInfo(serviceType, translatedSubtitles, translationService);
            }

            if (stripSubtitleFormatting)
            {
                var format = translatedSubtitles[0].SsaFormat;
                if (format != null)
                {
                    format.Styles = [];
                }
            }

            // statistics tracking, only count subtitles translated by this run
            var newlyTranslatedSubtitles = resumedPositions.Count == 0
                ? translatedSubtitles
                : translatedSubtitles.Where(s => !resumedPositions.Contains(s.Position)).ToList();
            await _statisticsService.UpdateTranslationStatisticsFromSubtitles(
                request, serviceType, translationService.ModelName, newlyTranslatedSubtitles);

            var subtitleTag = "";
            if (settings[SettingKeys.Translation.UseSubtitleTagging] == "true")
            {
                subtitleTag = settings[SettingKeys.Translation.SubtitleTag];
            }

            await WriteSubtitles(request, translatedSubtitles, stripSubtitleFormatting, subtitleTag, removeLanguageTag);
            await HandleCompletion(jobName, request, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            await HandleCancellation(jobName, translationRequest);
        }
        catch (Exception ex)
        {
            await _translationRequestService.ClearMediaHash(translationRequest);
            translationRequest = await _translationRequestService.FailTranslationRequest(translationRequest, ex, jobId);
            await _scheduleService.UpdateJobState(jobName, JobStatus.Failed.GetDisplayName());
            await _translationRequestService.UpdateActiveCount();
            await _progressService.Emit(translationRequest, 0);
            throw;
        }
    }

    /// <summary>
    /// Fills in the subtitles an earlier run of the request already translated and removes the stored lines
    /// that cannot be reused, so those subtitles are translated again.
    /// </summary>
    /// <remarks>
    /// A position alone does not identify a subtitle: content API callers number their own lines, and the file
    /// can change between runs. A stored line is only reused when its source text is that of the subtitle.
    /// </remarks>
    /// <returns>The positions of the subtitles that were filled in.</returns>
    private async Task<HashSet<int>> RestoreTranslatedLines(
        TranslationRequest request,
        List<SubtitleItem> subtitles,
        CancellationToken cancellationToken)
    {
        var storedLines = await _dbContext.TranslationRequestLines
            .Where(line => line.TranslationRequestId == request.Id)
            .OrderByDescending(line => line.Id)
            .ToListAsync(cancellationToken);
        if (storedLines.Count == 0)
        {
            return [];
        }

        var linesByPosition = storedLines.ToLookup(line => line.Position);
        var reusedLines = new HashSet<TranslationRequestLine>();
        foreach (var subtitle in subtitles)
        {
            var source = NormalizeSource(string.Join(" ", subtitle.Lines));
            var line = linesByPosition[subtitle.Position]
                .FirstOrDefault(storedLine => NormalizeSource(storedLine.Source) == source);
            if (line == null)
            {
                continue;
            }

            subtitle.TranslatedLines = [line.Target];
            reusedLines.Add(line);
        }

        _logger.LogInformation(
            "Resuming translation for request {RequestId}: {Resumed} of {Total} lines already translated, {Discarded} stored lines do not match the subtitle and are discarded.",
            request.Id, reusedLines.Count, subtitles.Count, storedLines.Count - reusedLines.Count);

        _dbContext.TranslationRequestLines.RemoveRange(storedLines.Where(line => !reusedLines.Contains(line)));
        await _dbContext.SaveChangesAsync(cancellationToken);

        return reusedLines.Select(line => line.Position).ToHashSet();
    }

    /// <summary>
    /// Reduces source text to its words, because stored lines can differ from the file in markup and line breaks.
    /// </summary>
    private static string NormalizeSource(string source)
    {
        return string.Join(" ", SubtitleFormatterService.RemoveMarkup(source)
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    private async Task WriteSubtitles(TranslationRequest translationRequest,
        List<SubtitleItem> translatedSubtitles,
        bool stripSubtitleFormatting,
        string subtitleTag,
        bool removeLanguageTag)
    {
        try
        {
            var targetLanguage = removeLanguageTag ? "" : translationRequest.TargetLanguage;

            var outputPath = _subtitleService.CreateFilePath(
                translationRequest.SubtitleToTranslate,
                targetLanguage,
                subtitleTag);

            await _subtitleService.WriteSubtitles(outputPath, translatedSubtitles, stripSubtitleFormatting);
            translationRequest.TranslatedSubtitle = outputPath;
            await _dbContext.SaveChangesAsync();

            _logger.LogInformation("TranslateJob completed and created subtitle: |Green|{filePath}|/Green|",
                outputPath);
        }
        catch (Exception e)
        {
            _logger.LogError(e, e.Message);
            throw;
        }
    }

    private async Task HandleCompletion(
        string jobName,
        TranslationRequest translationRequest,
        CancellationToken cancellationToken)
    {
        translationRequest.CompletedAt = DateTimeOffset.UtcNow;
        translationRequest.Status = TranslationStatus.Completed;
        await _dbContext.SaveChangesAsync(cancellationToken);
        await _eventService.LogEvent(translationRequest.Id, TranslationStatus.Completed);
        await _translationRequestService.UpdateActiveCount();
        await _progressService.Emit(translationRequest, 100);
        await _scheduleService.UpdateJobState(jobName, JobStatus.Succeeded.GetDisplayName());
    }

    private async Task HandleCancellation(string jobName, TranslationRequest request)
    {
        _logger.LogInformation("Translation cancelled for subtitle: |Orange|{subtitlePath}|/Orange|",
            request.SubtitleToTranslate);
        var translationRequest =
            await _dbContext.TranslationRequests.FirstOrDefaultAsync(translationRequest =>
                translationRequest.Id == request.Id);

        if (translationRequest != null)
        {
            translationRequest.CompletedAt = DateTimeOffset.UtcNow;
            translationRequest.Status = TranslationStatus.Cancelled;
            translationRequest.ErrorMessage = "Translation was cancelled";
            await _dbContext.SaveChangesAsync();
            await _eventService.LogEvent(translationRequest.Id, TranslationStatus.Cancelled, "Translation was cancelled");

            await _translationRequestService.ClearMediaHash(translationRequest);
            await _translationRequestService.UpdateActiveCount();
            await _progressService.Emit(translationRequest, 0);
            await _scheduleService.UpdateJobState(jobName, JobStatus.Cancelled.GetDisplayName());
        }
    }
}