using Lingarr.Core.Data;
using Lingarr.Core.Enum;
using Lingarr.Core.Interfaces;
using Lingarr.Server.Attributes;
using Lingarr.Server.Interfaces.Services;
using Lingarr.Server.Interfaces.Services.Subtitle;
using Lingarr.Server.Models;
using Lingarr.Server.Models.Api;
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

    public SubtitleController(
        ISubtitleService subtitleService,
        LingarrDbContext dbContext,
        ISubtitleExtractionService subtitleExtractionService)
    {
        _subtitleService = subtitleService;
        _dbContext = dbContext;
        _subtitleExtractionService = subtitleExtractionService;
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
    /// Extracts embedded text subtitles from the video files of the given movies or episodes,
    /// so they can be picked as a source for a manual translation.
    /// </summary>
    /// <param name="request">The ids of the movies or episodes and their media type.</param>
    /// <returns>Returns an HTTP 200 OK response with how many media items were processed and how many
    /// had subtitles written, HTTP 400 for an unsupported media type, or HTTP 409 when ffmpeg is not installed.</returns>
    [HttpPost("extract")]
    public async Task<ActionResult<ExtractSubtitlesResponse>> ExtractSubtitles(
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

        List<IMedia> media = request.MediaType == MediaType.Movie
            ? (await _dbContext.Movies.Where(movie => request.MediaIds.Contains(movie.Id)).ToListAsync(cancellationToken))
                .Cast<IMedia>().ToList()
            : (await _dbContext.Episodes.Where(episode => request.MediaIds.Contains(episode.Id)).ToListAsync(cancellationToken))
                .Cast<IMedia>().ToList();

        var response = new ExtractSubtitlesResponse();
        foreach (var item in media)
        {
            if (string.IsNullOrEmpty(item.Path) || string.IsNullOrEmpty(item.FileName))
            {
                continue;
            }

            response.Processed++;
            if (await _subtitleExtractionService.ExtractSubtitles(item.Path, item.FileName, cancellationToken))
            {
                response.Extracted++;
            }
        }

        return Ok(response);
    }
}
