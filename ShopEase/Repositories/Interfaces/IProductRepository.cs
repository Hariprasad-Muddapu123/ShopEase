using ShopEase.Models;

namespace ShopEase.Repositories.Interfaces;

public interface IProductRepository
{
    Task<List<Product>> GetAllAsync();

    Task<List<Product>> GetActiveAsync();

    Task<List<Product>> GetFeaturedAsync(int count);

    Task<List<Product>> SearchAsync(
        string? searchTerm,
        string? category);

    Task<List<string>> GetCategoriesAsync();

    Task<Product?> GetByIdAsync(int id);

    Task<Product?> GetActiveByIdAsync(int id);

    Task<List<Product>> GetByIdsAsync(IEnumerable<int> ids);

    Task<bool> TryDecreaseStockAsync(int productId, int quantity);

    Task<bool> TryIncreaseStockAsync(int productId, int quantity);

    Task AddAsync(Product product);

    void Update(Product product);

    void Delete(Product product);

    Task<bool> ExistsAsync(int id);
}
