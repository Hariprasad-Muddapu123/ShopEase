using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using ShopEase.Contracts.Customer;
using ShopEase.CustomerService.Data;
using ShopEase.CustomerService.Services;
using ShopEase.Data;
using ShopEase.Services;
using ShopEase.Services.Interfaces;

var builder = WebApplication.CreateBuilder(args);
builder.Logging.ClearProviders();
builder.Logging.AddConsole();

var customerConnection = ResolveSqliteConnectionString(
    builder.Configuration.GetConnectionString("CustomerConnection")
        ?? throw new InvalidOperationException("The Customer database is not configured."),
    builder.Environment.ContentRootPath);
var legacyConnection = ResolveSqliteConnectionString(
    builder.Configuration.GetConnectionString("LegacyCustomerConnection")
        ?? throw new InvalidOperationException("The legacy Customer database is not configured."),
    builder.Environment.ContentRootPath);

builder.Services.AddDbContext<CustomerDbContext>(options => options.UseSqlite(customerConnection));
builder.Services.AddScoped<CustomerStore>();
builder.Services.AddHealthChecks();
var catalogUrl = builder.Configuration["Services:Catalog:BaseUrl"]
    ?? throw new InvalidOperationException("The Catalog service base URL is not configured.");
builder.Services.AddHttpClient<IProductService, CatalogProductService>(client =>
{
    client.BaseAddress = new Uri(catalogUrl);
    client.Timeout = TimeSpan.FromSeconds(10);
    var apiKey = builder.Configuration["Services:Catalog:ApiKey"];
    if (!string.IsNullOrWhiteSpace(apiKey))
    {
        client.DefaultRequestHeaders.Add("X-Internal-Api-Key", apiKey);
    }
});

var app = builder.Build();
app.UseExceptionHandler(handler => handler.Run(async context =>
{
    context.Response.StatusCode = StatusCodes.Status500InternalServerError;
    await Results.Problem(title: "The customer request could not be completed.", statusCode: 500)
        .ExecuteAsync(context);
}));
app.MapHealthChecks("/health");
var customers = app.MapGroup("/api/customers").AddEndpointFilter(async (context, next) =>
    HasValidApiKey(context.HttpContext.Request, context.HttpContext.RequestServices.GetRequiredService<IConfiguration>())
        ? await next(context) : Results.Unauthorized());

customers.MapGet("/{userId}/profile", async (string userId, CustomerStore store) =>
{
    var profile = await store.GetProfileAsync(userId);
    return profile is null ? Results.NotFound() : Results.Ok(profile);
});
customers.MapPut("/{userId}/profile", async (
    string userId, CustomerProfileSyncRequest request, CustomerStore store) =>
    userId != request.UserId ? Results.BadRequest() : Results.Ok(await store.SyncProfileAsync(request)));
customers.MapGet("/{userId}/checkout-defaults", async (string userId, CustomerStore store) =>
{
    var checkout = await store.GetCheckoutDefaultsAsync(userId);
    return checkout is null ? Results.NotFound() : Results.Ok(checkout);
});
customers.MapGet("/{userId}/addresses", async (string userId, CustomerStore store) =>
    Results.Ok(await store.GetAddressesAsync(userId)));
customers.MapGet("/{userId}/addresses/{id:int}", async (string userId, int id, CustomerStore store) =>
{
    var address = await store.GetAddressAsync(id, userId);
    return address is null ? Results.NotFound() : Results.Ok(address);
});
customers.MapPost("/{userId}/addresses", async (
    string userId, SaveAddressRequest request, CustomerStore store) =>
    userId != request.UserId ? Results.BadRequest() : Results.Ok(await store.SaveAddressAsync(request)));
customers.MapPut("/{userId}/addresses/{id:int}/default", async (string userId, int id, CustomerStore store) =>
    Results.Ok(await store.SetDefaultAddressAsync(id, userId)));
customers.MapDelete("/{userId}/addresses/{id:int}", async (string userId, int id, CustomerStore store) =>
    Results.Ok(await store.DeleteAddressAsync(id, userId)));
customers.MapGet("/{userId}/wishlist", async (string userId, CustomerStore store) =>
    Results.Ok(await store.GetWishlistAsync(userId)));
customers.MapGet("/{userId}/wishlist/{productId:int}", async (string userId, int productId, CustomerStore store) =>
    Results.Ok(await store.IsWishlistedAsync(productId, userId)));
customers.MapPost("/{userId}/wishlist", async (
    string userId, CustomerWishlistRequest request, CustomerStore store) =>
    userId != request.UserId ? Results.BadRequest() : Results.Ok(await store.AddWishlistAsync(request)));
customers.MapDelete("/{userId}/wishlist/{productId:int}", async (string userId, int productId, CustomerStore store) =>
    Results.Ok(await store.RemoveWishlistAsync(new CustomerWishlistRequest(userId, productId))));

using (var scope = app.Services.CreateScope())
{
    var context = scope.ServiceProvider.GetRequiredService<CustomerDbContext>();
    await SqliteServiceMigrations.ApplyAsync(context);
    await CustomerDataMigrator.CopyLegacyDataAsync(context, legacyConnection, app.Logger);
}
app.Run();

static string ResolveSqliteConnectionString(string value, string contentRoot)
{
    var connection = new SqliteConnectionStringBuilder(value);
    if (!Path.IsPathRooted(connection.DataSource) && connection.DataSource != ":memory:")
    {
        connection.DataSource = Path.GetFullPath(Path.Combine(contentRoot, connection.DataSource));
    }
    return connection.ConnectionString;
}

static bool HasValidApiKey(HttpRequest request, IConfiguration configuration)
{
    var configured = configuration["CustomerApi:ApiKey"];
    if (string.IsNullOrWhiteSpace(configured) ||
        !request.Headers.TryGetValue("X-Internal-Api-Key", out var supplied))
    {
        return false;
    }
    var expectedBytes = Encoding.UTF8.GetBytes(configured);
    var suppliedBytes = Encoding.UTF8.GetBytes(supplied.ToString());
    return expectedBytes.Length == suppliedBytes.Length &&
        CryptographicOperations.FixedTimeEquals(expectedBytes, suppliedBytes);
}

public partial class Program;
