using Microsoft.AspNetCore.Mvc;
using ShopSite.Data;

namespace ShopSite.Controllers;

public sealed class CartController(ShopRepository repository) : Controller
{
    public async Task<IActionResult> Index()
    {
        var cartId = GetCartId();
        ViewBag.CartCount = await repository.GetCartCountAsync(cartId);
        return View(await repository.GetCartAsync(cartId));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Add(int productId, string? returnUrl)
    {
        try
        {
            await repository.AddToCartAsync(GetCartId(), productId);
            TempData["Success"] = "Product added to your cart. One unit of stock has been reserved.";
        }
        catch (InvalidOperationException ex) { TempData["Error"] = ex.Message; }
        return LocalRedirect(string.IsNullOrWhiteSpace(returnUrl) ? Url.Action("Index", "Home")! : returnUrl);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Remove(int productId)
    {
        await repository.RemoveOneFromCartAsync(GetCartId(), productId);
        TempData["Success"] = "One unit removed from your cart and returned to stock.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Checkout()
    {
        try
        {
            var orderId = await repository.CheckoutAsync(GetCartId());
            TempData["Success"] = $"Demo checkout complete. Your order number is #{orderId}. No payment was taken.";
        }
        catch (InvalidOperationException ex) { TempData["Error"] = ex.Message; }
        return RedirectToAction(nameof(Index));
    }

    private Guid GetCartId()
    {
        var existing = HttpContext.Session.GetString("CartId");
        if (Guid.TryParse(existing, out var cartId)) return cartId;
        cartId = Guid.NewGuid();
        HttpContext.Session.SetString("CartId", cartId.ToString());
        return cartId;
    }
}
