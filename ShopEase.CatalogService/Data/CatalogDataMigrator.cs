using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using ShopEase.Data;
using ShopEase.Models;

namespace ShopEase.CatalogService.Data;

public static class CatalogDataMigrator
{
    public static async Task InitializeAsync(
        CatalogDbContext destination,
        string legacyConnectionString,
        ILogger logger)
    {
        await destination.Database.MigrateAsync();
        await CopyLegacyDataAsync(destination, legacyConnectionString, logger);
        if (!await destination.Products.AnyAsync())
        {
            await DbInitializer.SeedProductsAsync(destination);
        }
    }

    public static async Task CopyLegacyDataAsync(
        CatalogDbContext destination,
        string legacyConnectionString,
        ILogger logger)
    {
        if (await HasCatalogDataAsync(destination))
        {
            logger.LogInformation(
                "Catalog database already contains data; legacy copy was skipped.");
            return;
        }

        var legacyConnection = new SqliteConnectionStringBuilder(
            legacyConnectionString);

        if (legacyConnection.DataSource != ":memory:" &&
            !File.Exists(legacyConnection.DataSource))
        {
            logger.LogInformation(
                "Legacy ShopEase database was not found at {LegacyDatabase}; the Catalog database will be seeded instead.",
                legacyConnection.DataSource);
            return;
        }

        var sourceOptions = new DbContextOptionsBuilder<CatalogDbContext>()
            .UseSqlite(legacyConnection.ConnectionString)
            .Options;

        await using var source = new CatalogDbContext(sourceOptions);

        List<Product> products;
        List<InventoryReservation> reservations;
        List<InventoryRestockOperation> restockOperations;

        try
        {
            products = await source.Products.AsNoTracking().ToListAsync();
            reservations = await source.InventoryReservations
                .AsNoTracking()
                .Include(reservation => reservation.Items)
                .ToListAsync();
            restockOperations = await source.InventoryRestockOperations
                .AsNoTracking()
                .ToListAsync();
        }
        catch (SqliteException exception)
        {
            logger.LogWarning(
                exception,
                "The legacy database does not contain the Phase 2 Catalog schema; the Catalog database will be seeded instead.");
            return;
        }

        await using var transaction = await destination.Database.BeginTransactionAsync();

        destination.Products.AddRange(products.Select(CloneProduct));
        destination.InventoryReservations.AddRange(
            reservations.Select(CloneReservation));
        destination.InventoryRestockOperations.AddRange(
            restockOperations.Select(CloneRestockOperation));

        await destination.SaveChangesAsync();
        await transaction.CommitAsync();

        logger.LogInformation(
            "Copied {ProductCount} products, {ReservationCount} inventory reservations, and {RestockCount} restock operations into the Catalog database.",
            products.Count,
            reservations.Count,
            restockOperations.Count);
    }

    private static async Task<bool> HasCatalogDataAsync(
        CatalogDbContext context) =>
        await context.Products.AnyAsync() ||
        await context.InventoryReservations.AnyAsync() ||
        await context.InventoryRestockOperations.AnyAsync();

    private static Product CloneProduct(Product product) => new()
    {
        Id = product.Id,
        Name = product.Name,
        Category = product.Category,
        Description = product.Description,
        Price = product.Price,
        StockQuantity = product.StockQuantity,
        ImageUrl = product.ImageUrl,
        IsActive = product.IsActive
    };

    private static InventoryReservation CloneReservation(
        InventoryReservation reservation) => new()
    {
        Id = reservation.Id,
        Status = reservation.Status,
        CreatedAtUtc = reservation.CreatedAtUtc,
        ReleasedAtUtc = reservation.ReleasedAtUtc,
        Items = reservation.Items.Select(item => new InventoryReservationItem
        {
            Id = item.Id,
            ReservationId = item.ReservationId,
            ProductId = item.ProductId,
            ProductName = item.ProductName,
            Price = item.Price,
            Quantity = item.Quantity
        }).ToList()
    };

    private static InventoryRestockOperation CloneRestockOperation(
        InventoryRestockOperation operation) => new()
    {
        Id = operation.Id,
        CreatedAtUtc = operation.CreatedAtUtc
    };
}
