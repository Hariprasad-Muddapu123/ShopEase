extern alias orderingservice;

using Microsoft.EntityFrameworkCore;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using ShopEase.Data;
using ShopEase.Models;
using OrderingDataMigrator = orderingservice::ShopEase.OrderingService.Data.OrderingDataMigrator;
using OrderingDbContext = orderingservice::ShopEase.OrderingService.Data.OrderingDbContext;

namespace ShopEase.Tests.Services;

public class OrderingDataMigratorTests
{
    [Fact]
    public async Task CopyLegacyDataAsync_PreservesOrdersAndIsIdempotent()
    {
        var directory = Directory.CreateTempSubdirectory("shopease-ordering-test-");
        try
        {
            var sourcePath = Path.Combine(directory.FullName, "legacy.db");
            var destinationPath = Path.Combine(directory.FullName, "ordering.db");
            await using (var source = CreateContext(sourcePath))
            {
                await source.Database.EnsureCreatedAsync();
                source.Orders.Add(new Order
                {
                    Id = 17,
                    UserId = "user-1",
                    CustomerName = "Customer",
                    Email = "customer@example.com",
                    Phone = "9999999999",
                    Address = "1 Street",
                    City = "Hyderabad",
                    State = "Telangana",
                    PostalCode = "500001",
                    TotalAmount = 50m,
                    OrderItems =
                    [
                        new OrderItem
                        {
                            Id = 21,
                            ProductId = 4,
                            ProductName = "Product",
                            Price = 25m,
                            Quantity = 2,
                            Total = 50m
                        }
                    ]
                });
                await source.SaveChangesAsync();
            }

            await using (var destination = CreateContext(destinationPath))
            {
                await SqliteServiceMigrations.ApplyAsync(destination);
                var legacyConnection = $"Data Source={sourcePath}";

                await OrderingDataMigrator.CopyLegacyDataAsync(
                    destination,
                    legacyConnection,
                    NullLogger.Instance);
                await OrderingDataMigrator.CopyLegacyDataAsync(
                    destination,
                    legacyConnection,
                    NullLogger.Instance);

                var order = await destination.Orders.Include(value => value.OrderItems).SingleAsync();
                Assert.Equal(17, order.Id);
                Assert.Equal(21, Assert.Single(order.OrderItems).Id);
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            directory.Delete(recursive: true);
        }
    }

    private static OrderingDbContext CreateContext(string path) => new(
        new DbContextOptionsBuilder<OrderingDbContext>()
            .UseSqlite($"Data Source={path}")
            .Options);
}
