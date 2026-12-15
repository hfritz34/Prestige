using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Prestige.Api.Configuration;

namespace Prestige.Api.Endpoints.Catalog;

[Authorize]
[Route("api/catalog")]
public sealed class CatalogController(CatalogSearchServices service, IConfiguration configuration) : BaseApiController
{
    [HttpDelete("account")]
    public async Task<IActionResult> DeleteAccount([FromServices] CatalogAccountServices accounts,
        [FromHeader(Name = "X-Prestige-Confirmation")] string? confirmation, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "private, no-store";
        if (!RuntimeConfiguration.IsCatalog(configuration) || RuntimeConfiguration.IsLocalDemo(configuration))
            return Conflict(new { message = "This endpoint requires a migrated catalog deployment." });
        if (confirmation != "delete-my-account")
            return BadRequest(new { message = "Explicit account deletion confirmation is required." });
        try
        {
            await accounts.DeleteAsync(cancellationToken);
            return NoContent();
        }
        catch (Exceptions.Exception exception) { return HandleException(exception); }
    }

    [HttpGet("export")]
    public async Task<IActionResult> Export([FromServices] CatalogExportServices export, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "private, no-store";
        if (!RuntimeConfiguration.IsCatalog(configuration) || RuntimeConfiguration.IsLocalDemo(configuration))
            return Conflict(new { message = "This endpoint requires a migrated catalog deployment." });
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        try { return File(await export.DownloadAsync(timeout.Token), "application/json", "prestige-music.json"); }
        catch (CatalogExportLimitException)
        {
            return StatusCode(413, new { message = "This music catalog exceeds the immediate-export limit. No partial file was generated." });
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return StatusCode(503, new { message = "The export timed out. Please try again later." });
        }
        catch (Exceptions.Exception exception) { return HandleException(exception); }
    }

    [HttpGet("search")]
    public async Task<IActionResult> Search(string? query, string itemType = "all", int take = 20,
        CancellationToken cancellationToken = default)
    {
        if (!RuntimeConfiguration.IsCatalog(configuration) || RuntimeConfiguration.IsLocalDemo(configuration))
            return Conflict(new { message = "This endpoint requires a migrated catalog deployment." });
        try { return Ok(await service.SearchAsync(query, itemType, take, cancellationToken)); }
        catch (Exceptions.Exception exception) { return HandleException(exception); }
    }

    [HttpGet("artists/{artistId}/albums")]
    public async Task<IActionResult> ArtistAlbums(string artistId, [FromServices] CatalogAlbumServices albums,
        int skip = 0, int take = 20, CancellationToken cancellationToken = default)
    {
        Response.Headers.CacheControl = "private, no-store";
        if (!RuntimeConfiguration.IsCatalog(configuration) || RuntimeConfiguration.IsLocalDemo(configuration))
            return Conflict(new { message = "This endpoint requires a migrated catalog deployment." });
        try { return Ok(await albums.ForArtistAsync(artistId, skip, take, cancellationToken)); }
        catch (Exceptions.Exception exception) { return HandleException(exception); }
    }

    [HttpGet("albums/{albumId}/rankings")]
    public async Task<IActionResult> AlbumRankings(string albumId, [FromServices] CatalogAlbumServices albums,
        [FromQuery] string? compareWith, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "private, no-store";
        if (!RuntimeConfiguration.IsCatalog(configuration) || RuntimeConfiguration.IsLocalDemo(configuration))
            return Conflict(new { message = "This endpoint requires a migrated catalog deployment." });
        try { return Ok(await albums.ReadAsync(albumId, compareWith, cancellationToken)); }
        catch (Exceptions.Exception exception) { return HandleException(exception); }
    }

    [HttpGet("ratings/{itemType}")]
    public async Task<IActionResult> Ratings(string itemType, [FromServices] CatalogRatingsServices ratings,
        int skip = 0, int take = 50, string? albumId = null, CancellationToken cancellationToken = default)
    {
        if (!RuntimeConfiguration.IsCatalog(configuration) || RuntimeConfiguration.IsLocalDemo(configuration))
            return Conflict(new { message = "This endpoint requires a migrated catalog deployment." });
        try { return Ok(await ratings.ListAsync(itemType, skip, take, cancellationToken, albumId)); }
        catch (Exceptions.Exception exception) { return HandleException(exception); }
    }
}
