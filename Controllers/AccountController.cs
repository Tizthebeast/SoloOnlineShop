using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using ShopSite.Data;
using ShopSite.Models;

namespace ShopSite.Controllers;

public sealed class AccountController(
    UserRepository users, ShopRepository shop, IPasswordHasher<AppUser> hasher) : Controller
{
    [HttpGet]
    public IActionResult Register(string? returnUrl = null) =>
        User.Identity?.IsAuthenticated == true
            ? RedirectToAction("Index", "Home")
            : View(new RegisterViewModel { ReturnUrl = returnUrl });

    // Only customers can register here. Managers are never created through the public site.
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(RegisterViewModel model)
    {
        if (!ModelState.IsValid) return View(model);

        var user = new AppUser
        {
            Email = model.Email.Trim(), Name = model.Name.Trim(),
            Phone = model.Phone.Trim(), Role = Roles.Customer
        };
        user.PasswordHash = hasher.HashPassword(user, model.Password);
        try
        {
            user.Id = await users.CreateUserAsync(user);
        }
        catch (InvalidOperationException ex)
        {
            ModelState.AddModelError(nameof(model.Email), ex.Message);
            return View(model);
        }

        await SignInUserAsync(user);
        await AttachSessionCartAsync(user.Id);
        return RedirectAfterLogin(user, model.ReturnUrl);
    }

    [HttpGet]
    public IActionResult Login(string? returnUrl = null) =>
        User.Identity?.IsAuthenticated == true
            ? RedirectToAction("Index", "Home")
            : View(new LoginViewModel { ReturnUrl = returnUrl });

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginViewModel model)
    {
        if (!ModelState.IsValid) return View(model);

        var user = await users.FindByEmailAsync(model.Email);
        // Same message for "no such email" and "wrong password": do not reveal which accounts exist.
        if (user is null ||
            hasher.VerifyHashedPassword(user, user.PasswordHash, model.Password) == PasswordVerificationResult.Failed)
        {
            ModelState.AddModelError(string.Empty, "Invalid email or password.");
            return View(model);
        }

        await SignInUserAsync(user);
        if (user.Role == Roles.Customer) await AttachSessionCartAsync(user.Id);
        return RedirectAfterLogin(user, model.ReturnUrl);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        HttpContext.Session.Clear(); // the next visitor of this browser starts with a fresh guest cart
        return RedirectToAction("Index", "Home");
    }

    public IActionResult AccessDenied() => View();

    private Task SignInUserAsync(AppUser user)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.Name),
            new(ClaimTypes.Email, user.Email),
            new(ClaimTypes.Role, user.Role)
        };
        if (user.AccessLevel is int level) claims.Add(new Claim("access_level", level.ToString()));
        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        return HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity));
    }

    // The guest cart of this browser becomes the customer's cart (older carts are merged into it).
    private async Task AttachSessionCartAsync(int userId)
    {
        if (!Guid.TryParse(HttpContext.Session.GetString("CartId"), out var cartId))
        {
            cartId = Guid.NewGuid();
            HttpContext.Session.SetString("CartId", cartId.ToString());
        }
        await shop.AttachCartToUserAsync(cartId, userId);
    }

    private IActionResult RedirectAfterLogin(AppUser user, string? returnUrl)
    {
        if (user.Role == Roles.Manager) return RedirectToAction("Dashboard", "Manager");
        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl)) return LocalRedirect(returnUrl);
        return RedirectToAction("Index", "Home");
    }
}
