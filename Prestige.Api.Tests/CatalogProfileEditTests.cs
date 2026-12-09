using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.TestHost;
using System.Text.Json;

namespace Prestige.Api.Tests;

public sealed partial class CatalogAccountTests
{
    [Fact]
    public async Task ProfileEditsNormalizeTextAndPreserveAccountIdentity()
    {
        var client = Client("auth0|profile-editor");
        var original = await Me(client);
        var id = original.GetProperty("id").GetString();
        var response = await client.PatchAsJsonAsync($"/users/{id}/profile", new
        {
            nickName = "  Music fan  ", bio = "  Albums first.\r\nSongs forever.  ",
            id = "forged", email = "forged@example.invalid", isSetup = true, accessToken = "forged"
        });
        response.EnsureSuccessStatusCode();
        var updated = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Music fan", updated.GetProperty("nickName").GetString());
        Assert.Equal("Albums first.\nSongs forever.", updated.GetProperty("bio").GetString());
        Assert.Equal(id, updated.GetProperty("id").GetString());
        Assert.Equal(original.GetProperty("email").GetString(), updated.GetProperty("email").GetString());
        Assert.Equal(original.GetProperty("isSetup").GetBoolean(), updated.GetProperty("isSetup").GetBoolean());
        Assert.False(updated.TryGetProperty("accessToken", out _));
        Assert.Equal("Music fan", (await Me(client)).GetProperty("nickName").GetString());

        // The nickname-only onboarding route uses the same bounds and preserves the bio.
        (await client.PatchAsJsonAsync($"/users/{id}/nickname", new { nickName = "  New name  " })).EnsureSuccessStatusCode();
        var renamed = await Me(client);
        Assert.Equal("New name", renamed.GetProperty("nickName").GetString());
        Assert.Equal(updated.GetProperty("bio").GetString(), renamed.GetProperty("bio").GetString());
        (await client.PatchAsJsonAsync($"/users/{id}/profile", new { bio = "  \r\n  " })).EnsureSuccessStatusCode();
        var cleared = await Me(client);
        Assert.Equal("New name", cleared.GetProperty("nickName").GetString());
        Assert.Equal(JsonValueKind.Null, cleared.GetProperty("bio").ValueKind);
    }

    [Theory]
    [InlineData("blank-name")]
    [InlineData("long-name")]
    [InlineData("control-name")]
    [InlineData("long-bio")]
    [InlineData("control-bio")]
    public async Task InvalidProfileEditsAreRejectedWithoutPartialWrites(string scenario)
    {
        var client = Client("auth0|invalid-profile");
        var id = (await Me(client)).GetProperty("id").GetString();
        (await client.PatchAsJsonAsync($"/users/{id}/profile", new { nickName = "Original", bio = "Keep this bio" })).EnsureSuccessStatusCode();
        var nickname = scenario switch { "blank-name" => "  ", "long-name" => new string('a', 21), "control-name" => "bad\nname", _ => "Changed name" };
        var bio = scenario switch { "long-bio" => new string('b', 501), "control-bio" => "bad\u001btext", _ => "Changed bio" };
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PatchAsJsonAsync($"/users/{id}/profile", new { nickName = nickname, bio })).StatusCode);
        if (scenario.EndsWith("name"))
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PatchAsJsonAsync($"/users/{id}/nickname", new { nickName = nickname })).StatusCode);
        var unchanged = await Me(client);
        Assert.Equal("Original", unchanged.GetProperty("nickName").GetString());
        Assert.Equal("Keep this bio", unchanged.GetProperty("bio").GetString());
    }

    [Fact]
    public async Task ProfileEditsRequireTheOwnerAndAcceptTheDocumentedLimits()
    {
        var owner = Client("auth0|profile-owner");
        var attacker = Client("auth0|profile-attacker");
        var id = (await Me(owner)).GetProperty("id").GetString();
        var request = new { nickName = new string('n', 20), bio = new string('b', 500) };
        Assert.Equal(HttpStatusCode.Unauthorized, (await attacker.PatchAsJsonAsync($"/users/{id}/profile", request)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.GetTestClient().PatchAsJsonAsync($"/users/{id}/profile", request)).StatusCode);
        (await owner.PatchAsJsonAsync($"/users/{id}/profile", request)).EnsureSuccessStatusCode();
        var updated = await Me(owner);
        Assert.Equal(request.nickName, updated.GetProperty("nickName").GetString());
        Assert.Equal(request.bio, updated.GetProperty("bio").GetString());
    }
}
