using Microsoft.EntityFrameworkCore;
using ShopEase.Data;
using ShopEase.Models;
using ShopEase.Repositories.Interfaces;

namespace ShopEase.Repositories;

public class ProductReviewRepository(ApplicationDbContext context) : IProductReviewRepository
{
    private readonly ApplicationDbContext _context = context;

    public Task<List<ProductReview>> GetByProductIdAsync(int productId)
    {
        return _context.ProductReviews
            .AsNoTracking()
            .Include(review => review.User)
            .Where(review => review.ProductId == productId)
            .OrderByDescending(review => review.UpdatedAtUtc)
            .ToListAsync();
    }

    public Task<ProductReview?> GetByProductAndUserAsync(int productId, string userId)
    {
        return _context.ProductReviews
            .FirstOrDefaultAsync(review =>
                review.ProductId == productId && review.UserId == userId);
    }

    public Task AddAsync(ProductReview review)
    {
        return _context.ProductReviews.AddAsync(review).AsTask();
    }
}
