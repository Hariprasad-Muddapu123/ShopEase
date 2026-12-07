using System.Net.Http.Json;
using ShopEase.Contracts.Customer;
using ShopEase.Models;
using ShopEase.Services.Interfaces;
using ShopEase.Services.Results;

namespace ShopEase.Services;

public sealed class RemoteWishlistService(HttpClient httpClient) : IWishlistService
{
    public async Task<List<WishlistItem>> GetByUserIdAsync(string userId) =>
        await httpClient.GetFromJsonAsync<List<WishlistItem>>(
            $"api/customers/{Encode(userId)}/wishlist") ?? [];

    public async Task<bool> IsWishlistedAsync(int productId, string userId) =>
        await httpClient.GetFromJsonAsync<bool>(
            $"api/customers/{Encode(userId)}/wishlist/{productId}");

    public async Task<OperationResult> AddAsync(int productId, string userId)
    {
        var response = await httpClient.PostAsJsonAsync(
            $"api/customers/{Encode(userId)}/wishlist",
            new CustomerWishlistRequest(userId, productId));
        response.EnsureSuccessStatusCode();
        return await ReadResultAsync(response);
    }

    public async Task<OperationResult> RemoveAsync(int productId, string userId)
    {
        var response = await httpClient.DeleteAsync(
            $"api/customers/{Encode(userId)}/wishlist/{productId}");
        response.EnsureSuccessStatusCode();
        return await ReadResultAsync(response);
    }

    private static async Task<OperationResult> ReadResultAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<OperationResult>()
            ?? OperationResult.Failure("The Customer service returned an empty response.");

    private static string Encode(string value) => Uri.EscapeDataString(value);
}
