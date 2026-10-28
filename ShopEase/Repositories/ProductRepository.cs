using Microsoft.EntityFrameworkCore;
using ShopEase.Data;
using ShopEase.Models;
using ShopEase.Repositories.Interfaces;

namespace ShopEase.Repositories;

public class ProductRepository : IProductRepository
{
    private readonly ApplicationDbContext _context;

    public ProductRepository(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<List<Product>> GetAllAsync()
    {
        return await _context.Products
            .AsNoTracking()
            .OrderByDescending(product => product.Id)
            .ToListAsync();
    }

    public async Task<List<Product>> GetActiveAsync()
    {
        return await _context.Products
            .AsNoTracking()
            .Where(product => product.IsActive)
            .OrderBy(product => product.Name)
            .ToListAsync();
    }

    public async Task<List<Product>> GetFeaturedAsync(int count)
    {
        return await _context.Products
            .AsNoTracking()
            .Where(product => product.IsActive)
            .OrderBy(product => product.Id)
            .Take(count)
            .ToListAsync();
    }

    public async Task<List<Product>> SearchAsync(
        string? searchTerm,
        string? category)
    {
        var query = _context.Products
            .AsNoTracking()
            .Where(product => product.IsActive)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            var trimmedSearchTerm = searchTerm.Trim();

            query = query.Where(product =>
                product.Name.Contains(trimmedSearchTerm) ||
                product.Description.Contains(trimmedSearchTerm));
        }

        if (!string.IsNullOrWhiteSpace(category))
        {
            var trimmedCategory = category.Trim();

            query = query.Where(product =>
                product.Category == trimmedCategory);
        }

        return await query
            .OrderBy(product => product.Name)
            .ToListAsync();
    }

    public async Task<List<string>> GetCategoriesAsync()
    {
        return await _context.Products
            .AsNoTracking()
            .Where(product => product.IsActive)
            .Select(product => product.Category)
            .Distinct()
            .OrderBy(category => category)
            .ToListAsync();
    }

    public async Task<Product?> GetByIdAsync(int id)
    {
        return await _context.Products.FindAsync(id);
    }

    public async Task<Product?> GetActiveByIdAsync(int id)
    {
        return await _context.Products
            .AsNoTracking()
            .FirstOrDefaultAsync(product =>
                product.Id == id &&
                product.IsActive);
    }

    public async Task<List<Product>> GetByIdsAsync(IEnumerable<int> ids)
    {
        var productIds = ids.Distinct().ToList();

        return await _context.Products
            .AsNoTracking()
            .Where(product => productIds.Contains(product.Id))
            .ToListAsync();
    }

    public async Task<bool> TryDecreaseStockAsync(
        int productId,
        int quantity)
    {
        if (quantity <= 0)
        {
            return false;
        }

        var affectedRows = await _context.Products
            .Where(product =>
                product.Id == productId &&
                product.IsActive &&
                product.StockQuantity >= quantity)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(
                    product => product.StockQuantity,
                    product => product.StockQuantity - quantity));

        return affectedRows == 1;
    }

    public async Task<bool> TryIncreaseStockAsync(
        int productId,
        int quantity)
    {
        if (quantity <= 0)
        {
            return false;
        }

        var affectedRows = await _context.Products
            .Where(product => product.Id == productId)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(
                    product => product.StockQuantity,
                    product => product.StockQuantity + quantity));

        return affectedRows == 1;
    }

    public async Task AddAsync(Product product)
    {
        await _context.Products.AddAsync(product);
    }

    public void Update(Product product)
    {
        _context.Products.Update(product);
    }

    public void Delete(Product product)
    {
        _context.Products.Remove(product);
    }

    public async Task<bool> ExistsAsync(int id)
    {
        return await _context.Products
            .AnyAsync(product => product.Id == id);
    }

}
