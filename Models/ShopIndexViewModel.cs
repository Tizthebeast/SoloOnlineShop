namespace ShopSite.Models;

public sealed class ShopIndexViewModel
{
    public IReadOnlyList<Product> Products { get; set; } = [];
    public IReadOnlyList<string> Categories { get; set; } = [];
    public string? Search { get; set; }
    public string Sort { get; set; } = "newest";
    public string? Category { get; set; }
    public int CartCount { get; set; }
}
