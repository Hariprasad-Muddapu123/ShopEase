using ShopEase.Models;
using ShopEase.Services.Results;
using ShopEase.ViewModels;

namespace ShopEase.Services.Interfaces;

public interface IOrderService
{
    Task<PlaceOrderResult> PlaceOrderAsync(
        string userId,
        CheckoutViewModel checkout,
        IReadOnlyCollection<CartItem> cartItems);

    Task<Order?> GetOrderAsync(
        int orderId,
        string userId,
        bool canViewAllOrders);
}
