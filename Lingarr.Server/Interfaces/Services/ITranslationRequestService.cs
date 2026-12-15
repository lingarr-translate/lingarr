using DeepL;
using Lingarr.Core.Entities;
using Lingarr.Core.Enum;
using Lingarr.Server.Models;
using Lingarr.Server.Models.Api;
using Lingarr.Server.Models.Batch.Response;
using Lingarr.Server.Models.FileSystem;
using Lingarr.Server.Models.TranslationRequests;

namespace Lingarr.Server.Interfaces.Services;

public interface ITranslationRequestService
{
    /// <summary>
    /// Retrieves a single translation request with its event timeline.
    /// </summary>
    /// <param name="id">The ID of the translation request</param>
    /// <returns>The translation request detail including events, or null if not found</returns>
    Task<TranslationRequestDetail?> GetTranslationRequest(int id);

    /// <summary>
    /// Creates a new translation request for a subtitle file and enqueues it for processing.
    /// </summary>
    /// <param name="translateAbleSubtitle">Details of the subtitle to be translated, including source and target languages</param>
    /// <returns>The ID of the created translation request</returns>
    Task<int> CreateRequest(TranslateAbleSubtitle translateAbleSubtitle);

    /// <summary>
    /// Creates translation requests for multiple media items, handling subtitle discovery
    /// and source language resolution server-side.
    /// </summary>
    /// <param name="request">The bulk translate request containing media IDs, target language, and media type</param>
    /// <returns>A list of created translation request IDs</returns>
    Task CreateBulkRequest(BulkTranslateRequest request);

    /// <summary>
    /// Retrieves the collection of currently active (Pending or InProgress) translation requests.
    /// </summary>
    /// <returns>The collection of active translation requests</returns>
    Task<List<ActiveTranslation>> GetActiveTranslations();

    /// <summary>
    /// Broadcasts the current active translation requests over SignalR.
    /// </summary>
    /// <returns>The collection that was broadcast</returns>
    Task<List<ActiveTranslation>> UpdateActiveCount();

    /// <summary>
    /// Resumes all pending and in-progress translation requests by re-enqueueing them in the job queue.
    /// </summary>
    /// <returns>A task representing the asynchronous operation.</returns>
    Task ResumeTranslationRequests();

    /// <summary>
    /// Retrieves a paginated list of translation requests with optional filtering and sorting.
    /// </summary>
    /// <param name="searchQuery">Optional search term to filter requests by title</param>
    /// <param name="orderBy">Property to sort by: "Title", "CreatedAt", or "CompletedAt"</param>
    /// <param name="ascending">Sort direction</param>
    /// <param name="pageNumber">Page number for pagination (1-based)</param>
    /// <param name="pageSize">Number of items per page</param>
    /// <returns>
    /// A PagedResult containing the requested translation requests and pagination information
    /// </returns>
    Task<PagedResult<TranslationRequest>> GetTranslationRequests(
        string? searchQuery,
        string? orderBy,
        bool ascending,
        int pageNumber,
        int pageSize);

    /// <summary>
    /// Retrieves the ids of every translation request whose title matches the same search as <see cref="GetTranslationRequests"/>.
    /// </summary>
    /// <param name="searchQuery">Optional title search</param>
    /// <returns>The matching translation request ids</returns>
    Task<List<int>> GetTranslationRequestIds(string? searchQuery);

    /// <summary>
    /// Removes an existing translation request and its associated background job.
    /// </summary>
    /// <param name="cancelRequest">The translation request to remove</param>
    /// <returns>
    /// A message indicating the result of the remove operation, or null if the request wasn't found
    /// </returns>
    Task<string?> RemoveTranslationRequest(
        TranslationRequest cancelRequest
    );

    /// <summary>
    /// Retries an existing translation request
    /// </summary>
    /// <param name="retryRequest">The translation request to retry</param>
    /// <returns>
    /// A message indicating the result of the new transaltion request, or null if the request wasn't found
    /// </returns>
    Task<string?> RetryTranslationRequest(
        TranslationRequest retryRequest
    );

    /// <summary>
    /// Resumes a Failed, Cancelled or Interrupted translation request by re-running
    /// the same row. Already-translated lines persisted on the row are reused, so
    /// only the missing positions hit the translation provider.
    /// </summary>
    /// <param name="resumeRequest">The translation request to resume (only Id is required)</param>
    /// <returns>
    /// A message indicating the result of the resume operation, or null if the request
    /// wasn't found or is not in a resumable state
    /// </returns>
    Task<string?> ResumeTranslationRequest(
        TranslationRequest resumeRequest
    );

    /// <summary>
    /// Reports whether any configured translation service can proofread, and which one would do it.
    /// </summary>
    /// <returns>The capability flag and the provider name, or null when no configured service qualifies</returns>
    Task<ProofreadStatusResponse> GetProofreadStatus();

    /// <summary>
    /// Proofreads a single line against its source without persisting anything, used for the
    /// suggestion shown on the translation detail page.
    /// </summary>
    /// <param name="proofreadLineRequest">The source line, its translation and the language pair</param>
    /// <param name="cancellationToken">Token to cancel the proofread operation</param>
    /// <returns>The corrected translation, or null when no configured service can proofread</returns>
    Task<string?> ProofreadLine(
        ProofreadLineRequest proofreadLineRequest,
        CancellationToken cancellationToken);

    /// <summary>
    /// Queues a proofread pass over every line of a completed translation request.
    /// </summary>
    /// <param name="proofreadRequest">The translation request to proofread (only Id is required)</param>
    /// <returns>
    /// A message indicating the result of the proofread operation, or null if the request wasn't
    /// found, is not Completed, or has no translated subtitle
    /// </returns>
    Task<string?> ProofreadTranslationRequest(
        TranslationRequest proofreadRequest
    );

    /// <summary>
    /// Applies a proofread suggestion to a single line, updating the stored line and rewriting
    /// the translated subtitle file with that one line replaced.
    /// </summary>
    /// <param name="applyRequest">The translation request id, subtitle position and revised line</param>
    /// <returns>
    /// A message indicating the result, or null if the request, its translated subtitle
    /// or the position could not be found
    /// </returns>
    Task<string?> ApplyProofreadLine(
        ProofreadLineApplyRequest applyRequest
    );

    /// <summary>
    /// Cancels an existing translation request and its associated background job.
    /// </summary>
    /// <param name="cancelRequest">The translation request to cancel</param>
    /// <returns>
    /// A message indicating the result of the cancellation operation, or null if the request wasn't found
    /// </returns>
    Task<string?> CancelTranslationRequest(
        TranslationRequest cancelRequest
    );

    /// <summary>
    /// Clears the MediaHash property for the associated media entity (Movie or Episode) 
    /// when a translation job fails or is cancelled.
    /// </summary>
    /// <param name="translationRequest">The translation request containing media information</param>
    /// <returns>A task representing the asynchronous operation</returns>
    Task ClearMediaHash(TranslationRequest translationRequest);

    /// <summary>
    /// Updates the status and job ID of an existing translation request.
    /// </summary>
    /// <param name="translationRequest">The translation request to update</param>
    /// <param name="jobId">The ID of the associated Hangfire background job</param>
    /// <param name="status">The new status to set</param>
    /// <returns>The updated translation request</returns>
    /// <exception cref="NotFoundException">Thrown when the specified translation request is not found</exception>
    Task<TranslationRequest> UpdateTranslationRequest(
        TranslationRequest translationRequest,
        TranslationStatus status,
        string? jobId = null);

    /// <summary>
    /// Marks a translation request as Failed, stores the error and logs a Failed event.
    /// </summary>
    /// <param name="translationRequest">The translation request that failed</param>
    /// <param name="exception">The cause, stored as error message and stack trace</param>
    /// <param name="jobId">The ID of the associated Hangfire background job, if any</param>
    /// <returns>The updated translation request</returns>
    Task<TranslationRequest> FailTranslationRequest(
        TranslationRequest translationRequest,
        Exception exception,
        string? jobId = null);

    /// <summary>
    /// Translate subtitle content without using jobs, Used for other Apps API Intergration (ex. Bazarr).
    /// </summary>
    /// <param name="translateAbleContent">The translation to translate</param>
    /// <returns>The translated lines, or null for an active duplicate.</returns>
    Task<BatchTranslatedLine[]?> TranslateContentAsync(
        TranslateAbleSubtitleContent translateAbleContent);
}