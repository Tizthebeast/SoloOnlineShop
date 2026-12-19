using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace ShopSite.Models;

public sealed class OrderItemLine
{
    public string ProductName { get; set; } = "";
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal LineTotal => UnitPrice * Quantity;
}

public sealed class OrderSummary
{
    public int Id { get; set; }
    public string Status { get; set; } = "";
    public decimal Total { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public string DeliveryAddress { get; set; } = "";
    public string Phone { get; set; } = "";
    public string CustomerName { get; set; } = "";
    public string CustomerEmail { get; set; } = "";
    public List<OrderItemLine> Items { get; set; } = [];
}

public sealed class CheckoutViewModel
{
    [BindNever, ValidateNever]
    public CartViewModel Cart { get; set; } = new();

    [Required(ErrorMessage = "Please enter a phone number."),
     RegularExpression(@"^[0-9+()\-\s]{6,30}$", ErrorMessage = "Enter a valid phone number.")]
    public string Phone { get; set; } = "";

    [Required(ErrorMessage = "Please enter a delivery address."),
     StringLength(500, MinimumLength = 5, ErrorMessage = "The address must be between 5 and 500 characters.")]
    public string Address { get; set; } = "";
}
