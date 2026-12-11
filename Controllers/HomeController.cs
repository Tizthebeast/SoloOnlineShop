using Microsoft.AspNetCore.Mvc;
using ShopSite.Data;
using ShopSite.Models;

namespace ShopSite.Controllers;

public sealed class HomeController(ShopRepository repository) : Controller
{
    public async Task<IActionResult> Index(string? search, string? category, string? sort = "newest")
    {
        var cartId = GetCartId();
        var model = new ShopIndexViewModel
        {
            Products = await repository.SearchProductsAsync(search, category, sort),
            Categories = await repository.GetCategoriesAsync(),
            Search = search,
            Category = category,
            Sort = sort ?? "newest",
            CartCount = await repository.GetCartCountAsync(cartId)
        };
        return View(model);
    }

    public IActionResult Error() => View();

    private Guid GetCartId()
    {
        var existing = HttpContext.Session.GetString("CartId");
        if (Guid.TryParse(existing, out var cartId)) return cartId;
        cartId = Guid.NewGuid();
        HttpContext.Session.SetString("CartId", cartId.ToString());
        return cartId;
    }
}
