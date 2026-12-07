using System.Text.Json;
using ShopEase.Models;
using ShopEase.OrderingService.Data;
using ShopEase.Services.Interfaces;

namespace ShopEase.OrderingService.Services;

/// <summary>
/// Queues events in the same transaction as the order change so both are saved together.
/// </summary>
public sealed class OrderEventWriter(OrderingDbContext context) : IOrderEventWriter
{
    public Task AddOrderPlacedAsync(Order order) => AddAsync(
        "OrderPlaced",
        new { order.Id, order.UserId, order.TotalAmount, order.OrderDate });

    public Task AddOrderStatusChangedAsync(Order order) => AddAsync(
        "OrderStatusChanged",
        new { order.Id, order.UserId, order.Status });

    private Task AddAsync(string type, object payload)
    {
        context.OutboxMessages.Add(new OutboxMessage
        {
            Type = type,
            Payload = JsonSerializer.Serialize(payload),
            OccurredAtUtc = DateTime.UtcNow
        });
        return Task.CompletedTask;
    }
}
