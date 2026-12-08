using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Prestige.Api.Services;

namespace Prestige.Api.Tests;

public sealed partial class PostgresDatabaseTests
{
    [PostgresFact]
    public async Task ReadinessRejectsReachableCatalogWithPendingSchemaChanges()
    {
        await using var db = CreateContext();
        var prior = db.Database.GetMigrations().Single(name => name.EndsWith("_PersonalCollections"));
        await db.GetService<IMigrator>().MigrateAsync(prior);
        Assert.True(await db.RatingCategories.AnyAsync()); // The old readiness probe would have passed.
        var check = new DatabaseReadinessCheck(db);
        var pending = await check.CheckHealthAsync(new HealthCheckContext());
        Assert.Equal(HealthStatus.Unhealthy, pending.Status);
        Assert.Equal("Catalog database migrations are pending.", pending.Description);
        await db.Database.MigrateAsync();
        Assert.Equal(HealthStatus.Healthy, (await check.CheckHealthAsync(new HealthCheckContext())).Status);
    }
}
