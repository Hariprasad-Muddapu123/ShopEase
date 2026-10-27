using ShopEase.Models;
using ShopEase.Repositories.Interfaces;
using ShopEase.Services.Interfaces;

namespace ShopEase.Services;

public class ProductService : IProductService
{
    private readonly IProductRepository _productRepository;
    private readonly IUnitOfWork _unitOfWork;

    public ProductService(
        IProductRepository productRepository,
        IUnitOfWork unitOfWork)
    {
        _productRepository = productRepository;
        _unitOfWork = unitOfWork;
    }

    public Task<List<Product>> GetFeaturedAsync(int count) =>
        _productRepository.GetFeaturedAsync(count);

    public Task<List<Product>> SearchAsync(
        string? searchTerm,
        string? category) =>
        _productRepository.SearchAsync(searchTerm, category);

    public Task<List<string>> GetCategoriesAsync() =>
        _productRepository.GetCategoriesAsync();

    public Task<Product?> GetActiveByIdAsync(int id) =>
        _productRepository.GetActiveByIdAsync(id);

    public Task<List<Product>> GetAllAsync() =>
        _productRepository.GetAllAsync();

    public Task<Product?> GetByIdAsync(int id) =>
        _productRepository.GetByIdAsync(id);

    public async Task AddAsync(Product product)
    {
        await _productRepository.AddAsync(product);
        await _unitOfWork.SaveChangesAsync();
    }

    public async Task<bool> UpdateAsync(int id, Product product)
    {
        var existingProduct = await _productRepository.GetByIdAsync(id);

        if (existingProduct is null)
        {
            return false;
        }

        existingProduct.Name = product.Name;
        existingProduct.Category = product.Category;
        existingProduct.Description = product.Description;
        existingProduct.Price = product.Price;
        existingProduct.StockQuantity = product.StockQuantity;
        existingProduct.ImageUrl = product.ImageUrl;
        existingProduct.IsActive = product.IsActive;

        _productRepository.Update(existingProduct);
        await _unitOfWork.SaveChangesAsync();

        return true;
    }

    public async Task<bool> DeleteAsync(int id)
    {
        var product = await _productRepository.GetByIdAsync(id);

        if (product is null)
        {
            return false;
        }

        _productRepository.Delete(product);
        await _unitOfWork.SaveChangesAsync();

        return true;
    }
}
