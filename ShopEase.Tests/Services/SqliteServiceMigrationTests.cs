extern alias customerservice;
extern alias orderingservice;

using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using ShopEase.Data;
using ShopEase.Models;
using CustomerDbContext = customerservice::ShopEase.CustomerService.Data.CustomerDbContext;
using CustomerProfile = customerservice::ShopEase.CustomerService.Data.CustomerProfile;
using OrderingDbContext = orderingservice::ShopEase.OrderingService.Data.OrderingDbContext;
using OutboxMessage = orderingservice::ShopEase.OrderingService.Data.OutboxMessage;

namespace ShopEase.Tests.Services;

public sealed class SqliteServiceMigrationTests : IAsyncLifetime
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");

    [Fact]
    public async Task ApplyAsync_AdoptsExistingOrderingSchemaAndKeepsOrdersAndOutbox()
    {
        var options = new DbContextOptionsBuilder<OrderingDbContext>().UseSqlite(_connection).Options;
        await using (var previous = new OrderingDbContext(options))
        {
            await previous.Database.EnsureCreatedAsync();
            previous.Orders.Add(new Order
            {
                Id = 17,
                UserId = "customer",
                InventoryReservationId = "existing-reservation",
                OrderItems = [new OrderItem { Id = 21, ProductId = 3, Quantity = 2 }]
            });
            previous.OutboxMessages.Add(new OutboxMessage
            {
                Id = 5,
                Type = "OrderPlaced",
                Payload = """{"orderId":17}""",
                OccurredAtUtc = DateTime.UnixEpoch
            });
            await previous.SaveChangesAsync();
        }

        await using var current = new OrderingDbContext(options);
        await ApplyOnTwoStartsAsync(current);

        var order = await current.Orders.Include(value => value.OrderItems).SingleAsync();
        Assert.Equal(17, order.Id);
        Assert.Equal("existing-reservation", order.InventoryReservationId);
        Assert.Equal(21, Assert.Single(order.OrderItems).Id);
        Assert.Equal(5, (await current.OutboxMessages.SingleAsync()).Id);
    }

    [Fact]
    public async Task ApplyAsync_AdoptsExistingCustomerSchemaAndKeepsCustomerData()
    {
        var options = new DbContextOptionsBuilder<CustomerDbContext>().UseSqlite(_connection).Options;
        await using (var previous = new CustomerDbContext(options))
        {
            await previous.Database.EnsureCreatedAsync();
            previous.CustomerProfiles.Add(new CustomerProfile { UserId = "customer", FullName = "Existing Customer" });
            previous.SavedAddresses.Add(new SavedAddress { Id = 8, UserId = "customer", IsDefault = true });
            previous.WishlistItems.Add(new WishlistItem { Id = 9, UserId = "customer", ProductId = 3 });
            await previous.SaveChangesAsync();
        }

        await using var current = new CustomerDbContext(options);
        await ApplyOnTwoStartsAsync(current);

        Assert.Equal("Existing Customer", (await current.CustomerProfiles.SingleAsync()).FullName);
        Assert.True((await current.SavedAddresses.SingleAsync()).IsDefault);
        Assert.Equal(9, (await current.WishlistItems.SingleAsync()).Id);
    }

    [Fact]
    public async Task ApplyAsync_DoesNotRecordBaselineForUnexpectedSchema()
    {
        var options = new DbContextOptionsBuilder<OrderingDbContext>().UseSqlite(_connection).Options;
        await using var context = new OrderingDbContext(options);
        await context.Database.EnsureCreatedAsync();
        await context.Database.ExecuteSqlRawAsync("""DROP INDEX "IX_Orders_UserId";""");

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => SqliteServiceMigrations.ApplyAsync(context));

        Assert.Contains("does not match migration", exception.Message);
        Assert.Empty(await context.Database.GetAppliedMigrationsAsync());
    }

    public Task InitializeAsync() => _connection.OpenAsync();

    public Task DisposeAsync() => _connection.DisposeAsync().AsTask();

    private static async Task ApplyOnTwoStartsAsync(DbContext context)
    {
        Assert.Empty(await context.Database.GetAppliedMigrationsAsync());
        await SqliteServiceMigrations.ApplyAsync(context);
        await SqliteServiceMigrations.ApplyAsync(context);
        Assert.NotEmpty(await context.Database.GetAppliedMigrationsAsync());
        Assert.Empty(await context.Database.GetPendingMigrationsAsync());
    }
}
