using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Prestige.Api.Configuration;

namespace Prestige.Api.Auth;

// These compatibility routes predate friend consent. Only the signed-in owner may use them.
public sealed class CatalogOwnerOnlyAttribute : Attribute, IResourceFilter
{
    public void OnResourceExecuting(ResourceExecutingContext context)
    {
        var config = context.HttpContext.RequestServices.GetRequiredService<IConfiguration>();
        if (!RuntimeConfiguration.IsCatalog(config) || RuntimeConfiguration.IsLocalDemo(config)) return;
        var id = context.RouteData.Values["userId"] as string ?? context.RouteData.Values["id"] as string;
        if (id == null || id != CurrentAccount.GetUserId(context.HttpContext.User, config))
            context.Result = new NotFoundResult();
    }

    public void OnResourceExecuted(ResourceExecutedContext context) { }
}
