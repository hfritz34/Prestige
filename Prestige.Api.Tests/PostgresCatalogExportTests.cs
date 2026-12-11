using System.Data.Common;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Prestige.Api.Domain;
using Prestige.Api.Endpoints.Catalog;

namespace Prestige.Api.Tests;

public sealed partial class PostgresDatabaseTests
{
    [PostgresFact]
    public async Task MusicExportKeepsOneSnapshotWhileProfileCollectionAndRatingsChange()
    {
        await using (var seed = CreateContext())
        {
            await seed.Database.MigrateAsync();
            var user = new User("export-owner", "Original", "Original", "private@example.invalid", "", "secret", "secret");
            var artist = new Artist("export-artist", "Artist", []);
            seed.Users.Add(user); seed.Artists.Add(artist);
            seed.CollectionEntries.Add(new CollectionEntry(user.Id, "artist", artist.Id));
            seed.Ratings.Add(new Rating(user, artist.Id, "artist", (await seed.RatingCategories.FindAsync(1))!, 1, 8m));
            await seed.SaveChangesAsync();
        }
        var interceptor = new DuringExport(async () =>
        {
            await using var writer = CreateContext();
            (await writer.Users.FindAsync("export-owner"))!.UpdateProfile("Changed", "New bio");
            (await writer.CollectionEntries.SingleAsync()).Update(true, true);
            (await writer.Ratings.SingleAsync()).UpdateScore(5m);
            await writer.SaveChangesAsync();
        });
        await using var reader = CreateContext(interceptor);
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim("prestige:account_id", "export-owner")], "Prestige.Account"));
        var bytes = await new CatalogExportServices(reader, principal, new ConfigurationBuilder().Build()).DownloadAsync();
        var export = JsonSerializer.Deserialize<CatalogMusicExport>(bytes, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        Assert.True(interceptor.Changed);
        Assert.Equal("Original", export.Profile.NickName);
        Assert.False(Assert.Single(export.SavedMusic).IsPinned);
        Assert.Equal(8m, Assert.Single(export.Ratings).PersonalScore);
        Assert.Equal("Artist", Assert.Single(export.Music).Name);
        await using var verify = CreateContext();
        Assert.Equal("Changed", (await verify.Users.SingleAsync()).NickName);
        Assert.True((await verify.CollectionEntries.SingleAsync()).IsPinned);
        Assert.Equal(5m, (await verify.Ratings.SingleAsync()).PersonalScore);
    }

    private sealed class DuringExport(Func<Task> change) : DbCommandInterceptor
    {
        public bool Changed { get; private set; }
        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (!Changed && command.CommandText.Contains("\"CollectionEntry\""))
            {
                Changed = true;
                await change();
            }
            return result;
        }
    }
}
