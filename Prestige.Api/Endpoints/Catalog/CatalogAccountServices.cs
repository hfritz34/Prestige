using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Prestige.Api.Auth;
using Prestige.Api.Data;

namespace Prestige.Api.Endpoints.Catalog;

public sealed class CatalogAccountServices(PrestigeContext db, ClaimsPrincipal principal, IConfiguration configuration)
{
    public async Task DeleteAsync(CancellationToken cancellationToken = default)
    {
        var userId = CurrentAccount.GetUserId(principal, configuration)
            ?? throw new Exceptions.UnauthorizedException(401, "An authenticated account is required.");
        if (!db.Database.IsNpgsql() && !db.Database.IsSqlite())
            throw new Exceptions.ArgumentException(409, "Account deletion requires a migrated catalog deployment.");

        await using var transaction = await AccountWriteTransaction.BeginAsync(db, userId, cancellationToken);
        // Both relationship directions restrict deletion of a user. All other owned rows cascade.
        await db.Friendships.Where(f => f.UserId == userId || f.FriendId == userId)
            .ExecuteDeleteAsync(cancellationToken);
        await db.Users.Where(u => u.Id == userId).ExecuteDeleteAsync(cancellationToken);
        // UserIdentity survives with a null UserId. Its unique issuer/subject key also prevents
        // a racing first-login request from reprovisioning the deleted account.
        await transaction.CommitAsync(cancellationToken);
    }
}
