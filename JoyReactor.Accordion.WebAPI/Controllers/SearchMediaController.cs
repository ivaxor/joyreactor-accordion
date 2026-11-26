using FluentResults;
using JoyReactor.Accordion.Logic.Database.Vector.Entities;
using JoyReactor.Accordion.Logic.SearchMedia;
using JoyReactor.Accordion.WebAPI.Models.Requests;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Net.Mime;

namespace JoyReactor.Accordion.WebAPI.Controllers;

[Route("search/media")]
[ApiController]
[ProducesResponseType(StatusCodes.Status429TooManyRequests)]
public class SearchMediaController(ISearchMediaService searchMediaService)
    : ControllerBase
{
    [HttpPost("download")]
    [AllowAnonymous]
    [ProducesResponseType<PictureScoredPoint[]>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> SearchAsync(
        [FromBody] SearchDownloadRequest request,
        CancellationToken cancellationToken = default)
    {
        var uri = new Uri(request.MediaUrl, UriKind.Absolute);
        var result = await searchMediaService.DownloadAndSearchAsync(uri, request.Limit, request.Threshold, cancellationToken);
        return ToActionResult(result, nameof(request.MediaUrl));
    }

    [HttpPost("upload")]
    [AllowAnonymous]
    [RequestSizeLimit(SearchMediaService.FileSizeLimit)]
    [Consumes(MediaTypeNames.Multipart.FormData)]
    [ProducesResponseType<PictureScoredPoint[]>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status413PayloadTooLarge)]
    public async Task<IActionResult> SearchAsync(
        [FromForm] SearchUploadRequest request,
        CancellationToken cancellationToken = default)
    {
        await using var stream = request.Media.OpenReadStream();
        var result = await searchMediaService.UploadAndSearchAsync(request.Media.ContentType, request.Media.FileName, stream, request.Limit, request.Threshold, cancellationToken);
        return ToActionResult(result, nameof(request.Media));
    }

    protected IActionResult ToActionResult<T>(Result<T[]> result, string key)
    {
        if (result.IsSuccess)
            return Ok(result.Value);

        foreach (var error in result.Errors)
            ModelState.AddModelError(key, error.Message);

        return BadRequest(ModelState);
    }
}