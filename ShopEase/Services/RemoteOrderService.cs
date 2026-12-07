using System.Net;
using System.Net.Http.Json;
using ShopEase.Contracts.Ordering;
using ShopEase.Models;
using ShopEase.Services.Interfaces;
using ShopEase.Services.Results;
using ShopEase.ViewModels;

namespace ShopEase.Services;

public sealed class RemoteOrderService(HttpClient httpClient) : IOrderService
{
    public async Task<List<Order>> GetOrdersForUserAsync(string userId) =>
        await httpClient.GetFromJsonAsync<List<Order>>(
            $"api/orders?userId={Uri.EscapeDataString(userId)}") ?? [];

    public async Task<List<Order>> GetAllOrdersAsync() =>
        await httpClient.GetFromJsonAsync<List<Order>>("api/orders") ?? [];

    public async Task<PlaceOrderResult> PlaceOrderAsync(
        string userId,
        CheckoutViewModel checkout,
        IReadOnlyCollection<CartItem> cartItems)
    {
        using var response = await httpClient.PostAsJsonAsync(
            "api/orders",
            new PlaceOrderRequest(userId, checkout, cartItems.ToList()));
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<PlaceOrderResult>()
            ?? PlaceOrderResult.Failure("The Ordering service returned an empty response.");
    }

    public async Task<Order?> GetOrderAsync(
        int orderId,
        string userId,
        bool canViewAllOrders)
    {
        var uri = canViewAllOrders
            ? $"api/orders/{orderId}"
            : $"api/orders/{orderId}?userId={Uri.EscapeDataString(userId)}";
        var response = await httpClient.GetAsync(uri);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<Order>();
    }

    public async Task<UpdateOrderStatusResult> UpdateOrderStatusAsync(
        int orderId,
        string status)
    {
        var response = await httpClient.PutAsJsonAsync(
            $"api/orders/{orderId}/status",
            new UpdateOrderStatusRequest(status));
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<UpdateOrderStatusResult>()
            ?? UpdateOrderStatusResult.Failure("The Ordering service returned an empty response.");
    }

    public async Task<bool> HasDeliveredProductAsync(
        string userId,
        int productId) =>
        await httpClient.GetFromJsonAsync<bool>(
            $"api/orders/delivered-products/{productId}?userId={Uri.EscapeDataString(userId)}");
}
