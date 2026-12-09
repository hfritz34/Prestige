using System.Net.Http.Headers;
using Prestige.Api.Data;
using Prestige.Api.Domain;
using Prestige.Api.Endpoints.UserEndpoints.RequestResponse;
using System.Security.Claims;
using Prestige.Api.Logging;
using Microsoft.EntityFrameworkCore;
using Prestige.Api.Endpoints.Spotify.RequestResponse;

namespace Prestige.Api.Endpoints.UserEndpoints
{
    public class UserServices : BaseService
    {
        private string? UserAuthId => Principal.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        
        public UserServices(PrestigeContext db, ILogger<UserServices> logger, ClaimsPrincipal principal, IConfiguration config) : base(db, logger, principal, config)
        {
        }

        public async Task<UserResponse> CreateUserAsync(UserRequest request)
        {
            if (string.IsNullOrEmpty(UserAuthId))
            {
                throw new Exception("User authentication required for user creation");
            }

            if(request.Id != CurrentUserId)
            {
                throw Logger.UserUnauthorized(request.Id);
            }

            var user = PrestigeDb.Users.FirstOrDefault(u => u.Id == request.Id);
            if (user != null)
            {
                return new UserResponse(user);
            }

            if (IsLocalDemoEnabled())
            {
                var localDemoUser = new User(
                    request.Id,
                    request.Name ?? Config["LocalDemo:Name"] ?? "Prestige Demo",
                    request.NickName ?? Config["LocalDemo:NickName"] ?? "demo",
                    request.Email ?? Config["LocalDemo:Email"] ?? "demo@prestige.local",
                    request.ProfilePicUrl ?? "https://placehold.co/512x512/111827/f9fafb?text=PD",
                    "local-demo-access-token",
                    "local-demo-refresh-token");

                localDemoUser.UpdateIsSetup(true);
                PrestigeDb.Users.Add(localDemoUser);
                PrestigeDb.UserConsents.Add(new UserConsent(localDemoUser.Id, GetConsentVersion()));
                PrestigeDb.SaveChanges();

                return new UserResponse(localDemoUser);
            }

            if (global::Prestige.Api.Configuration.RuntimeConfiguration.IsCatalog(Config))
                throw Logger.UserNotFound(request.Id);

            var auth0User = await GetAuth0UserAsync();
            var newUser = new User(
                request.Id,
                request.Name ?? auth0User.Name,
                request.NickName ?? auth0User.NickName,
                request.Email ?? auth0User.Email,
                request.ProfilePicUrl ?? auth0User.Picture,
                auth0User.Identities.FirstOrDefault()?.AccessToken ?? throw Logger.TokenNotFound("Access Token"),
                auth0User.Identities.FirstOrDefault()?.RefreshToken ?? throw Logger.TokenNotFound("Refresh Token")
                );

            // Verification status will be set based on database field

            PrestigeDb.Users.Add(newUser);
            PrestigeDb.UserConsents.Add(new UserConsent(newUser.Id, GetConsentVersion()));
            PrestigeDb.SaveChanges();
            return new UserResponse(newUser);
        }

        public async Task<(UserResponse, bool)> GetUserAsync(string id)
        {
            if (string.IsNullOrEmpty(UserAuthId))
            {
                throw new Exception("User authentication required");
            }
            
            if (id != CurrentUserId)
            {
                throw Logger.UserUnauthorized(id);
            }

            var user = PrestigeDb.Users.FirstOrDefault(u => u.Id == id);
            if (user == null)
            {
                return (await CreateUserAsync(new UserRequest(){
                    Id = id
                }), true);
            }

            // Verification status is managed through database field
            await EnsureUserConsentAsync(user.Id);

            return (new UserResponse(user), false);
        }

        public new async Task<string> GetAccessToken(string id)
        {
            var user = PrestigeDb.Users.FirstOrDefault(u => u.Id == id) ?? throw Logger.UserNotFound(id);
            if (user.ExpiresAt < DateTime.UtcNow.AddMinutes(-2))
            {
                // Only refresh token if it's the current user and we have authentication
                if (string.IsNullOrEmpty(UserAuthId) || id != CurrentUserId)
                {
                    // For other users or background jobs, we can't refresh their token
                    throw Logger.UserUnauthorized(id);
                }
                
                var auth0User = await GetAuth0UserAsync();

                user.UpdateTokens(
                    auth0User.Identities.FirstOrDefault()?.AccessToken ?? throw Logger.ConfigurationMissing("Access Token"),
                    auth0User.Identities.FirstOrDefault()?.RefreshToken ?? throw Logger.ConfigurationMissing("Refresh Token"),
                    DateTime.UtcNow.AddMinutes(5)
                );
            }


            PrestigeDb.SaveChanges();
            return user.AccessToken;
        }

        private async Task<Auth0UserResponse> GetAuth0UserAsync()
{
    try 
    {
        var client = new HttpClient(new HttpClientHandler())
        {
            BaseAddress = new Uri($"https://{Config["Auth0:Domain"]}"),
        };

       var tokenData = new Dictionary<string, string>
            {
                { "client_id", Config.GetSection("Auth0:ClientId").Value ??  throw Logger.ConfigurationMissing("Auth0:ClientId") },
                { "client_secret", Config.GetSection("Auth0:ClientSecret").Value ?? throw Logger.ConfigurationMissing("Auth0:ClientSecret") },
                { "audience", "https://dev-tfgyd3i2jqk0igxv.us.auth0.com/api/v2/" },
                { "grant_type", "client_credentials" }
            };

        _logger.LogInformation($"Getting management token for domain: {Config["Auth0:Domain"]}");
        var tokenRequest = new FormUrlEncodedContent(tokenData);
        var tokenResponse = await client.PostAsync("/oauth/token", tokenRequest);

        if (!tokenResponse.IsSuccessStatusCode)
        {
            var errorContent = await tokenResponse.Content.ReadAsStringAsync();
            _logger.LogError($"Token request failed: {errorContent}");
            throw new Exception($"Failed to get management token: {errorContent}");
        }

        var tokenContent = await tokenResponse.Content.ReadFromJsonAsync<Dictionary<string, object>>();
        if (tokenContent == null || !tokenContent.TryGetValue("access_token", out object? value))
        {
            throw Logger.TokenNotFound("Access Token");
        }

        var accessToken = value.ToString();
        _logger.LogInformation("Successfully got management token");

        if (string.IsNullOrEmpty(UserAuthId))
        {
            throw new Exception("User authentication required for Auth0 API calls");
        }
        
        var userRequest = new HttpRequestMessage(HttpMethod.Get, $"/api/v2/users/{UserAuthId}");
        userRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        var userResponse = await client.SendAsync(userRequest);
        if (!userResponse.IsSuccessStatusCode)
        {
            var errorContent = await userResponse.Content.ReadAsStringAsync();
            _logger.LogError($"User info request failed: {errorContent}");
            throw new Exception($"Failed to get user info: {errorContent}");
        }

        var auth0User = await userResponse.Content.ReadFromJsonAsync<Auth0UserResponse>();
        return auth0User ?? throw Logger.UserNotFound(UserAuthId);
    }
    catch (Exception ex)
    {
        _logger.LogError(ex, "Error in GetAuth0UserAsync");
        throw;
    }
}
        public UserResponse UpdateNickName(string id, string nickName)
        {
            if (string.IsNullOrEmpty(UserAuthId) || id != CurrentUserId)
            {
                throw Logger.UserUnauthorized(id);
            }
            var user = PrestigeDb.Users.FirstOrDefault(u => u.Id == id) ?? throw Logger.UserNotFound(id);
            if (global::Prestige.Api.Configuration.RuntimeConfiguration.IsCatalog(Config))
                nickName = CatalogProfileInput.NickName(nickName);
            user.UpdateNickName(nickName);
            PrestigeDb.SaveChanges();
            return new UserResponse(user);
        }

        public UserResponse UpdateProfile(string id, string? nickName, string? bio)
        {
            if (string.IsNullOrEmpty(UserAuthId) || id != CurrentUserId)
            {
                throw Logger.UserUnauthorized(id);
            }
            var user = PrestigeDb.Users.FirstOrDefault(u => u.Id == id) ?? throw Logger.UserNotFound(id);
            if (global::Prestige.Api.Configuration.RuntimeConfiguration.IsCatalog(Config))
            {
                if (nickName != null) nickName = CatalogProfileInput.NickName(nickName);
                bio = CatalogProfileInput.Bio(bio);
            }
            user.UpdateProfile(nickName, bio);
            PrestigeDb.SaveChanges();
            return new UserResponse(user);
        }

        public UserResponse UpdateIsSetup(string id, bool isSetup)
        {
            if (string.IsNullOrEmpty(UserAuthId) || id != CurrentUserId)
            {
                throw Logger.UserUnauthorized(id);
            }
            var user = PrestigeDb.Users.FirstOrDefault(u => u.Id == id) ?? throw Logger.UserNotFound(id);
            user.UpdateIsSetup(isSetup);
            PrestigeDb.SaveChanges();
            return new UserResponse(user);
        }

        public IEnumerable<UserSearchResponse> SearchUsers(string query)
        {
            var normalizedQuery = (query ?? string.Empty).Trim().ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(normalizedQuery)) return [];

            return PrestigeDb.Users.AsNoTracking()
                .Where(user => user.Name.ToLower().Contains(normalizedQuery) ||
                    user.NickName.ToLower().Contains(normalizedQuery))
                .OrderBy(user => user.NickName).ThenBy(user => user.Id)
                .Take(10)
                .Select(user => new UserSearchResponse(user.Id, user.Name, user.NickName,
                    user.ProfilePicURL, user.Bio, user.IsVerified))
                .ToList();
        }

        private bool IsLocalDemoEnabled()
        {
            return Config.GetValue<bool>("LocalDemo:Enabled")
                || string.Equals(Config["PRESTIGE_LOCAL_DEMO"], "true", StringComparison.OrdinalIgnoreCase);
        }

        public bool IsUserVerified(string userId)
        {
            var user = PrestigeDb.Users.FirstOrDefault(u => u.Id == userId);
            return user?.IsVerified ?? false;
        }

        private async Task EnsureUserConsentAsync(string userId)
        {
            var hasConsent = await PrestigeDb.UserConsents.AnyAsync(consent => consent.UserId == userId);
            if (hasConsent)
            {
                return;
            }

            PrestigeDb.UserConsents.Add(new UserConsent(userId, GetConsentVersion()));
            await PrestigeDb.SaveChangesAsync();
        }

        private string GetConsentVersion()
        {
            return Config["Consent:Version"] ?? "v1";
        }

        /// <summary>
        /// Updates user profile with Spotify data if profile picture has changed
        /// </summary>
        /// <param name="userId">User ID to update</param>
        /// <param name="spotifyProfile">Current Spotify profile data</param>
        /// <returns>True if profile was updated</returns>
        public UserStatisticsResponse GetUserStatistics(string userId)
        {
            // Get friends count - only count ACCEPTED friendships where user is the initiator (UserId)
            // Since friendships are stored bidirectionally (2 rows per friendship), we only count one direction
            var friendsCount = PrestigeDb.Friendships
                .Where(f => f.UserId == userId && f.Status == FriendRequestStatus.Accepted)
                .Count();
            
            // Get ratings count (total number of items rated)
            var ratingsCount = PrestigeDb.Ratings
                .Count(r => r.User.Id == userId);
            
            // Get prestiges count (items that have reached the final "Prestige" tier)
            // The TotalTime in database is stored in SECONDS
            // CalculatePrestigeTier divides by 60 to convert seconds to minutes for threshold comparison
            var trackThresholds = Configuration.PrestigeThresholds.GetThresholds("track");
            var albumThresholds = Configuration.PrestigeThresholds.GetThresholds("album");
            var artistThresholds = Configuration.PrestigeThresholds.GetThresholds("artist");
            
            // Prestige is the final threshold (last index) in MINUTES
            var trackPrestigeMinutes = trackThresholds.Length > 0 ? trackThresholds[trackThresholds.Length - 1] : 2250;
            var albumPrestigeMinutes = albumThresholds.Length > 0 ? albumThresholds[albumThresholds.Length - 1] : 8500;
            var artistPrestigeMinutes = artistThresholds.Length > 0 ? artistThresholds[artistThresholds.Length - 1] : 13000;
            
            // Convert threshold minutes to seconds for direct comparison with TotalTime
            // Since CalculatePrestigeTier does: (totalTimeSeconds / 60) >= thresholdMinutes
            // We need: totalTimeSeconds >= (thresholdMinutes * 60)
            var trackPrestigeSeconds = trackPrestigeMinutes * 60;
            var albumPrestigeSeconds = albumPrestigeMinutes * 60;
            var artistPrestigeSeconds = artistPrestigeMinutes * 60;
            
            // Log thresholds for debugging
            Logger.LogInformation($"Prestige thresholds for user {userId}: Track={trackPrestigeMinutes}min ({trackPrestigeSeconds}s), Album={albumPrestigeMinutes}min ({albumPrestigeSeconds}s), Artist={artistPrestigeMinutes}min ({artistPrestigeSeconds}s), DevMode={Configuration.PrestigeThresholds.UseDevThresholds}");
            
            // Get actual user data to debug the time values
            var userTracks = PrestigeDb.UserTracks
                .Where(ut => ut.User.Id == userId)
                .AsEnumerable()
                .ToList();
                
            var userAlbums = PrestigeDb.UserAlbums
                .Where(ua => ua.User.Id == userId)
                .AsEnumerable()
                .ToList();
                
            var userArtists = PrestigeDb.UserArtists
                .Where(ua => ua.User.Id == userId)
                .AsEnumerable()
                .ToList();

            // Log some sample data for debugging
            if (userTracks.Any())
            {
                var sampleTrack = userTracks.First();
                var calculatedTier = Configuration.PrestigeThresholds.CalculatePrestigeTier(sampleTrack.TotalTime, "track");
                var totalMinutes = Math.Floor(sampleTrack.TotalTime / 60.0);
                Logger.LogInformation($"Sample track data: TotalTime={sampleTrack.TotalTime}s, TotalMinutes={totalMinutes}, Threshold={trackPrestigeSeconds}s, Meets prestige threshold: {sampleTrack.TotalTime >= trackPrestigeSeconds}, CalculatedTier: {calculatedTier}");
            }
            
            if (userArtists.Any())
            {
                var sampleArtist = userArtists.First();
                var calculatedTier = Configuration.PrestigeThresholds.CalculatePrestigeTier(sampleArtist.TotalTime, "artist");
                var totalMinutes = Math.Floor(sampleArtist.TotalTime / 60.0);
                Logger.LogInformation($"Sample artist data: TotalTime={sampleArtist.TotalTime}s, TotalMinutes={totalMinutes}, Threshold={artistPrestigeSeconds}s, Meets prestige threshold: {sampleArtist.TotalTime >= artistPrestigeSeconds}, CalculatedTier: {calculatedTier}");
            }

            // Count items that have reached the final "Prestige" tier (matching CalculatePrestigeTier logic)
            var trackPrestigeCount = userTracks.Count(ut => ut.TotalTime >= trackPrestigeSeconds);
            var albumPrestigeCount = userAlbums.Count(ua => ua.TotalTime >= albumPrestigeSeconds);
            var artistPrestigeCount = userArtists.Count(ua => ua.TotalTime >= artistPrestigeSeconds);
            
            var prestigesCount = trackPrestigeCount + albumPrestigeCount + artistPrestigeCount;
            
            Logger.LogInformation($"Detailed prestige count: Tracks with >={trackPrestigeSeconds}s: {trackPrestigeCount}/{userTracks.Count}, Albums with >={albumPrestigeSeconds}s: {albumPrestigeCount}/{userAlbums.Count}, Artists with >={artistPrestigeSeconds}s: {artistPrestigeCount}/{userArtists.Count}");
            
            Logger.LogInformation($"User {userId} statistics: Friends={friendsCount}, Ratings={ratingsCount}, Prestiged={prestigesCount} (Tracks={trackPrestigeCount}, Albums={albumPrestigeCount}, Artists={artistPrestigeCount})");
            
            return new UserStatisticsResponse(friendsCount, ratingsCount, prestigesCount);
        }

        public bool UpdateUserFromSpotifyProfile(string userId, SpotifyUserProfileResponse spotifyProfile)
        {
            var user = PrestigeDb.Users.FirstOrDefault(u => u.Id == userId);
            if (user == null)
            {
                Logger.LogWarning("User not found for profile sync: {UserId}", userId);
                return false;
            }

            if (spotifyProfile?.Images == null || !spotifyProfile.Images.Any())
            {
                Logger.LogInformation("No Spotify profile picture available for user: {UserId}", userId);
                return false;
            }

            // Get the highest quality image (usually first in array)
            var currentSpotifyProfilePic = spotifyProfile.Images.FirstOrDefault()?.Url;
            
            if (string.IsNullOrEmpty(currentSpotifyProfilePic))
            {
                Logger.LogInformation("Spotify profile picture URL is empty for user: {UserId}", userId);
                return false;
            }

            // Compare with current profile picture
            if (user.ProfilePicURL != currentSpotifyProfilePic)
            {
                Logger.LogInformation("Profile picture changed for user {UserId}. Old: {OldUrl}, New: {NewUrl}", 
                    userId, user.ProfilePicURL, currentSpotifyProfilePic);
                
                // Update user profile fields from Spotify
                user.UpdateUser(
                    name: spotifyProfile.DisplayName,
                    nickName: null, // Don't override user's custom nickname
                    email: spotifyProfile.Email,
                    profilePicURL: currentSpotifyProfilePic
                );
                
                PrestigeDb.SaveChanges();
                
                Logger.LogInformation("Successfully updated profile picture for user: {UserId}", userId);
                return true;
            }

            Logger.LogDebug("Profile picture unchanged for user: {UserId}", userId);
            return false;
        }
    }
}
