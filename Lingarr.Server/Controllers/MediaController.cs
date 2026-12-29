using Lingarr.Core.Entities;
using Lingarr.Core.Enum;
using Lingarr.Server.Attributes;
using Lingarr.Server.Interfaces.Services;
using Lingarr.Server.Models;
using Lingarr.Server.Models.Api;
using Microsoft.AspNetCore.Mvc;

namespace Lingarr.Server.Controllers;

[ApiController]
[LingarrAuthorize]
[Route("api/[controller]")]
public class MediaController : ControllerBase
{
    private readonly IMediaService _mediaService;

    public MediaController(IMediaService mediaService)
    {
        _mediaService = mediaService;
    }
    
    /// <summary>
    /// Retrieves a paginated list of movies based on optional search criteria and sorting parameters.
    /// </summary>
    /// <param name="searchQuery">An optional search query to filter movies by title or other attributes.</param>
    /// <param name="orderBy">An optional parameter specifying the field to sort by (e.g., "Title", "DateAdded").</param>
    /// <param name="ascending">A boolean indicating whether to sort in ascending order (default is true).</param>
    /// <param name="pageSize">The number of movies to return per page (default is 20).</param>
    /// <param name="pageNumber">The page number to retrieve (default is 1).</param>
    /// <returns>Returns an HTTP 200 OK response with a paginated list of movies.</returns>
    [HttpGet("movies")]
    public async Task<ActionResult<PagedResult<MovieResponse>>> GetMovies(
        string? searchQuery,
        string? orderBy,
        bool ascending = true,
        int pageSize = 20,
        int pageNumber = 1)
    {
        var value = await _mediaService.GetMovies(
            searchQuery,
            orderBy,
            ascending,
            pageNumber,
            pageSize);

        return Ok(value);
    }
    
    /// <summary>
    /// Retrieves a paginated list of shows based on optional search criteria and sorting parameters.
    /// </summary>
    /// <param name="searchQuery">An optional search query to filter shows by title or other attributes.</param>
    /// <param name="orderBy">An optional parameter specifying the field to sort by (e.g., "Title", "DateAdded").</param>
    /// <param name="ascending">A boolean indicating whether to sort in ascending order (default is true).</param>
    /// <param name="pageSize">The number of shows to return per page (default is 20).</param>
    /// <param name="pageNumber">The page number to retrieve (default is 1).</param>
    /// <returns>Returns an HTTP 200 OK response with a paginated list of shows.</returns>
    [HttpGet("shows")]
    public async Task<ActionResult<PagedResult<Show>>> GetShows(
        string? searchQuery,
        string? orderBy,
        bool ascending = true,
        int pageSize = 20,
        int pageNumber = 1)
    {
        var value = await _mediaService.GetShows(
            searchQuery,
            orderBy,
            ascending,
            pageNumber,
            pageSize);
        return Ok(value);
    }

    /// <summary>
    /// Retrieves the ids of every movie matching the search query, for select-all.
    /// </summary>
    /// <param name="searchQuery">An optional search query to filter movies by title.</param>
    /// <returns>Returns an HTTP 200 OK response with the matching movie ids.</returns>
    [HttpGet("movies/ids")]
    public async Task<ActionResult<List<int>>> GetMovieIds(string? searchQuery)
    {
        var value = await _mediaService.GetMovieIds(searchQuery);
        return Ok(value);
    }

    /// <summary>
    /// Retrieves the ids of every show matching the search query, for select-all.
    /// </summary>
    /// <param name="searchQuery">An optional search query to filter shows by title.</param>
    /// <returns>Returns an HTTP 200 OK response with the matching show ids.</returns>
    [HttpGet("shows/ids")]
    public async Task<ActionResult<List<int>>> GetShowIds(string? searchQuery)
    {
        var value = await _mediaService.GetShowIds(searchQuery);
        return Ok(value);
    }

    /// <summary>
    /// Sets the include status of a specified media item for translation.
    /// When include is true, the item will be eligible for translation.
    /// When include is false, the item will be excluded from translation.
    /// </summary>
    /// <param name="request">The request object containing the media type, id, and include status.</param>
    [HttpPost("include")]
    public async Task<ActionResult> SetInclude([FromBody] IncludeRequest request)
    {
        var value = await _mediaService.SetInclude(request.MediaType, request.Id, request.Include);
        return Ok(value);
    }
    
    /// <summary>
    /// Sets the include status of all media items of a given type for translation.
    /// For shows, this cascades to all seasons and episodes.
    /// </summary>
    /// <param name="request">The request object containing the media type and include status.</param>
    [HttpPost("include/all")]
    public async Task<ActionResult> SetIncludeAll([FromBody] IncludeAllRequest request)
    {
        var value = await _mediaService.SetIncludeAll(request.MediaType, request.Include);
        return Ok(value);
    }
    
    /// <summary>
    /// Gets a summary of how many items of a given type are included for translation.
    /// </summary>
    /// <param name="mediaType">The type of media (Movie or Show).</param>
    [HttpGet("include/summary")]
    public async Task<ActionResult<IncludeSummary>> GetIncludeSummary([FromQuery] MediaType mediaType)
    {
        var value = await _mediaService.GetIncludeSummary(mediaType);
        return Ok(value);
    }
    
    /// <summary>
    /// Sets the amount of hours a media file needs to exist before translation is initiated.
    /// </summary>
    /// <param name="request">The request object containing the media type, id, and amount of hours to be set.</param>
    [HttpPost("threshold")]
    public async Task<ActionResult<PagedResult<Show>>> Threshold([FromBody] ThresholdRequest request)
    {
        var value = await _mediaService.Threshold(request.MediaType, request.Id, request.Hours);
        return Ok(value);
    }
}