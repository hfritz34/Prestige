using System.Data.Common;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Prestige.Api.Auth;
using Prestige.Api.Data;
using Prestige.Api.Domain;
using Prestige.Api.Endpoints.Catalog;

namespace Prestige.Api.Tests;

public sealed partial class PostgresDatabaseTests
{
    private static ClaimsPrincipal DeletionLogin(string subject = "auth0|delete-owner") => new(new ClaimsIdentity(
        [new(ClaimTypes.NameIdentifier, subject), new("iss", "https://accounts.example.com/")], "Test"));

    [PostgresFact]
    public async Task AccountDeletionCascadesOnPostgresAndRejectsLateOwnedInserts()
    {
        var config = new ConfigurationBuilder().Build();
        await using var db = CreateContext();
        await db.Database.MigrateAsync();
        var owner = await new CatalogAccountTransformation(db, config).TransformAsync(DeletionLogin());
        var other = await new CatalogAccountTransformation(db, config).TransformAsync(DeletionLogin("auth0|other"));
        var id = CurrentAccount.GetUserId(owner, config)!;
        var otherId = CurrentAccount.GetUserId(other, config)!;
        await AccountDeletionFixture.SeedAsync(db, id, otherId);
        await new CatalogAccountServices(db, owner, config).DeleteAsync();
        await AccountDeletionFixture.VerifyAsync(db, id, otherId);
        var retired = await new CatalogAccountTransformation(db, config).TransformAsync(DeletionLogin());
        Assert.True(CurrentAccount.IsDeleted(retired));
        Assert.Null(CurrentAccount.GetUserId(retired, config));

        // Neither a late consent request nor a late import can recreate orphaned personal records.
        db.UserConsents.Add(new UserConsent(id, "v1"));
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        db.ChangeTracker.Clear();
        db.ImportHistories.Add(new ImportHistory(id, "hash", "late.json", "late"));
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        db.ChangeTracker.Clear();
        await Assert.ThrowsAsync<Api.Exceptions.UnauthorizedException>(async () =>
        {
            await using var transaction = await AccountWriteTransaction.BeginAsync(db, id);
        });
    }

    [PostgresFact]
    public async Task FailedDeletionRollsBackFriendRemovalAndIdentityRevocation()
    {
        var config = new ConfigurationBuilder().Build();
        await using var seed = CreateContext();
        await seed.Database.MigrateAsync();
        var owner = await new CatalogAccountTransformation(seed, config).TransformAsync(DeletionLogin());
        var other = await new CatalogAccountTransformation(seed, config).TransformAsync(DeletionLogin("auth0|other"));
        var id = CurrentAccount.GetUserId(owner, config)!;
        await AccountDeletionFixture.SeedAsync(seed, id, CurrentAccount.GetUserId(other, config)!);
        await using (var failing = CreateContext(new RejectUserDeletion()))
            await Assert.ThrowsAsync<InvalidOperationException>(() => new CatalogAccountServices(failing, owner, config).DeleteAsync());
        seed.ChangeTracker.Clear();
        Assert.Equal(2, await seed.Friendships.CountAsync());
        Assert.Equal(2, await seed.Users.CountAsync());
        Assert.Equal(2, await seed.CollectionEntries.CountAsync());
        Assert.Equal(2, await seed.UserConsents.CountAsync());
        Assert.Equal(2, await seed.ImportHistories.CountAsync());
        Assert.All(await seed.UserIdentities.ToListAsync(), identity => Assert.NotNull(identity.UserId));
    }

    [PostgresFact]
    public async Task RacingFirstLoginCannotRecreateAnAccountDeletedBeforeItsInsert()
    {
        var config = new ConfigurationBuilder().Build();
        await using var db = CreateContext();
        await db.Database.MigrateAsync();
        var pause = new PauseFirstProvision();
        await using var late = CreateContext(pause);
        var lateLogin = new CatalogAccountTransformation(late, config).TransformAsync(DeletionLogin());
        await pause.Reached.Task.WaitAsync(TimeSpan.FromSeconds(10));
        try
        {
            var first = await new CatalogAccountTransformation(db, config).TransformAsync(DeletionLogin());
            await new CatalogAccountServices(db, first, config).DeleteAsync();
        }
        finally { pause.Resume.TrySetResult(); }
        var result = await lateLogin.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.True(CurrentAccount.IsDeleted(result));
        Assert.Null(CurrentAccount.GetUserId(result, config));
        Assert.Empty(await db.Users.ToListAsync());
        Assert.Empty(await db.UserConsents.ToListAsync());
        Assert.Empty(await db.ConsentEvents.ToListAsync());
        Assert.Null((await db.UserIdentities.AsNoTracking().SingleAsync()).UserId);
    }

    [PostgresFact]
    public async Task CollectionWriteAlreadyInFlightCannotRestoreDataAfterDeletion()
    {
        var config = new ConfigurationBuilder().Build();
        await using var seed = CreateContext();
        await seed.Database.MigrateAsync();
        var principal = await new CatalogAccountTransformation(seed, config).TransformAsync(DeletionLogin());
        seed.Artists.Add(new Artist("shared-artist", "Shared Artist", []));
        await seed.SaveChangesAsync();
        var pause = new PauseUserDeletion();
        await using var deleting = CreateContext(pause);
        var deletion = new CatalogAccountServices(deleting, principal, config).DeleteAsync();
        await pause.Reached.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Task write;
        try
        {
            // This request already has a valid account claim but must wait for the account row lock.
            await using var writing = CreateContext();
            write = new Api.Endpoints.Collection.CollectionServices(writing, principal, config)
                .SaveAsync("artist", "shared-artist", new(true, true));
            pause.Resume.TrySetResult();
            await deletion.WaitAsync(TimeSpan.FromSeconds(10));
            await Assert.ThrowsAsync<Api.Exceptions.UnauthorizedException>(() => write.WaitAsync(TimeSpan.FromSeconds(10)));
        }
        finally { pause.Resume.TrySetResult(); }
        Assert.Empty(await seed.CollectionEntries.ToListAsync());
        Assert.Empty(await seed.Users.ToListAsync());
        Assert.Single(await seed.Artists.ToListAsync());
    }

    private sealed class PauseUserDeletion : DbCommandInterceptor
    {
        public TaskCompletionSource Reached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Resume { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.StartsWith("DELETE FROM \"User\""))
            {
                Reached.TrySetResult();
                await Resume.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
            }
            return result;
        }
    }

    private sealed class PauseFirstProvision : SaveChangesInterceptor
    {
        public TaskCompletionSource Reached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Resume { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            Reached.TrySetResult();
            await Resume.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
            return result;
        }
    }

    private sealed class RejectUserDeletion : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.StartsWith("DELETE FROM \"User\"")) throw new InvalidOperationException("Injected deletion failure");
            return ValueTask.FromResult(result);
        }
    }
}
