using ShopEase.Models;

namespace ShopEase.Repositories.Interfaces;

public interface IOrderRepository
{
    Task<List<Order>> GetAllAsync();

    Task<List<Order>> GetByUserIdAsync(string userId);

    Task<Order?> GetByIdAsync(int orderId);

    Task<Order?> GetByIdAndUserIdAsync(
        int orderId,
        string userId);
    Task<Order?> FindByReservationPrefixAsync(string userId, string reservationPrefix);

    Task<bool> HasDeliveredProductAsync(string userId, int productId);

    Task AddAsync(Order order);

    void Update(Order order);
}
