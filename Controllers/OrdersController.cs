using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShopSite.Data;
using ShopSite.Models;

namespace ShopSite.Controllers;

/// <summary>"My orders": the customer's own orders and their status. Customers only.</summary>
[Authorize(Policy = "CustomerOnly")]
public sealed class OrdersController(ShopRepository repository, OrderRepository orders) : ShopControllerBase(repository)
{
    public async Task<IActionResult> Index() =>
        View(await orders.GetOrdersForCustomerAsync(CurrentUserId!.Value));

    // A customer may cancel only while the order is still "Placed" (rule lives in OrderWorkflow).
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int orderId)
    {
        try
        {
            await orders.MoveOrderAsync(orderId, OrderStatus.Cancelled, byManager: false, customerId: CurrentUserId);
            TempData["Success"] = $"Order #{orderId} was cancelled.";
        }
        catch (InvalidOperationException ex) { TempData["Error"] = ex.Message; }
        return RedirectToAction(nameof(Index));
    }
}
