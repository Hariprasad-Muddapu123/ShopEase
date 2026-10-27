using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using ShopEase.Data;
using ShopEase.Models;
using ShopEase.Repositories;

namespace ShopEase.Tests.Repositories;

public class ProductRepositoryTests
{
    [Fact]
    public async Task TryDecreaseStockAsync_OnlyUpdatesWhenStockIsAvailable()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(connection)
            .Options;

        await using var context = new ApplicationDbContext(options);
        await context.Database.EnsureCreatedAsync();

        var product = new Product
        {
            Name = "Smart Watch",
            Category = "Electronics",
            Price = 4499m,
            StockQuantity = 3,
            IsActive = true
        };

        context.Products.Add(product);
        await context.SaveChangesAsync();

        var repository = new ProductRepository(context);

        Assert.True(await repository.TryDecreaseStockAsync(product.Id, 2));
        Assert.False(await repository.TryDecreaseStockAsync(product.Id, 2));
        Assert.False(await repository.TryDecreaseStockAsync(product.Id, 0));

        context.ChangeTracker.Clear();
        var remainingStock = await context.Products
            .Where(item => item.Id == product.Id)
            .Select(item => item.StockQuantity)
            .SingleAsync();

        Assert.Equal(1, remainingStock);
    }
}
