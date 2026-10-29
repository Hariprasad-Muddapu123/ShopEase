using Microsoft.EntityFrameworkCore;
using ShopEase.Data;
using ShopEase.Models;
using ShopEase.Repositories.Interfaces;

namespace ShopEase.Repositories;

public class WishlistRepository(ApplicationDbContext context) : IWishlistRepository
{
    private readonly ApplicationDbContext _context = context;

    public Task<List<WishlistItem>> GetByUserIdAsync(string userId)
    {
        return _context.WishlistItems
            .AsNoTracking()
            .Include(item => item.Product)
            .Where(item => item.UserId == userId)
            .OrderByDescending(item => item.CreatedAtUtc)
            .ToListAsync();
    }

    public Task<WishlistItem?> GetByProductAndUserAsync(int productId, string userId)
    {
        return _context.WishlistItems
            .FirstOrDefaultAsync(item =>
                item.ProductId == productId && item.UserId == userId);
    }

    public Task AddAsync(WishlistItem item)
    {
        return _context.WishlistItems.AddAsync(item).AsTask();
    }

    public void Remove(WishlistItem item)
    {
        _context.WishlistItems.Remove(item);
    }
}
