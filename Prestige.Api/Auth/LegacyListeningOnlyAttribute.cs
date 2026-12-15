using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Prestige.Api.Configuration;

namespace Prestige.Api.Auth;

// Reject provider and ingestion requests before binding a bulk request or creating the controller.
public sealed class LegacyListeningOnlyAttribute : Attribute, IResourceFilter
{
    public void OnResourceExecuting(ResourceExecutingContext context)
    {
        var config = context.HttpContext.RequestServices.GetRequiredService<IConfiguration>();
        if (RuntimeConfiguration.IsCatalog(config) && !RuntimeConfiguration.IsLocalDemo(config))
            context.Result = new ConflictObjectResult(new { message = "Listening integration is disabled in Catalog mode." });
    }

    public void OnResourceExecuted(ResourceExecutedContext context) { }
}
