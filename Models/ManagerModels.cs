using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace ShopSite.Models;

public sealed record Option(int Id, string Name);

public sealed record NewProduct(
    int CategoryId, int BrandId, string Name, string Description,
    decimal Price, int Stock, string ImageUrl);

public sealed class DashboardViewModel
{
    /// <summary>One of the order statuses, or "All".</summary>
    public string Filter { get; set; } = OrderStatus.Placed;
    public IReadOnlyDictionary<string, int> Counts { get; set; } = new Dictionary<string, int>();
    public IReadOnlyList<OrderSummary> Orders { get; set; } = [];
    public int TotalOrders => Counts.Values.Sum();
}

public sealed class ProductFormViewModel
{
    [Required(ErrorMessage = "Please enter a name."), StringLength(160, MinimumLength = 2)]
    public string Name { get; set; } = "";

    [Required(ErrorMessage = "Please enter a description."), StringLength(2000)]
    public string Description { get; set; } = "";

    [Range(0.01, 1000000, ErrorMessage = "Enter a price greater than 0.")]
    public decimal Price { get; set; }

    [Range(0, 100000, ErrorMessage = "Stock must be between 0 and 100000.")]
    public int Stock { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Choose a category.")]
    public int CategoryId { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Choose a brand.")]
    public int BrandId { get; set; }

    public IFormFile? Image { get; set; }

    [BindNever, ValidateNever]
    public IReadOnlyList<Option> Categories { get; set; } = [];

    [BindNever, ValidateNever]
    public IReadOnlyList<Option> Brands { get; set; } = [];
}
