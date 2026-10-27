using ShopEase.Models;

namespace ShopEase.Services.Interfaces;

public interface IProductService
{
    Task<List<Product>> GetFeaturedAsync(int count);

    Task<List<Product>> SearchAsync(string? searchTerm, string? category);

    Task<List<string>> GetCategoriesAsync();

    Task<Product?> GetActiveByIdAsync(int id);

    Task<List<Product>> GetAllAsync();

    Task<Product?> GetByIdAsync(int id);

    Task AddAsync(Product product);

    Task<bool> UpdateAsync(int id, Product product);

    Task<bool> DeleteAsync(int id);
}
