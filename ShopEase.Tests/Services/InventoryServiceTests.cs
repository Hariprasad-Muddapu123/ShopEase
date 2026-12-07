using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using ShopEase.Contracts.Inventory;
using ShopEase.Data;
using ShopEase.Models;
using ShopEase.Services;

namespace ShopEase.Tests.Services;

public class InventoryServiceTests
{
    [Fact]
    public async Task ReserveAsync_RepeatedReservationId_DecreasesStockOnce()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var context = await CreateContextAsync(connection);
        var product = await AddProductAsync(context, stockQuantity: 5);
        var service = new InventoryService(context);
        InventoryRequestItem[] items = [new(product.Id, 2)];

        var first = await service.ReserveAsync("reservation-1", items);
        var repeated = await service.ReserveAsync("reservation-1", items);

        Assert.True(first.Succeeded);
        Assert.True(repeated.Succeeded);
        Assert.Equal(3, await GetStockAsync(context, product.Id));
        Assert.Single(await context.InventoryReservations.ToListAsync());
    }

    [Fact]
    public async Task ReleaseAsync_RepeatedRelease_RestoresStockOnce()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var context = await CreateContextAsync(connection);
        var product = await AddProductAsync(context, stockQuantity: 5);
        var service = new InventoryService(context);
        Assert.True((await service.ReserveAsync(
            "reservation-2",
            [new InventoryRequestItem(product.Id, 2)])).Succeeded);

        Assert.True(await service.ReleaseAsync("reservation-2"));
        Assert.True(await service.ReleaseAsync("reservation-2"));

        Assert.Equal(5, await GetStockAsync(context, product.Id));
        var reservation = await context.InventoryReservations.SingleAsync();
        Assert.Equal(InventoryReservationStatuses.Released, reservation.Status);
    }

    [Fact]
    public async Task ReserveAsync_WhenLaterItemHasNoStock_RollsBackAllStockChanges()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var context = await CreateContextAsync(connection);
        var available = await AddProductAsync(context, stockQuantity: 5);
        var unavailable = await AddProductAsync(context, stockQuantity: 0);
        var service = new InventoryService(context);

        var result = await service.ReserveAsync(
            "reservation-3",
            [
                new InventoryRequestItem(available.Id, 2),
                new InventoryRequestItem(unavailable.Id, 1)
            ]);

        Assert.False(result.Succeeded);
        Assert.Equal(5, await GetStockAsync(context, available.Id));
        Assert.Empty(await context.InventoryReservations.ToListAsync());
    }

    [Fact]
    public async Task RestockAsync_RepeatedOperationId_RestoresStockOnce()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var context = await CreateContextAsync(connection);
        var product = await AddProductAsync(context, stockQuantity: 3);
        var service = new InventoryService(context);
        InventoryRequestItem[] items = [new(product.Id, 2)];

        Assert.True(await service.RestockAsync("cancel-order-10", items));
        Assert.True(await service.RestockAsync("cancel-order-10", items));

        Assert.Equal(5, await GetStockAsync(context, product.Id));
        Assert.Single(await context.InventoryRestockOperations.ToListAsync());
    }

    [Fact]
    public async Task ReinstateAsync_RepeatedReinstate_ReservesStockOnce()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var context = await CreateContextAsync(connection);
        var product = await AddProductAsync(context, stockQuantity: 5);
        var service = new InventoryService(context);
        Assert.True((await service.ReserveAsync(
            "reservation-4",
            [new InventoryRequestItem(product.Id, 2)])).Succeeded);
        Assert.True(await service.ReleaseAsync("reservation-4"));

        Assert.True(await service.ReinstateAsync("reservation-4"));
        Assert.True(await service.ReinstateAsync("reservation-4"));

        Assert.Equal(3, await GetStockAsync(context, product.Id));
        var reservation = await context.InventoryReservations.SingleAsync();
        Assert.Equal(InventoryReservationStatuses.Reserved, reservation.Status);
        Assert.Null(reservation.ReleasedAtUtc);
    }

    [Fact]
    public async Task UndoRestockAsync_RepeatedUndo_RevertsStockOnce()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var context = await CreateContextAsync(connection);
        var product = await AddProductAsync(context, stockQuantity: 3);
        var service = new InventoryService(context);
        InventoryRequestItem[] items = [new(product.Id, 2)];
        Assert.True(await service.RestockAsync("cancel-order-11", items));

        Assert.True(await service.UndoRestockAsync("cancel-order-11", items));
        Assert.True(await service.UndoRestockAsync("cancel-order-11", items));

        Assert.Equal(3, await GetStockAsync(context, product.Id));
        Assert.Empty(await context.InventoryRestockOperations.ToListAsync());
    }

    private static async Task<ApplicationDbContext> CreateContextAsync(
        SqliteConnection connection)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(connection)
            .Options;
        var context = new ApplicationDbContext(options);
        await context.Database.EnsureCreatedAsync();
        return context;
    }

    private static async Task<Product> AddProductAsync(
        ApplicationDbContext context,
        int stockQuantity)
    {
        var product = new Product
        {
            Name = $"Product {Guid.NewGuid():N}",
            Category = "Test",
            Price = 100m,
            StockQuantity = stockQuantity,
            IsActive = true
        };
        context.Products.Add(product);
        await context.SaveChangesAsync();
        return product;
    }

    private static async Task<int> GetStockAsync(
        ApplicationDbContext context,
        int productId)
    {
        context.ChangeTracker.Clear();
        return await context.Products
            .Where(product => product.Id == productId)
            .Select(product => product.StockQuantity)
            .SingleAsync();
    }
}
