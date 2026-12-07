using System.Net;
using System.Net.Http.Json;
using ShopEase.Models;
using ShopEase.Services.Interfaces;

namespace ShopEase.Services;

public sealed class CatalogProductService(HttpClient httpClient) : IProductService
{
    private readonly HttpClient _httpClient = httpClient;

    public async Task<List<Product>> GetFeaturedAsync(int count)
    {
        return await _httpClient.GetFromJsonAsync<List<Product>>(
            $"api/products/featured?count={count}") ?? [];
    }

    public async Task<List<Product>> SearchAsync(string? searchTerm, string? category)
    {
        var query = new Dictionary<string, string?>
        {
            ["searchTerm"] = searchTerm,
            ["category"] = category
        };

        return await _httpClient.GetFromJsonAsync<List<Product>>(
            BuildUri("api/products", query)) ?? [];
    }

    public async Task<List<string>> GetCategoriesAsync()
    {
        return await _httpClient.GetFromJsonAsync<List<string>>(
            "api/products/categories") ?? [];
    }

    public Task<Product?> GetActiveByIdAsync(int id)
    {
        return GetProductAsync($"api/products/{id}");
    }

    public async Task<List<Product>> GetAllAsync()
    {
        return await _httpClient.GetFromJsonAsync<List<Product>>(
            "api/products?includeInactive=true") ?? [];
    }

    public Task<Product?> GetByIdAsync(int id)
    {
        return GetProductAsync($"api/products/{id}?includeInactive=true");
    }

    public async Task AddAsync(Product product)
    {
        using var response = await _httpClient.PostAsJsonAsync("api/products", product);
        response.EnsureSuccessStatusCode();

        var created = await response.Content.ReadFromJsonAsync<Product>();
        if (created is not null)
        {
            product.Id = created.Id;
        }
    }

    public async Task<bool> UpdateAsync(int id, Product product)
    {
        using var response = await _httpClient.PutAsJsonAsync($"api/products/{id}", product);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return false;
        }

        response.EnsureSuccessStatusCode();
        return true;
    }

    public async Task<bool> DeleteAsync(int id)
    {
        using var response = await _httpClient.DeleteAsync($"api/products/{id}");
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return false;
        }

        response.EnsureSuccessStatusCode();
        return true;
    }

    private async Task<Product?> GetProductAsync(string uri)
    {
        using var response = await _httpClient.GetAsync(uri);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<Product>();
    }

    private static string BuildUri(
        string path,
        IReadOnlyDictionary<string, string?> parameters)
    {
        var query = parameters
            .Where(parameter => !string.IsNullOrWhiteSpace(parameter.Value))
            .Select(parameter =>
                $"{Uri.EscapeDataString(parameter.Key)}={Uri.EscapeDataString(parameter.Value!)}");

        var queryString = string.Join("&", query);
        return string.IsNullOrEmpty(queryString) ? path : $"{path}?{queryString}";
    }
}
