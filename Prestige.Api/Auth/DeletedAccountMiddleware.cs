using Prestige.Api.Configuration;

namespace Prestige.Api.Auth;

// Return a stable lifecycle response before any controller can act on a deleted login.
public sealed class DeletedAccountMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, IConfiguration configuration)
    {
        if (RuntimeConfiguration.IsCatalog(configuration) && !RuntimeConfiguration.IsLocalDemo(configuration)
            && CurrentAccount.IsDeleted(context.User))
        {
            context.Response.StatusCode = StatusCodes.Status410Gone;
            context.Response.Headers.CacheControl = "private, no-store";
            await context.Response.WriteAsJsonAsync(new { code = "account_deleted", message = "This Prestige account has been deleted." });
            return;
        }
        await next(context);
    }
}
