using ShopEase.Models;

namespace ShopEase.Repositories.Interfaces;

public interface IProductReviewRepository
{
    Task<List<ProductReview>> GetByProductIdAsync(int productId);

    Task<ProductReview?> GetByProductAndUserAsync(int productId, string userId);

    Task AddAsync(ProductReview review);
}
