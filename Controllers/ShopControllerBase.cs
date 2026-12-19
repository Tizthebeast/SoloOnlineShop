using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using ShopSite.Data;
using ShopSite.Security;

namespace ShopSite.Controllers;

/// <summary>Base for every customer-side (shop) controller: guests and customers only, never managers.</summary>
[CustomerSide]
public abstract class ShopControllerBase(ShopRepository repository) : Controller
{
    protected ShopRepository Repository { get; } = repository;

    /// <summary>Id of the logged-in user, or null for guests.</summary>
    protected int? CurrentUserId =>
        int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    /// <summary>
    /// The cart of this browser session. If the session was lost but the customer is still logged in,
    /// their most recent cart is picked up again instead of silently starting an empty one.
    /// </summary>
    protected async Task<Guid> GetCartIdAsync()
    {
        if (Guid.TryParse(HttpContext.Session.GetString("CartId"), out var existing)) return existing;

        Guid? cartId = null;
        if (CurrentUserId is int userId)
            cartId = await Repository.FindLatestCartIdAsync(userId);

        var resolved = cartId ?? Guid.NewGuid();
        HttpContext.Session.SetString("CartId", resolved.ToString());
        return resolved;
    }
}
