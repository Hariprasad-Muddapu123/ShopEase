extern alias catalogservice;

using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using ShopEase.Models;
using CatalogDataMigrator = catalogservice::ShopEase.CatalogService.Data.CatalogDataMigrator;
using CatalogDbContext = catalogservice::ShopEase.CatalogService.Data.CatalogDbContext;

namespace ShopEase.Tests.Services;

public class CatalogDataMigratorTests
{
    [Fact]
    public async Task CopyLegacyDataAsync_CopiesCatalogDataOnlyOnce()
    {
        var testDirectory = Path.Combine(
            Path.GetTempPath(),
            $"shopease-catalog-copy-{Guid.NewGuid():N}");
        Directory.CreateDirectory(testDirectory);
        var sourcePath = Path.Combine(testDirectory, "legacy.db");
        var destinationPath = Path.Combine(testDirectory, "catalog.db");

        try
        {
            await CreateLegacyCatalogAsync(sourcePath);

            var destinationOptions = new DbContextOptionsBuilder<CatalogDbContext>()
                .UseSqlite($"Data Source={destinationPath};Pooling=False")
                .Options;
            await using (var destination = new CatalogDbContext(destinationOptions))
            {
                await destination.Database.EnsureCreatedAsync();

                await CatalogDataMigrator.CopyLegacyDataAsync(
                    destination,
                    $"Data Source={sourcePath};Pooling=False",
                    NullLogger.Instance);
                await CatalogDataMigrator.CopyLegacyDataAsync(
                    destination,
                    $"Data Source={sourcePath};Pooling=False",
                    NullLogger.Instance);

                Assert.Equal(2, await destination.Products.CountAsync());
                Assert.Single(await destination.InventoryReservations.ToListAsync());
                Assert.Single(await destination.InventoryReservationItems.ToListAsync());
                Assert.Single(await destination.InventoryRestockOperations.ToListAsync());
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(testDirectory, recursive: true);
        }
    }

    private static async Task CreateLegacyCatalogAsync(string databasePath)
    {
        var options = new DbContextOptionsBuilder<CatalogDbContext>()
            .UseSqlite($"Data Source={databasePath};Pooling=False")
            .Options;
        await using var context = new CatalogDbContext(options);
        await context.Database.EnsureCreatedAsync();

        context.Products.AddRange(
            new Product
            {
                Id = 10,
                Name = "Existing Product",
                Category = "Test",
                Description = "Copied from the legacy database.",
                Price = 100m,
                StockQuantity = 4,
                IsActive = true
            },
            new Product
            {
                Id = 11,
                Name = "Inactive Product",
                Category = "Test",
                Description = "An inactive product is copied too.",
                Price = 50m,
                StockQuantity = 0,
                IsActive = false
            });
        context.InventoryReservations.Add(new InventoryReservation
        {
            Id = "existing-reservation",
            Status = InventoryReservationStatuses.Reserved,
            CreatedAtUtc = DateTime.UtcNow,
            Items =
            [
                new InventoryReservationItem
                {
                    ProductId = 10,
                    ProductName = "Existing Product",
                    Price = 100m,
                    Quantity = 1
                }
            ]
        });
        context.InventoryRestockOperations.Add(new InventoryRestockOperation
        {
            Id = "existing-restock",
            CreatedAtUtc = DateTime.UtcNow
        });
        await context.SaveChangesAsync();
    }
}
