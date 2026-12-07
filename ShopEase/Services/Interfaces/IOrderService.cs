using ShopEase.Models;
using ShopEase.Services.Results;
using ShopEase.ViewModels;

namespace ShopEase.Services.Interfaces;

public interface IOrderService
{
    Task<List<Order>> GetOrdersForUserAsync(string userId);

    Task<List<Order>> GetAllOrdersAsync();

    Task<PlaceOrderResult> PlaceOrderAsync(
        string userId,
        CheckoutViewModel checkout,
        IReadOnlyCollection<CartItem> cartItems);

    Task<Order?> GetOrderAsync(
        int orderId,
        string userId,
        bool canViewAllOrders);

    Task<UpdateOrderStatusResult> UpdateOrderStatusAsync(
        int orderId,
        string status);

    Task<bool> HasDeliveredProductAsync(string userId, int productId);
}
