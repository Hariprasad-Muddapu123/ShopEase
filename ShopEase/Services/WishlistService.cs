using Microsoft.EntityFrameworkCore;
using ShopEase.Models;
using ShopEase.Repositories.Interfaces;
using ShopEase.Services.Interfaces;
using ShopEase.Services.Results;

namespace ShopEase.Services;

public class WishlistService( IProductService productService, IWishlistRepository wishlistRepository, IUnitOfWork unitOfWork) : IWishlistService
{
    private readonly IProductService _productService = productService;
    private readonly IWishlistRepository _wishlistRepository = wishlistRepository;
    private readonly IUnitOfWork _unitOfWork = unitOfWork;

    public async Task<List<WishlistItem>> GetByUserIdAsync(string userId)
    {
        var items = await _wishlistRepository.GetByUserIdAsync(userId);
        var products = (await _productService.GetAllAsync())
            .ToDictionary(product => product.Id);

        foreach (var item in items)
        {
            if (products.TryGetValue(item.ProductId, out var product))
            {
                item.Product = product;
            }
        }

        return items.Where(item => item.Product is not null).ToList();
    }

    public async Task<bool> IsWishlistedAsync(int productId, string userId)
    {
        return await _wishlistRepository.GetByProductAndUserAsync(productId, userId) is not null;
    }

    public async Task<OperationResult> AddAsync(int productId, string userId)
    {
        var product = await _productService.GetActiveByIdAsync(productId);
        if (product is null)
        {
            return OperationResult.Failure("This product is no longer available.");
        }

        if (await IsWishlistedAsync(productId, userId))
        {
            return OperationResult.Success("This product is already in your wishlist.");
        }

        try
        {
            await _wishlistRepository.AddAsync(new WishlistItem
            {
                ProductId = productId,
                UserId = userId,
                CreatedAtUtc = DateTime.UtcNow
            });
            await _unitOfWork.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            return OperationResult.Success("This product is already in your wishlist.");
        }

        return OperationResult.Success("Product added to your wishlist.");
    }

    public async Task<OperationResult> RemoveAsync(int productId, string userId)
    {
        var item = await _wishlistRepository.GetByProductAndUserAsync(productId, userId);
        if (item is null)
        {
            return OperationResult.Failure("Wishlist item not found.");
        }

        _wishlistRepository.Remove(item);
        await _unitOfWork.SaveChangesAsync();
        return OperationResult.Success("Product removed from your wishlist.");
    }
}
