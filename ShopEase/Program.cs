using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ShopEase.Data;
using ShopEase.Middleware;
using ShopEase.Models;
using ShopEase.Repositories;
using ShopEase.Repositories.Interfaces;
using ShopEase.Services;
using ShopEase.Services.Interfaces;

var builder = WebApplication.CreateBuilder(args);

builder.Logging.ClearProviders();
builder.Logging.AddConsole();

builder.Services.AddControllersWithViews();

builder.Services.AddDbContext<ApplicationDbContext>(options => options.UseSqlite( builder.Configuration.GetConnectionString( "DefaultConnection")));
builder.Services.AddScoped<IUnitOfWorkContext>(services =>
    services.GetRequiredService<ApplicationDbContext>());
builder.Services.AddScoped<IOrderingDataContext>(services =>
    services.GetRequiredService<ApplicationDbContext>());
builder.Services.AddScoped<ICustomerDataContext>(services =>
    services.GetRequiredService<ApplicationDbContext>());
builder.Services.AddScoped<IOrderRepository, OrderRepository>();
builder.Services.AddScoped<ISavedAddressRepository, SavedAddressRepository>();
builder.Services.AddScoped<IProductReviewRepository, ProductReviewRepository>();
builder.Services.AddScoped<IWishlistRepository, WishlistRepository>();
builder.Services.AddScoped<IUnitOfWork, EfUnitOfWork>();

var useRemoteCatalog = builder.Configuration.GetValue<bool>(
    "Services:Catalog:UseRemote");

if (useRemoteCatalog)
{
    var catalogBaseUrl = builder.Configuration["Services:Catalog:BaseUrl"]
        ?? throw new InvalidOperationException("The Catalog service base URL is not configured.");

    builder.Services.AddHttpClient<IProductService, CatalogProductService>(client =>
    {
        client.BaseAddress = new Uri(catalogBaseUrl);
        client.Timeout = TimeSpan.FromSeconds(10);

        var apiKey = builder.Configuration["Services:Catalog:ApiKey"];
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            client.DefaultRequestHeaders.Add("X-Internal-Api-Key", apiKey);
        }
    });

    builder.Services.AddHttpClient<IInventoryService, CatalogInventoryService>(client =>
    {
        client.BaseAddress = new Uri(catalogBaseUrl);
        client.Timeout = TimeSpan.FromSeconds(10);

        var apiKey = builder.Configuration["Services:Catalog:ApiKey"];
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            client.DefaultRequestHeaders.Add("X-Internal-Api-Key", apiKey);
        }
    });
}
else
{
    builder.Services.AddScoped<ICatalogDataContext>(services =>
        services.GetRequiredService<ApplicationDbContext>());
    builder.Services.AddScoped<IProductRepository, ProductRepository>();
    builder.Services.AddScoped<IProductService, ProductService>();
    builder.Services.AddScoped<IInventoryService, InventoryService>();
}
var useRemoteOrdering = builder.Configuration.GetValue<bool>(
    "Services:Ordering:UseRemote");

if (useRemoteOrdering)
{
    var orderingBaseUrl = builder.Configuration["Services:Ordering:BaseUrl"]
        ?? throw new InvalidOperationException(
            "The Ordering service base URL is not configured.");
    builder.Services.AddHttpClient<IOrderService, RemoteOrderService>(client =>
    {
        client.BaseAddress = new Uri(orderingBaseUrl);
        client.Timeout = TimeSpan.FromSeconds(15);
        var apiKey = builder.Configuration["Services:Ordering:ApiKey"];
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            client.DefaultRequestHeaders.Add("X-Internal-Api-Key", apiKey);
        }
    });
}
else
{
    builder.Services.AddScoped<IOrderService, OrderService>();
}
var useRemoteBasket = builder.Configuration.GetValue<bool>(
    "Services:Basket:UseRemote");

if (useRemoteBasket)
{
    var basketBaseUrl = builder.Configuration["Services:Basket:BaseUrl"]
        ?? throw new InvalidOperationException(
            "The Basket service base URL is not configured.");

    builder.Services.AddHttpClient<ICartService, BasketCartService>(client =>
    {
        client.BaseAddress = new Uri(basketBaseUrl);
        client.Timeout = TimeSpan.FromSeconds(10);

        var apiKey = builder.Configuration["Services:Basket:ApiKey"];
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            client.DefaultRequestHeaders.Add("X-Internal-Api-Key", apiKey);
        }
    });
}
else
{
    builder.Services.AddScoped<ICartService, CartService>();
}
builder.Services.AddScoped<IUserRoleService, UserRoleService>();
builder.Services.AddScoped<IProductReviewService, ProductReviewService>();
var useRemoteCustomer = builder.Configuration.GetValue<bool>(
    "Services:Customer:UseRemote");
if (useRemoteCustomer)
{
    var customerBaseUrl = builder.Configuration["Services:Customer:BaseUrl"]
        ?? throw new InvalidOperationException("The Customer service base URL is not configured.");
    void ConfigureCustomerClient(HttpClient client)
    {
        client.BaseAddress = new Uri(customerBaseUrl);
        client.Timeout = TimeSpan.FromSeconds(10);
        var apiKey = builder.Configuration["Services:Customer:ApiKey"];
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            client.DefaultRequestHeaders.Add("X-Internal-Api-Key", apiKey);
        }
    }
    builder.Services.AddHttpClient<IProfileService, RemoteProfileService>(ConfigureCustomerClient);
    builder.Services.AddHttpClient<IWishlistService, RemoteWishlistService>(ConfigureCustomerClient);
}
else
{
    builder.Services.AddScoped<IProfileService, ProfileService>();
    builder.Services.AddScoped<IWishlistService, WishlistService>();
}
builder.Services.AddHttpContextAccessor();
builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
    {
        options.User.RequireUniqueEmail = true;

        options.Password.RequiredLength = 8;
        options.Password.RequireDigit = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireUppercase = true;
        options.Password.RequireNonAlphanumeric = true;

        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.AllowedForNewUsers = true;

        // Email delivery is not configured yet, so confirmation is not required.
        options.SignIn.RequireConfirmedAccount = false;
        options.SignIn.RequireConfirmedEmail = false;
    })
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddDefaultTokenProviders();

builder.Services.AddScoped<
    IUserClaimsPrincipalFactory<ApplicationUser>,
    ApplicationUserClaimsPrincipalFactory>();

builder.Services
    .AddAuthentication()
    .AddGoogle(options =>
    {
        options.ClientId =
            builder.Configuration["Authentication:Google:ClientId"]
            ?? throw new InvalidOperationException(
                "Google ClientId is not configured.");

        options.ClientSecret =
            builder.Configuration["Authentication:Google:ClientSecret"]
            ?? throw new InvalidOperationException(
                "Google ClientSecret is not configured.");

        options.SaveTokens = true;
    });

builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Account/Login";
    options.AccessDeniedPath = "/Account/AccessDenied";

    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;

    options.ExpireTimeSpan = TimeSpan.FromHours(2);
    options.SlidingExpiration = true;
});

builder.Services.AddDistributedMemoryCache();

builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromMinutes(30);
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
});

var app = builder.Build();

app.UseMiddleware<RequestLoggingMiddleware>();

// Send unexpected exceptions to one safe MVC error page in every environment.
// The original exception and its request ID are recorded by HomeController.
app.UseExceptionHandler("/Home/Error");

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();

app.UseSession();

// Authentication must come before authorization.
app.UseAuthentication();
app.UseAuthorization();
 
app.MapControllerRoute( name: "default", pattern: "{controller=Home}/{action=Index}/{id?}");

using (var scope = app.Services.CreateScope())
{
    var context = scope.ServiceProvider
        .GetRequiredService<ApplicationDbContext>();

    if (app.Environment.IsEnvironment("Testing"))
    {
        await context.Database.EnsureCreatedAsync();
    }
    else
    {
        await context.Database.MigrateAsync();
    }

    var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();

    await DbInitializer.SeedAsync(
        context,
        roleManager,
        seedProducts: !useRemoteCatalog);
}

app.Run();

public partial class Program
{
}
