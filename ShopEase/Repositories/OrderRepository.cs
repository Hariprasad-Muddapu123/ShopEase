using Microsoft.EntityFrameworkCore;
using ShopEase.Data;
using ShopEase.Models;
using ShopEase.Repositories.Interfaces;

namespace ShopEase.Repositories;

public class OrderRepository(IOrderingDataContext context) : IOrderRepository
{
    private readonly IOrderingDataContext _context = context;

    public async Task<List<Order>> GetAllAsync()
    {
        return await _context.Orders.AsNoTracking().Include(order => order.OrderItems)
            .OrderByDescending(order => order.OrderDate).ToListAsync();
    }

    public async Task<List<Order>> GetByUserIdAsync(
        string userId)
    {
        return await _context.Orders.AsNoTracking().Include(order => order.OrderItems).
            Where(order => order.UserId == userId).OrderByDescending(order => order.OrderDate).ToListAsync();
    }

    public async Task<Order?> GetByIdAsync(int orderId)
    {
        return await _context.Orders.AsNoTracking().Include(order => order.OrderItems)
            .FirstOrDefaultAsync(order =>order.Id == orderId);
    }

    public async Task<Order?> GetByIdAndUserIdAsync(
        int orderId,
        string userId)
    {
        return await _context.Orders.AsNoTracking().Include(order => order.OrderItems)
            .FirstOrDefaultAsync(order => order.Id == orderId && order.UserId == userId);
    }

    /// <summary>
    /// Finds a saved order when the same customer retries checkout.
    /// </summary>
    /// <param name="userId">The customer who submitted the checkout.</param>
    /// <param name="reservationPrefix">The part of the reservation ID shared by all attempts at this checkout.</param>
    /// <returns>The order and its items, or null if no matching order has been saved.</returns>
    public Task<Order?> FindByReservationPrefixAsync(string userId, string reservationPrefix) =>
        _context.Orders.AsNoTracking().Include(order => order.OrderItems)
            .FirstOrDefaultAsync(order => order.UserId == userId &&
                order.InventoryReservationId != null &&
                order.InventoryReservationId.StartsWith(reservationPrefix));

    public Task<bool> HasDeliveredProductAsync(string userId, int productId)
    {
        return _context.Orders.AnyAsync(order => order.UserId == userId && order.Status == OrderStatuses.Delivered &&
            order.OrderItems.Any(item => item.ProductId == productId));
    }

    public async Task AddAsync(Order order)
    {
        await _context.Orders.AddAsync(order);
    }

    public void Update(Order order)
    {
        _context.Orders.Update(order);
    }

}
