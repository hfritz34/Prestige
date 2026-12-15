using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Prestige.Api.Endpoints.Spotify.RequestResponse;
using Exception = Prestige.Api.Exceptions.Exception;

namespace Prestige.Api.Endpoints.Spotify
{

    [global::Prestige.Api.Auth.LegacyListeningOnly]
    [ApiController]
    [Authorize]
    [Route("/spotify")]
    public class SpotifyController : BaseApiController
    {
        private readonly SpotifyServices _service;
        public SpotifyController(SpotifyServices service)
        {
            _service = service;
        }

        [HttpGet("tracks/search")]
        public async Task<IActionResult> SearchForTracksAsync([FromQuery] SearchRequest request)
        {
            try
            {
                var response = await _service.SearchForTracksAsync(request);
                return Ok(response);
            }
            catch (Exception ex)
            {
                return HandleException(ex);
            }
        }

        [HttpGet("albums/search")]
        public async Task<IActionResult> SearchForAlbumsAsync([FromQuery] SearchRequest request)
        {
            try
            {
                var response = await _service.SearchForAlbumsAsync(request);
                return Ok(response);
            }
            catch (Exception ex)
            {
                return HandleException(ex);
            }
        }

        [HttpGet("artists/search")]
        public async Task<IActionResult> SearchForArtistsAsync([FromQuery] SearchRequest request)
        {
            try
            {
                var response = await _service.SearchForArtistsAsync(request);
                return Ok(response);
            }
            catch (Exception ex)
            {
                return HandleException(ex);
            }
        }

        [HttpGet("tracks/{id}")]
        public async Task<IActionResult> GetTrackByIdAsync(string id)
        {
            try
            {
                var response = await _service.GetTrackByIdAsync(id);
                if (response == null)
                {
                    return NotFound();
                }
                return Ok(response);
            }
            catch (Exception ex)
            {
                return HandleException(ex);
            }
        }

        [HttpGet("tracks")]
        public async Task<IActionResult> GetTracksByIdsAsync([FromQuery] string ids)
        {
            try
            {
                var response = await _service.GetTracksByIdsAsync(ids);
                return Ok(response);
            }
            catch (Exception ex)
            {
                return HandleException(ex);
            }
        }

        [HttpGet("albums/{id}")]
        public async Task<IActionResult> GetAlbumByIdAsync(string id)
        {
            try
            {
                var response = await _service.GetAlbumByIdAsync(id);
                if (response == null)
                {
                    return NotFound();
                }
                return Ok(response);
            }
            catch (Exception ex)
            {
                return HandleException(ex);
            }

        }

        [HttpGet("artists/{id}")]
        public async Task<IActionResult> GetArtistByIdAsync(string id)
        {
            try
            {
                var response = await _service.GetArtistByIdAsync(id);
                if (response == null)
                {
                    return NotFound();
                }
                return Ok(response);
            }
            catch (Exception ex)
            {
                return HandleException(ex);
            }
        }

        [HttpGet("currently-playing")]
        public async Task<IActionResult> GetCurrentlyPlayingAsync()
        {
            try
            {
                var response = await _service.GetCurrentlyPlayingAsync();
                if (response == null)
                {
                    return Ok(new { message = "No track currently playing", timestamp = DateTime.UtcNow });
                }
                return Ok(response);
            }
            catch (Exception ex)
            {
                return HandleException(ex);
            }
        }

        [HttpGet("currently-playing/{userId}")]
        public async Task<IActionResult> GetFriendCurrentlyPlayingAsync(string userId)
        {
            try
            {
                var response = await _service.GetFriendCurrentlyPlayingAsync(userId);
                return Ok(response);
            }
            catch (Exception ex)
            {
                return HandleException(ex);
            }
        }

        [HttpGet("liked-tracks")]
        public async Task<IActionResult> GetUserLikedTracksAsync([FromQuery] int limit = 50)
        {
            try
            {
                var response = await _service.GetUserLikedTracksAsync(limit);
                return Ok(response);
            }
            catch (Exception ex)
            {
                return HandleException(ex);
            }
        }

        [HttpGet("profile")]
        public async Task<IActionResult> GetCurrentSpotifyUserProfileAsync()
        {
            try
            {
                var response = await _service.GetCurrentSpotifyUserProfileAsync();
                if (response == null)
                {
                    return NotFound("Spotify profile not available");
                }
                return Ok(response);
            }
            catch (Exception ex)
            {
                return HandleException(ex);
            }
        }

        [HttpPost("sync-profile-picture/{userId}")]
        public async Task<IActionResult> SyncUserProfilePictureAsync(string userId)
        {
            try
            {
                var updated = await _service.SyncUserProfilePictureAsync(userId);
                return Ok(new { 
                    profilePictureUpdated = updated,
                    userId = userId,
                    timestamp = DateTime.UtcNow
                });
            }
            catch (Exception ex)
            {
                return HandleException(ex);
            }
        }

        [HttpGet("henry/recent-likes")]
        [AllowAnonymous]
        public async Task<IActionResult> GetHenryRecentLikesAsync()
        {
            try
            {
                var response = await _service.GetHenryRecentLikesAsync();
                return Ok(response);
            }
            catch (Exception ex)
            {
                return HandleException(ex);
            }
        }

    }
}