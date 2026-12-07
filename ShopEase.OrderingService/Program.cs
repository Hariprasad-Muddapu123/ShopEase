using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using ShopEase.Contracts.Ordering;
using ShopEase.Data;
using ShopEase.OrderingService.Data;
using ShopEase.OrderingService.Services;
using ShopEase.Repositories;
using ShopEase.Repositories.Interfaces;
using ShopEase.Services;
using ShopEase.Services.Interfaces;

var builder = WebApplication.CreateBuilder(args);

builder.Logging.ClearProviders();
builder.Logging.AddConsole();

var orderingConnection = ResolveSqliteConnectionString(
    builder.Configuration.GetConnectionString("OrderingConnection")
        ?? throw new InvalidOperationException("The Ordering database is not configured."),
    builder.Environment.ContentRootPath);
var legacyConnection = ResolveSqliteConnectionString(
    builder.Configuration.GetConnectionString("LegacyOrderingConnection")
        ?? throw new InvalidOperationException("The legacy Ordering database is not configured."),
    builder.Environment.ContentRootPath);

builder.Services.AddDbContext<OrderingDbContext>(options =>
    options.UseSqlite(orderingConnection));
builder.Services.AddScoped<IOrderingDataContext>(services =>
    services.GetRequiredService<OrderingDbContext>());
builder.Services.AddScoped<IUnitOfWorkContext>(services =>
    services.GetRequiredService<OrderingDbContext>());
builder.Services.AddScoped<IOrderRepository, OrderRepository>();
builder.Services.AddScoped<IUnitOfWork, EfUnitOfWork>();
builder.Services.AddScoped<IOrderEventWriter, OrderEventWriter>();
builder.Services.AddScoped<IOrderService, OrderService>();
builder.Services.AddHostedService<OutboxProcessor>();
builder.Services.AddHealthChecks();

var catalogBaseUrl = builder.Configuration["Services:Catalog:BaseUrl"]
    ?? throw new InvalidOperationException("The Catalog service base URL is not configured.");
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

var app = builder.Build();
app.UseExceptionHandler(handler => handler.Run(async context =>
{
    context.Response.StatusCode = StatusCodes.Status500InternalServerError;
    await Results.Problem(
        title: "The ordering request could not be completed.",
        statusCode: StatusCodes.Status500InternalServerError).ExecuteAsync(context);
}));
app.MapHealthChecks("/health");

var orders = app.MapGroup("/api/orders").AddEndpointFilter(async (context, next) =>
    HasValidApiKey(context.HttpContext.Request, context.HttpContext.RequestServices.GetRequiredService<IConfiguration>())
        ? await next(context)
        : Results.Unauthorized());

orders.MapGet("/", async (string? userId, IOrderService service) =>
    Results.Ok(string.IsNullOrWhiteSpace(userId)
        ? await service.GetAllOrdersAsync()
        : await service.GetOrdersForUserAsync(userId)));

orders.MapGet("/{id:int}", async (int id, string? userId, IOrderService service) =>
{
    var order = await service.GetOrderAsync(
        id,
        userId ?? string.Empty,
        canViewAllOrders: string.IsNullOrWhiteSpace(userId));
    return order is null ? Results.NotFound() : Results.Ok(order);
});

orders.MapPost("/", async (PlaceOrderRequest request, IOrderService service) =>
    Results.Ok(await service.PlaceOrderAsync(
        request.UserId,
        request.Checkout,
        request.CartItems)));

orders.MapPut("/{id:int}/status", async (
    int id,
    UpdateOrderStatusRequest request,
    IOrderService service) =>
    Results.Ok(await service.UpdateOrderStatusAsync(id, request.Status)));

orders.MapGet("/delivered-products/{productId:int}", async (
    int productId,
    string userId,
    IOrderService service) =>
    Results.Ok(await service.HasDeliveredProductAsync(userId, productId)));

using (var scope = app.Services.CreateScope())
{
    var context = scope.ServiceProvider.GetRequiredService<OrderingDbContext>();
    await SqliteServiceMigrations.ApplyAsync(context);
    await OrderingDataMigrator.CopyLegacyDataAsync(context, legacyConnection, app.Logger);
}

app.Run();

static string ResolveSqliteConnectionString(string connectionString, string contentRootPath)
{
    var connection = new SqliteConnectionStringBuilder(connectionString);
    if (!Path.IsPathRooted(connection.DataSource) && connection.DataSource != ":memory:")
    {
        connection.DataSource = Path.GetFullPath(Path.Combine(contentRootPath, connection.DataSource));
    }

    return connection.ConnectionString;
}

static bool HasValidApiKey(HttpRequest request, IConfiguration configuration)
{
    var configuredKey = configuration["OrderingApi:ApiKey"];
    if (string.IsNullOrWhiteSpace(configuredKey) ||
        !request.Headers.TryGetValue("X-Internal-Api-Key", out var suppliedKey))
    {
        return false;
    }

    var expected = Encoding.UTF8.GetBytes(configuredKey);
    var supplied = Encoding.UTF8.GetBytes(suppliedKey.ToString());
    return expected.Length == supplied.Length &&
        CryptographicOperations.FixedTimeEquals(expected, supplied);
}

public partial class Program;
