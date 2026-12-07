using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using ShopEase.CatalogService.Data;
using ShopEase.Contracts.Inventory;
using ShopEase.Data;
using ShopEase.Models;
using ShopEase.Repositories;
using ShopEase.Repositories.Interfaces;
using ShopEase.Services;
using ShopEase.Services.Interfaces;

var builder = WebApplication.CreateBuilder(args);

var catalogConnectionString = ResolveSqliteConnectionString(
    builder.Configuration.GetConnectionString("CatalogConnection")
        ?? throw new InvalidOperationException(
            "The catalog database connection is not configured."),
    builder.Environment.ContentRootPath);
var legacyConnectionString = ResolveSqliteConnectionString(
    builder.Configuration.GetConnectionString("LegacyCatalogConnection")
        ?? throw new InvalidOperationException(
            "The legacy Catalog database connection is not configured."),
    builder.Environment.ContentRootPath);

builder.Services.AddDbContext<CatalogDbContext>(options =>
    options.UseSqlite(catalogConnectionString));
builder.Services.AddScoped<ICatalogDataContext>(services =>
    services.GetRequiredService<CatalogDbContext>());
builder.Services.AddScoped<IUnitOfWorkContext>(services =>
    services.GetRequiredService<CatalogDbContext>());
builder.Services.AddScoped<IProductRepository, ProductRepository>();
builder.Services.AddScoped<IUnitOfWork, EfUnitOfWork>();
builder.Services.AddScoped<IProductService, ProductService>();
builder.Services.AddScoped<IInventoryService, InventoryService>();
builder.Services.AddHealthChecks();

var app = builder.Build();

app.UseExceptionHandler(exceptionHandlerApp =>
    exceptionHandlerApp.Run(async context =>
    {
        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        await Results.Problem(
                title: "The catalog request could not be completed.",
                statusCode: StatusCodes.Status500InternalServerError)
            .ExecuteAsync(context);
    }));

app.MapHealthChecks("/health");

var products = app.MapGroup("/api/products");

products.MapGet("/featured", async (int count, IProductService service) =>
    Results.Ok(await service.GetFeaturedAsync(Math.Clamp(count, 1, 100))));

products.MapGet("/categories", async (IProductService service) =>
    Results.Ok(await service.GetCategoriesAsync()));

products.MapGet("/", async (
    IProductService service,
    string? searchTerm = null,
    string? category = null,
    bool includeInactive = false) =>
{
    var result = includeInactive
        ? await service.GetAllAsync()
        : await service.SearchAsync(searchTerm, category);

    return Results.Ok(result);
});

products.MapGet("/{id:int}", async (
    int id,
    IProductService service,
    bool includeInactive = false) =>
{
    var product = includeInactive
        ? await service.GetByIdAsync(id)
        : await service.GetActiveByIdAsync(id);

    return product is null ? Results.NotFound() : Results.Ok(product);
});

products.MapPost("/", async (
    Product product,
    HttpRequest request,
    IConfiguration configuration,
    IProductService service) =>
{
    if (!HasValidApiKey(request, configuration))
    {
        return Results.Unauthorized();
    }

    await service.AddAsync(product);
    return Results.Created($"/api/products/{product.Id}", product);
});

products.MapPut("/{id:int}", async (
    int id,
    Product product,
    HttpRequest request,
    IConfiguration configuration,
    IProductService service) =>
{
    if (!HasValidApiKey(request, configuration))
    {
        return Results.Unauthorized();
    }

    return await service.UpdateAsync(id, product)
        ? Results.NoContent()
        : Results.NotFound();
});

products.MapDelete("/{id:int}", async (
    int id,
    HttpRequest request,
    IConfiguration configuration,
    IProductService service) =>
{
    if (!HasValidApiKey(request, configuration))
    {
        return Results.Unauthorized();
    }

    return await service.DeleteAsync(id)
        ? Results.NoContent()
        : Results.NotFound();
});

var inventory = app.MapGroup("/api/inventory");

inventory.MapPost("/reservations", async (
    InventoryReservationRequest reservation,
    HttpRequest request,
    IConfiguration configuration,
    IInventoryService service) =>
{
    if (!HasValidApiKey(request, configuration))
    {
        return Results.Unauthorized();
    }

    return Results.Ok(await service.ReserveAsync(
        reservation.ReservationId,
        reservation.Items));
});

inventory.MapDelete("/reservations/{reservationId}", async (
    string reservationId,
    HttpRequest request,
    IConfiguration configuration,
    IInventoryService service) =>
{
    if (!HasValidApiKey(request, configuration))
    {
        return Results.Unauthorized();
    }

    return await service.ReleaseAsync(reservationId)
        ? Results.NoContent()
        : Results.NotFound();
});

inventory.MapPost("/reservations/{reservationId}/reinstate", async (
    string reservationId,
    HttpRequest request,
    IConfiguration configuration,
    IInventoryService service) =>
{
    if (!HasValidApiKey(request, configuration))
    {
        return Results.Unauthorized();
    }

    return await service.ReinstateAsync(reservationId)
        ? Results.NoContent()
        : Results.Conflict();
});

inventory.MapPost("/restocks", async (
    InventoryRestockRequest restock,
    HttpRequest request,
    IConfiguration configuration,
    IInventoryService service) =>
{
    if (!HasValidApiKey(request, configuration))
    {
        return Results.Unauthorized();
    }

    return await service.RestockAsync(restock.OperationId, restock.Items)
        ? Results.NoContent()
        : Results.NotFound();
});

inventory.MapPost("/restocks/{operationId}/undo", async (
    string operationId,
    InventoryRestockRequest restock,
    HttpRequest request,
    IConfiguration configuration,
    IInventoryService service) =>
{
    if (!HasValidApiKey(request, configuration) ||
        !string.Equals(operationId, restock.OperationId, StringComparison.Ordinal))
    {
        return Results.Unauthorized();
    }

    return await service.UndoRestockAsync(operationId, restock.Items)
        ? Results.NoContent()
        : Results.Conflict();
});

using (var scope = app.Services.CreateScope())
{
    var context = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
    await CatalogDataMigrator.InitializeAsync(context, legacyConnectionString, app.Logger);
}

app.Run();

static string ResolveSqliteConnectionString(
    string connectionString,
    string contentRootPath)
{
    var connection = new SqliteConnectionStringBuilder(connectionString);

    if (!Path.IsPathRooted(connection.DataSource) &&
        connection.DataSource != ":memory:")
    {
        connection.DataSource = Path.GetFullPath(Path.Combine(
            contentRootPath,
            connection.DataSource));
    }

    return connection.ConnectionString;
}

static bool HasValidApiKey(HttpRequest request, IConfiguration configuration)
{
    var configuredKey = configuration["CatalogApi:ApiKey"];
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
