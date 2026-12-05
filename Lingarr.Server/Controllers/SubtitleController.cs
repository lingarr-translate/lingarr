using Lingarr.Core.Data;
using Lingarr.Core.Enum;
using Lingarr.Server.Attributes;
using Lingarr.Server.Interfaces.Services;
using Lingarr.Server.Interfaces.Services.Subtitle;
using Lingarr.Server.Models;
using Lingarr.Server.Models.Api;
using Lingarr.Server.Models.Extraction;
using Lingarr.Server.Services.Subtitle;
using Lingarr.Server.Models.FileSystem;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Lingarr.Server.Controllers;

[ApiController]
[LingarrAuthorize]
[Route("api/[controller]")]
public class SubtitleController : ControllerBase
{
    private readonly ISubtitleService _subtitleService;
    private readonly LingarrDbContext _dbContext;
    private readonly ISubtitleExtractionService _subtitleExtractionService;
    private readonly IExtractionQueueService _extractionQueue;

    public SubtitleController(
        ISubtitleService subtitleService,
        LingarrDbContext dbContext,
        ISubtitleExtractionService subtitleExtractionService,
        IExtractionQueueService extractionQueue)
    {
        _subtitleService = subtitleService;
        _dbContext = dbContext;
        _subtitleExtractionService = subtitleExtractionService;
        _extractionQueue = extractionQueue;
    }

    /// <summary>
    /// Retrieves a list of subtitle files located in the folder of the specified season.
    /// </summary>
    /// <param name="request">The id of the season to search for subtitle files.</param>
    /// <returns>Returns an HTTP 200 OK response with a list of <see cref="Subtitles"/> objects found in the season folder,
    /// or an HTTP 404 Not Found response when the season does not exist.</returns>
    [HttpPost("season")]
    public async Task<ActionResult<List<Subtitles>>> GetSeasonSubtitles([FromBody] SeasonSubtitlesRequest request)
    {
        var season = await _dbContext.Seasons.FindAsync(request.SeasonId);
        if (season == null)
        {
            return NotFound();
        }

        if (string.IsNullOrEmpty(season.Path))
        {
            return Ok(new List<Subtitles>());
        }

        var value = await _subtitleService.GetAllSubtitles(season.Path);
        return Ok(value);
    }

    /// <summary>
    /// Queues the extraction of embedded text subtitles for the given movies or episodes. The
    /// extractions run one at a time in the background; follow them with <see cref="GetExtractionQueue"/>
    /// or the ExtractionUpdated event in the Extraction group of the JobProgress hub.
    /// </summary>
    /// <param name="request">The ids of the movies or episodes and their media type.</param>
    /// <returns>Returns an HTTP 202 Accepted response with how many items were queued and how many
    /// were already queued, HTTP 400 for an unsupported media type, or HTTP 409 when ffmpeg is not installed.</returns>
    [HttpPost("extract")]
    public async Task<ActionResult<ExtractionEnqueueResult>> ExtractSubtitles(
        [FromBody] ExtractSubtitlesRequest request,
        CancellationToken cancellationToken)
    {
        if (request.MediaType != MediaType.Movie && request.MediaType != MediaType.Episode)
        {
            return BadRequest("Subtitles can only be extracted from movies and episodes.");
        }

        if (!_subtitleExtractionService.IsAvailable())
        {
            return Conflict("ffmpeg is not installed. Enable subtitle extraction in the settings first.");
        }

        List<(int Id, string Title)> media;
        if (request.MediaType == MediaType.Movie)
        {
            var movies = await _dbContext.Movies
                .Where(movie => request.MediaIds.Contains(movie.Id))
                .Select(movie => new { movie.Id, movie.Title, movie.Path, movie.FileName })
                .ToListAsync(cancellationToken);
            media = movies
                .Where(movie => !string.IsNullOrEmpty(movie.Path) && !string.IsNullOrEmpty(movie.FileName))
                .Select(movie => (movie.Id, movie.Title))
                .ToList();
        }
        else
        {
            var episodes = await _dbContext.Episodes
                .Include(episode => episode.Season).ThenInclude(season => season.Show)
                .Where(episode => request.MediaIds.Contains(episode.Id))
                .ToListAsync(cancellationToken);
            media = episodes
                .Where(episode => !string.IsNullOrEmpty(episode.Path) && !string.IsNullOrEmpty(episode.FileName))
                .OrderBy(episode => episode.Season.SeasonNumber).ThenBy(episode => episode.EpisodeNumber)
                .Select(episode => (episode.Id, EpisodeTitle.Format(episode)))
                .ToList();
        }

        var result = await _extractionQueue.Enqueue(request.MediaType, media);
        return Accepted(result);
    }

    /// <summary>
    /// Lists the queued and running subtitle extractions, and the ones that finished in the last hour.
    /// </summary>
    [HttpGet("extract/queue")]
    public ActionResult<ExtractionQueueSnapshot> GetExtractionQueue()
    {
        return Ok(_extractionQueue.GetSnapshot());
    }

    /// <summary>
    /// Cancels a queued or running subtitle extraction.
    /// </summary>
    /// <returns>Returns HTTP 204 No Content, or HTTP 404 Not Found when the item is not queued or running.</returns>
    [HttpDelete("extract/{mediaType}/{mediaId:int}")]
    public async Task<IActionResult> CancelExtraction(MediaType mediaType, int mediaId)
    {
        return await _extractionQueue.Cancel(mediaType, mediaId) ? NoContent() : NotFound();
    }
}
