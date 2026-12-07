using System.Net.Http.Json;
using ShopEase.Contracts.Basket;
using ShopEase.Extensions;
using ShopEase.Models;
using ShopEase.Services.Interfaces;
using ShopEase.Services.Results;
using ShopEase.ViewModels;

namespace ShopEase.Services;

public sealed class BasketCartService(
    IHttpContextAccessor httpContextAccessor,
    HttpClient httpClient) : ICartService
{
    private const string BasketIdSessionKey = "BasketId";
    private const string LegacyCartSessionKey = "ShoppingCart";

    private readonly IHttpContextAccessor _httpContextAccessor =
        httpContextAccessor;
    private readonly HttpClient _httpClient = httpClient;

    public async Task<CartViewModel> GetCartAsync()
    {
        return new CartViewModel
        {
            Items = (await GetItemsAsync()).ToList()
        };
    }

    /// <summary>
    /// Imports the shopper's old session cart when the Basket service has no items for this session.
    /// </summary>
    public async Task<IReadOnlyList<CartItem>> GetItemsAsync()
    {
        using var response = await _httpClient.GetAsync(BasketUri);
        response.EnsureSuccessStatusCode();

        var items = await response.Content.ReadFromJsonAsync<List<CartItem>>() ?? [];
        if (items.Count > 0)
        {
            return items;
        }

        var legacyItems = Session.GetObject<List<CartItem>>(
            LegacyCartSessionKey) ?? [];
        if (legacyItems.Count == 0)
        {
            return items;
        }

        using var importResponse = await _httpClient.PutAsJsonAsync(
            $"{BasketUri}/legacy-session",
            legacyItems);
        importResponse.EnsureSuccessStatusCode();
        var importedItems = await importResponse.Content
            .ReadFromJsonAsync<List<CartItem>>() ?? [];
        Session.Remove(LegacyCartSessionKey);
        return importedItems;
    }

    public Task<CartOperationResult> AddAsync(int productId, int quantity) =>
        SendOperationAsync(
            HttpMethod.Post,
            $"{BasketUri}/items",
            new BasketQuantityRequest(productId, quantity));

    public Task<CartOperationResult> UpdateAsync(int productId, int quantity) =>
        SendOperationAsync(
            HttpMethod.Put,
            $"{BasketUri}/items/{productId}",
            new BasketQuantityRequest(productId, quantity));

    public async Task RemoveAsync(int productId)
    {
        using var response = await _httpClient.DeleteAsync(
            $"{BasketUri}/items/{productId}");
        response.EnsureSuccessStatusCode();
    }

    public async Task ClearAsync()
    {
        using var response = await _httpClient.DeleteAsync(BasketUri);
        response.EnsureSuccessStatusCode();
    }

    private async Task<CartOperationResult> SendOperationAsync(
        HttpMethod method,
        string uri,
        BasketQuantityRequest request)
    {
        using var message = new HttpRequestMessage(method, uri)
        {
            Content = JsonContent.Create(request)
        };
        using var response = await _httpClient.SendAsync(message);
        response.EnsureSuccessStatusCode();

        return await response.Content.ReadFromJsonAsync<CartOperationResult>()
            ?? CartOperationResult.Failure(
                "The Basket service returned an invalid response.");
    }

    private string BasketUri =>
        $"api/baskets/{Uri.EscapeDataString(GetOrCreateBasketId())}";

    private ISession Session => _httpContextAccessor.HttpContext?.Session
        ?? throw new InvalidOperationException(
            "An active HTTP session is required to use the basket.");

    private string GetOrCreateBasketId()
    {
        var session = Session;
        var basketId = session.GetString(BasketIdSessionKey);

        if (!string.IsNullOrWhiteSpace(basketId))
        {
            return basketId;
        }

        basketId = Guid.NewGuid().ToString("N");
        session.SetString(BasketIdSessionKey, basketId);
        return basketId;
    }
}
