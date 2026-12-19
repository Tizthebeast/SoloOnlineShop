using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using ShopSite.Models;

namespace ShopSite.Security;

/// <summary>
/// Keeps managers out of the shop side: a logged-in manager who opens a shop page
/// (home, cart) is sent straight back to the manager dashboard.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class CustomerSideAttribute : ActionFilterAttribute
{
    public override void OnActionExecuting(ActionExecutingContext context)
    {
        var action = context.RouteData.Values["action"] as string;
        var isErrorPage = string.Equals(action, "Error", StringComparison.OrdinalIgnoreCase);
        if (!isErrorPage && context.HttpContext.User.IsInRole(Roles.Manager))
            context.Result = new RedirectToActionResult("Dashboard", "Manager", null);
    }
}
