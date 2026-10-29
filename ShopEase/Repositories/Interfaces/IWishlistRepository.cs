using ShopEase.Models;

namespace ShopEase.Repositories.Interfaces;

public interface IWishlistRepository
{
    Task<List<WishlistItem>> GetByUserIdAsync(string userId);

    Task<WishlistItem?> GetByProductAndUserAsync(int productId, string userId);

    Task AddAsync(WishlistItem item);

    void Remove(WishlistItem item);
}
