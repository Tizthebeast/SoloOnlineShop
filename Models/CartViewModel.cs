namespace ShopSite.Models;

public sealed class CartViewModel
{
    public IReadOnlyList<CartLine> Items { get; set; } = [];
    public decimal Total => Items.Sum(item => item.LineTotal);
    public int Quantity => Items.Sum(item => item.Quantity);
}
