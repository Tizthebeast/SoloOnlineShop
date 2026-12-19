namespace ShopSite.Models;

public static class Roles
{
    public const string Customer = "customer";
    public const string Manager = "manager";
}

public sealed class AppUser
{
    public int Id { get; set; }
    public string Email { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string Role { get; set; } = Roles.Customer;
    public string Name { get; set; } = "";
    public string Phone { get; set; } = "";
    /// <summary>Only set for managers. Stored for future use; not enforced yet.</summary>
    public int? AccessLevel { get; set; }
}
