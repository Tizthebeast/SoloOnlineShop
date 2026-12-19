using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShopSite.Data;
using ShopSite.Models;

namespace ShopSite.Controllers;

/// <summary>The administrator side: order dashboard and "add product". Managers only.</summary>
[Authorize(Policy = "ManagerOnly")]
public sealed class ManagerController(
    OrderRepository orders, ShopRepository shop, IWebHostEnvironment environment) : Controller
{
    private const long MaxImageBytes = 2 * 1024 * 1024;
    private const string PlaceholderImage = "/images/placeholder.svg";

    public async Task<IActionResult> Dashboard(string? status)
    {
        // Default view is the work queue: orders waiting for a decision.
        var filter = OrderStatus.All.Contains(status ?? "") || status == "All" ? status! : OrderStatus.Placed;
        var model = new DashboardViewModel
        {
            Filter = filter,
            Counts = await orders.GetOrderCountsAsync(),
            Orders = await orders.GetOrdersForManagerAsync(filter == "All" ? null : filter)
        };
        return View(model);
    }

    // A manager can only confirm, deliver or cancel a whole order. Items are never edited.
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateOrder(int orderId, string decision, string? filter)
    {
        var target = OrderWorkflow.StatusForDecision(decision);
        if (target is null) return BadRequest();
        try
        {
            await orders.MoveOrderAsync(orderId, target, byManager: true, customerId: null);
            TempData["Success"] = $"Order #{orderId} is now {target.ToLowerInvariant()}.";
        }
        catch (InvalidOperationException ex) { TempData["Error"] = ex.Message; }
        return RedirectToAction(nameof(Dashboard), new { status = filter });
    }

    [HttpGet]
    public async Task<IActionResult> AddProduct() => View(await WithOptionsAsync(new ProductFormViewModel()));

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(3 * 1024 * 1024)]
    public async Task<IActionResult> AddProduct(ProductFormViewModel model)
    {
        var categories = await shop.GetCategoryOptionsAsync();
        var brands = await shop.GetBrandOptionsAsync();
        if (!categories.Any(option => option.Id == model.CategoryId))
            ModelState.AddModelError(nameof(model.CategoryId), "Choose a category from the list.");
        if (!brands.Any(option => option.Id == model.BrandId))
            ModelState.AddModelError(nameof(model.BrandId), "Choose a brand from the list.");

        string? imageExtension = null;
        if (model.Image is { Length: > 0 })
        {
            if (model.Image.Length > MaxImageBytes)
                ModelState.AddModelError(nameof(model.Image), "The image must be 2 MB or smaller.");
            else
            {
                imageExtension = await DetectImageExtensionAsync(model.Image);
                if (imageExtension is null)
                    ModelState.AddModelError(nameof(model.Image), "Only JPG, PNG or WebP images are allowed.");
            }
        }

        if (!ModelState.IsValid)
        {
            model.Categories = categories;
            model.Brands = brands;
            return View(model);
        }

        var imageUrl = PlaceholderImage;
        string? savedPath = null;
        if (imageExtension is not null)
        {
            var uploads = Path.Combine(environment.WebRootPath, "images", "uploads");
            Directory.CreateDirectory(uploads);
            var fileName = $"{Guid.NewGuid():N}{imageExtension}"; // never use the uploaded file name
            savedPath = Path.Combine(uploads, fileName);
            await using (var target = System.IO.File.Create(savedPath))
                await model.Image!.CopyToAsync(target);
            imageUrl = $"/images/uploads/{fileName}";
        }

        try
        {
            await shop.AddProductAsync(new NewProduct(
                model.CategoryId, model.BrandId, model.Name, model.Description,
                Math.Round(model.Price, 2), model.Stock, imageUrl));
        }
        catch
        {
            if (savedPath is not null) System.IO.File.Delete(savedPath); // do not leave orphan files behind
            throw;
        }

        TempData["Success"] = $"\"{model.Name.Trim()}\" was added to the shop.";
        return RedirectToAction(nameof(AddProduct));
    }

    private async Task<ProductFormViewModel> WithOptionsAsync(ProductFormViewModel model)
    {
        model.Categories = await shop.GetCategoryOptionsAsync();
        model.Brands = await shop.GetBrandOptionsAsync();
        return model;
    }

    // Checks the real file signature, not the file name or the browser-supplied content type.
    private static async Task<string?> DetectImageExtensionAsync(IFormFile file)
    {
        var header = new byte[12];
        await using var stream = file.OpenReadStream();
        var read = await stream.ReadAtLeastAsync(header.AsMemory(), header.Length, throwOnEndOfStream: false);
        if (read < header.Length) return null;
        if (header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF) return ".jpg";
        if (header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47) return ".png";
        if (header[0] == 0x52 && header[1] == 0x49 && header[2] == 0x46 && header[3] == 0x46 &&
            header[8] == 0x57 && header[9] == 0x45 && header[10] == 0x42 && header[11] == 0x50) return ".webp";
        return null;
    }
}
