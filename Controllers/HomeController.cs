using Microsoft.AspNetCore.Mvc;
using ShopSite.Data;
using ShopSite.Models;

namespace ShopSite.Controllers;

public sealed class HomeController(ShopRepository repository) : ShopControllerBase(repository)
{
    public async Task<IActionResult> Index(string? search, string? category, string? sort = "newest")
    {
        var cartId = await GetCartIdAsync();
        var model = new ShopIndexViewModel
        {
            Products = await Repository.SearchProductsAsync(search, category, sort),
            Categories = await Repository.GetCategoriesAsync(),
            Search = search,
            Category = category,
            Sort = sort ?? "newest",
            CartCount = await Repository.GetCartCountAsync(cartId)
        };
        return View(model);
    }

    public IActionResult Error() => View();
}
