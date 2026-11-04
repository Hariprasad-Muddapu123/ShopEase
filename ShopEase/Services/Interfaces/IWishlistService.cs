using ShopEase.Models;
using ShopEase.Services.Results;

namespace ShopEase.Services.Interfaces;

public interface IWishlistService
{
    Task<List<WishlistItem>> GetByUserIdAsync(string userId);

    Task<bool> IsWishlistedAsync(int productId, string userId);

    Task<OperationResult> AddAsync(int productId, string userId);

    Task<OperationResult> RemoveAsync(int productId, string userId);
}
