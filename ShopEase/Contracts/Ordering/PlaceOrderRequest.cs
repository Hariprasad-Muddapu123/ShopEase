using ShopEase.Models;
using ShopEase.ViewModels;

namespace ShopEase.Contracts.Ordering;

public sealed record PlaceOrderRequest(
    string UserId,
    CheckoutViewModel Checkout,
    List<CartItem> CartItems);

public sealed record UpdateOrderStatusRequest(string Status);
