using System.ComponentModel.DataAnnotations;

namespace ShopSite.Models;

public sealed class RegisterViewModel
{
    [Required(ErrorMessage = "Please enter your name."), StringLength(100, MinimumLength = 2)]
    public string Name { get; set; } = "";

    [Required(ErrorMessage = "Please enter your email."), EmailAddress, StringLength(254)]
    public string Email { get; set; } = "";

    [Required(ErrorMessage = "Please enter your phone number."),
     RegularExpression(@"^[0-9+()\-\s]{6,30}$", ErrorMessage = "Enter a valid phone number.")]
    public string Phone { get; set; } = "";

    [Required(ErrorMessage = "Please choose a password."),
     StringLength(100, MinimumLength = 8, ErrorMessage = "The password must be at least 8 characters.")]
    public string Password { get; set; } = "";

    [Required(ErrorMessage = "Please repeat the password."),
     Compare(nameof(Password), ErrorMessage = "The passwords do not match.")]
    public string ConfirmPassword { get; set; } = "";

    public string? ReturnUrl { get; set; }
}

public sealed class LoginViewModel
{
    [Required(ErrorMessage = "Please enter your email."), EmailAddress]
    public string Email { get; set; } = "";

    [Required(ErrorMessage = "Please enter your password.")]
    public string Password { get; set; } = "";

    public string? ReturnUrl { get; set; }
}
