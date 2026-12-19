using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShopSite.Data;
using ShopSite.Models;

namespace ShopSite.Controllers;

public sealed class CartController(ShopRepository repository, UserRepository users) : ShopControllerBase(repository)
{
    public async Task<IActionResult> Index()
    {
        var cartId = await GetCartIdAsync();
        ViewBag.CartCount = await Repository.GetCartCountAsync(cartId);
        return View(await Repository.GetCartAsync(cartId));
    }

    // Guests may fill a cart; login is only required at checkout.
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Add(int productId, string? returnUrl)
    {
        try
        {
            await Repository.AddToCartAsync(await GetCartIdAsync(), productId, CurrentUserId);
            TempData["Success"] = "Product added to your cart. One unit of stock has been reserved.";
        }
        catch (InvalidOperationException ex) { TempData["Error"] = ex.Message; }
        return LocalRedirect(string.IsNullOrWhiteSpace(returnUrl) ? Url.Action("Index", "Home")! : returnUrl);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Remove(int productId)
    {
        await Repository.RemoveOneFromCartAsync(await GetCartIdAsync(), productId);
        TempData["Success"] = "One unit removed from your cart and returned to stock.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    [Authorize(Policy = "CustomerOnly")]
    public async Task<IActionResult> Checkout()
    {
        var cart = await Repository.GetCartAsync(await GetCartIdAsync());
        if (cart.Items.Count == 0)
        {
            TempData["Error"] = "Your cart is empty.";
            return RedirectToAction(nameof(Index));
        }
        var (phone, address) = await users.GetCheckoutDefaultsAsync(CurrentUserId!.Value);
        return View(new CheckoutViewModel { Cart = cart, Phone = phone, Address = address });
    }

    [HttpPost]
    [Authorize(Policy = "CustomerOnly")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Checkout(CheckoutViewModel model)
    {
        var cartId = await GetCartIdAsync();
        if (!ModelState.IsValid)
        {
            model.Cart = await Repository.GetCartAsync(cartId);
            return View(model);
        }
        try
        {
            var orderId = await Repository.CheckoutAsync(cartId, CurrentUserId!.Value, model.Phone.Trim(), model.Address.Trim());
            TempData["Success"] = $"Order #{orderId} placed. You can follow its status here.";
            return RedirectToAction("Index", "Orders");
        }
        catch (InvalidOperationException ex)
        {
            TempData["Error"] = ex.Message;
            return RedirectToAction(nameof(Index));
        }
    }
}
