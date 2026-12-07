using System.Security.Cryptography;
using System.Text;
using ShopEase.BasketService.Services;
using ShopEase.Contracts.Basket;
using ShopEase.Models;
using ShopEase.Services;
using ShopEase.Services.Interfaces;
using ShopEase.Services.Results;

var builder = WebApplication.CreateBuilder(args);

if (string.Equals(
        builder.Configuration["BasketStorage:Provider"],
        "Redis",
        StringComparison.OrdinalIgnoreCase))
{
    builder.Services.AddStackExchangeRedisCache(options =>
    {
        options.Configuration = builder.Configuration["BasketStorage:RedisConnection"]
            ?? throw new InvalidOperationException(
                "The Redis connection is not configured.");
        options.InstanceName = builder.Configuration["BasketStorage:RedisInstanceName"];
    });
}
else
{
    builder.Services.AddDistributedMemoryCache();
}

var catalogBaseUrl = builder.Configuration["Services:Catalog:BaseUrl"]
    ?? throw new InvalidOperationException(
        "The Catalog service base URL is not configured.");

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
builder.Services.AddSingleton<BasketStore>();
builder.Services.AddHealthChecks();

var app = builder.Build();

app.UseExceptionHandler(exceptionHandlerApp =>
    exceptionHandlerApp.Run(async context =>
    {
        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        await Results.Problem(
                title: "The basket request could not be completed.",
                statusCode: StatusCodes.Status500InternalServerError)
            .ExecuteAsync(context);
    }));

app.MapHealthChecks("/health");

var baskets = app.MapGroup("/api/baskets");

baskets.MapGet("/{basketId}", async (
    string basketId,
    HttpRequest request,
    IConfiguration configuration,
    BasketStore store) =>
{
    if (!HasValidApiKey(request, configuration))
    {
        return Results.Unauthorized();
    }

    if (!IsValidBasketId(basketId))
    {
        return Results.BadRequest();
    }

    return Results.Ok(await store.GetAsync(basketId));
});

baskets.MapPut("/{basketId}/legacy-session", async (
    string basketId,
    List<CartItem> legacyItems,
    HttpRequest request,
    IConfiguration configuration,
    BasketStore store) =>
{
    if (!HasValidApiKey(request, configuration))
    {
        return Results.Unauthorized();
    }

    if (!IsValidBasketId(basketId) ||
        legacyItems.Count > 100 ||
        legacyItems.Any(item => item.ProductId <= 0 || item.Quantity <= 0))
    {
        return Results.BadRequest();
    }

    var normalizedItems = legacyItems
        .GroupBy(item => item.ProductId)
        .Select(group =>
        {
            var item = group.Last();
            return new CartItem
            {
                ProductId = item.ProductId,
                ProductName = item.ProductName,
                ImageUrl = item.ImageUrl,
                Price = item.Price,
                Quantity = group.Sum(candidate => candidate.Quantity)
            };
        })
        .ToList();

    await store.ReplaceAsync(basketId, normalizedItems);
    return Results.Ok(normalizedItems);
});

baskets.MapPost("/{basketId}/items", async (
    string basketId,
    BasketQuantityRequest command,
    HttpRequest request,
    IConfiguration configuration,
    BasketStore store,
    IProductService products) =>
{
    if (!HasValidApiKey(request, configuration))
    {
        return Results.Unauthorized();
    }

    if (!IsValidBasketId(basketId))
    {
        return Results.BadRequest();
    }

    var product = await products.GetActiveByIdAsync(command.ProductId);
    if (product is null || product.StockQuantity <= 0)
    {
        return Results.Ok(CartOperationResult.Failure(
            "The selected product is unavailable."));
    }

    var quantity = Math.Max(1, command.Quantity);
    var result = await store.MutateAsync(basketId, items =>
    {
        var existing = items.FirstOrDefault(item =>
            item.ProductId == command.ProductId);

        if (existing is null)
        {
            items.Add(ToCartItem(product, Math.Min(
                quantity,
                product.StockQuantity)));
        }
        else
        {
            UpdateCartItem(
                existing,
                product,
                Math.Min(existing.Quantity + quantity, product.StockQuantity));
        }

        return (CartOperationResult.Success(
            $"{product.Name} added to cart."), true);
    });

    return Results.Ok(result);
});

baskets.MapPut("/{basketId}/items/{productId:int}", async (
    string basketId,
    int productId,
    BasketQuantityRequest command,
    HttpRequest request,
    IConfiguration configuration,
    BasketStore store,
    IProductService products) =>
{
    if (!HasValidApiKey(request, configuration))
    {
        return Results.Unauthorized();
    }

    if (!IsValidBasketId(basketId) || productId != command.ProductId)
    {
        return Results.BadRequest();
    }

    Product? product = null;
    if (command.Quantity > 0)
    {
        product = await products.GetActiveByIdAsync(productId);
        if (product is null || product.StockQuantity <= 0)
        {
            return Results.Ok(CartOperationResult.Failure(
                "The selected product is unavailable."));
        }
    }

    var result = await store.MutateAsync(basketId, items =>
    {
        var item = items.FirstOrDefault(candidate =>
            candidate.ProductId == productId);

        if (item is null)
        {
            return (CartOperationResult.Failure(
                "The selected cart item could not be found."), false);
        }

        if (command.Quantity <= 0)
        {
            items.Remove(item);
        }
        else
        {
            UpdateCartItem(
                item,
                product!,
                Math.Min(command.Quantity, product!.StockQuantity));
        }

        return (CartOperationResult.Success("Cart updated."), true);
    });

    return Results.Ok(result);
});

baskets.MapDelete("/{basketId}/items/{productId:int}", async (
    string basketId,
    int productId,
    HttpRequest request,
    IConfiguration configuration,
    BasketStore store) =>
{
    if (!HasValidApiKey(request, configuration))
    {
        return Results.Unauthorized();
    }

    if (!IsValidBasketId(basketId))
    {
        return Results.BadRequest();
    }

    await store.MutateAsync(basketId, items =>
    {
        items.RemoveAll(item => item.ProductId == productId);
        return (true, true);
    });

    return Results.NoContent();
});

baskets.MapDelete("/{basketId}", async (
    string basketId,
    HttpRequest request,
    IConfiguration configuration,
    BasketStore store) =>
{
    if (!HasValidApiKey(request, configuration))
    {
        return Results.Unauthorized();
    }

    if (!IsValidBasketId(basketId))
    {
        return Results.BadRequest();
    }

    await store.ClearAsync(basketId);
    return Results.NoContent();
});

app.Run();

static CartItem ToCartItem(Product product, int quantity) => new()
{
    ProductId = product.Id,
    ProductName = product.Name,
    ImageUrl = product.ImageUrl,
    Price = product.Price,
    Quantity = quantity
};

static void UpdateCartItem(CartItem item, Product product, int quantity)
{
    item.ProductName = product.Name;
    item.ImageUrl = product.ImageUrl;
    item.Price = product.Price;
    item.Quantity = quantity;
}

static bool IsValidBasketId(string basketId) =>
    !string.IsNullOrWhiteSpace(basketId) &&
    basketId.Length <= 100 &&
    basketId.All(character => char.IsLetterOrDigit(character) ||
        character is '-' or '_');

static bool HasValidApiKey(HttpRequest request, IConfiguration configuration)
{
    var configuredKey = configuration["BasketApi:ApiKey"];
    if (string.IsNullOrWhiteSpace(configuredKey) ||
        !request.Headers.TryGetValue("X-Internal-Api-Key", out var suppliedKey))
    {
        return false;
    }

    var expectedBytes = Encoding.UTF8.GetBytes(configuredKey);
    var suppliedBytes = Encoding.UTF8.GetBytes(suppliedKey.ToString());

    return expectedBytes.Length == suppliedBytes.Length &&
           CryptographicOperations.FixedTimeEquals(expectedBytes, suppliedBytes);
}

public partial class Program;
