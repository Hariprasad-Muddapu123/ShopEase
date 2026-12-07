using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using ShopEase.Models;

namespace ShopEase.OrderingService.Data;

public static class OrderingDataMigrator
{
    public static async Task CopyLegacyDataAsync(
        OrderingDbContext destination,
        string legacyConnectionString,
        ILogger logger)
    {
        if (await destination.Orders.AnyAsync())
        {
            logger.LogInformation("Ordering database already contains orders; legacy copy was skipped.");
            return;
        }

        var connection = new SqliteConnectionStringBuilder(legacyConnectionString);
        if (connection.DataSource != ":memory:" && !File.Exists(connection.DataSource))
        {
            logger.LogInformation("Legacy ShopEase database was not found; no orders were copied.");
            return;
        }

        var sourceOptions = new DbContextOptionsBuilder<OrderingDbContext>()
            .UseSqlite(connection.ConnectionString)
            .Options;
        await using var source = new OrderingDbContext(sourceOptions);

        List<Order> orders;
        try
        {
            orders = await source.Orders.AsNoTracking()
                .Include(order => order.OrderItems)
                .ToListAsync();
        }
        catch (SqliteException exception)
        {
            logger.LogWarning(exception, "The legacy database does not contain the order schema.");
            return;
        }

        await using var transaction = await destination.Database.BeginTransactionAsync();
        destination.Orders.AddRange(orders.Select(Clone));
        await destination.SaveChangesAsync();
        await transaction.CommitAsync();
        logger.LogInformation("Copied {OrderCount} orders into the Ordering database.", orders.Count);
    }

    private static Order Clone(Order order) => new()
    {
        Id = order.Id,
        UserId = order.UserId,
        CustomerName = order.CustomerName,
        Email = order.Email,
        Phone = order.Phone,
        Address = order.Address,
        City = order.City,
        State = order.State,
        PostalCode = order.PostalCode,
        OrderDate = order.OrderDate,
        TotalAmount = order.TotalAmount,
        Status = order.Status,
        InventoryReservationId = order.InventoryReservationId,
        OrderItems = order.OrderItems.Select(item => new OrderItem
        {
            Id = item.Id,
            OrderId = item.OrderId,
            ProductId = item.ProductId,
            ProductName = item.ProductName,
            Price = item.Price,
            Quantity = item.Quantity,
            Total = item.Total
        }).ToList()
    };
}
