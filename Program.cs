using System.Globalization;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Npgsql;
using ShopSite.Data;
using ShopSite.Models;

// Prices are shown and parsed the same way on every server, whatever its regional settings.
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;

var builder = WebApplication.CreateBuilder(args);

// Every POST must carry an anti-forgery token (login, logout, register, manager actions, cart...).
builder.Services.AddControllersWithViews(options =>
    options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()));

builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(options =>
{
    options.Cookie.Name = ".ShopSite.Session";
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
    options.IdleTimeout = TimeSpan.FromDays(7);
});

// Authentication: a signed, HttpOnly cookie. Roles ("customer" / "manager") travel inside it as claims.
builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = ".ShopSite.Auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.LoginPath = "/Account/Login";
        options.AccessDeniedPath = "/Account/AccessDenied";
        options.ExpireTimeSpan = TimeSpan.FromDays(7);
        options.SlidingExpiration = true;
    });

// Authorization: the shop's equivalent of Odoo's ir.model.access.csv. Who may see what is decided here.
builder.Services.AddAuthorizationBuilder()
    .AddPolicy("CustomerOnly", policy => policy.RequireRole(Roles.Customer))
    .AddPolicy("ManagerOnly", policy => policy.RequireRole(Roles.Manager));

builder.Services.AddSingleton<IPasswordHasher<AppUser>, PasswordHasher<AppUser>>();

var connectionString = builder.Configuration.GetConnectionString("ShopDb")
    ?? throw new InvalidOperationException("Connection string 'ShopDb' is missing.");
builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));
builder.Services.AddScoped<ShopRepository>();
builder.Services.AddScoped<UserRepository>();
builder.Services.AddScoped<OrderRepository>();

var app = builder.Build();

// Create the first manager once, from configuration (managers cannot register through the website).
using (var scope = app.Services.CreateScope())
{
    var seedEmail = app.Configuration["ManagerSeed:Email"];
    var seedPassword = app.Configuration["ManagerSeed:Password"];
    var seedName = app.Configuration["ManagerSeed:Name"] ?? "Administrator";

    if (string.IsNullOrWhiteSpace(seedEmail) || string.IsNullOrWhiteSpace(seedPassword) || seedPassword == "CHANGE_ME")
    {
        app.Logger.LogWarning("No manager seeded: set ManagerSeed:Email and ManagerSeed:Password to create the first manager.");
    }
    else
    {
        try
        {
            var users = scope.ServiceProvider.GetRequiredService<UserRepository>();
            var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<AppUser>>();
            if (await users.EnsureManagerAsync(seedEmail, seedPassword, seedName, hasher))
                app.Logger.LogInformation("First manager created: {Email}", seedEmail);
        }
        catch (Exception ex)
        {
            app.Logger.LogError(ex, "Could not create the first manager. Has database/002-auth.sql been applied?");
        }
    }
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();
app.UseSession();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();
