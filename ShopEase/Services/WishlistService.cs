using Microsoft.EntityFrameworkCore;
using ShopEase.Models;
using ShopEase.Repositories.Interfaces;
using ShopEase.Services.Interfaces;
using ShopEase.Services.Results;

namespace ShopEase.Services;

public class WishlistService(
    IProductRepository productRepository,
    IWishlistRepository wishlistRepository,
    IUnitOfWork unitOfWork) : IWishlistService
{
    private readonly IProductRepository _productRepository = productRepository;
    private readonly IWishlistRepository _wishlistRepository = wishlistRepository;
    private readonly IUnitOfWork _unitOfWork = unitOfWork;

    public Task<List<WishlistItem>> GetByUserIdAsync(string userId)
    {
        return _wishlistRepository.GetByUserIdAsync(userId);
    }

    public async Task<bool> IsWishlistedAsync(int productId, string userId)
    {
        return await _wishlistRepository
            .GetByProductAndUserAsync(productId, userId) is not null;
    }

    public async Task<OperationResult> AddAsync(int productId, string userId)
    {
        var product = await _productRepository.GetActiveByIdAsync(productId);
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
        var item = await _wishlistRepository
            .GetByProductAndUserAsync(productId, userId);
        if (item is null)
        {
            return OperationResult.Failure("Wishlist item not found.");
        }

        _wishlistRepository.Remove(item);
        await _unitOfWork.SaveChangesAsync();
        return OperationResult.Success("Product removed from your wishlist.");
    }
}
