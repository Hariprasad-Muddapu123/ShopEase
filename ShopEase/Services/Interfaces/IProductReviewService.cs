using ShopEase.Models;
using ShopEase.Services.Results;
using ShopEase.ViewModels;

namespace ShopEase.Services.Interfaces;

public interface IProductReviewService
{
    Task<List<ProductReview>> GetByProductIdAsync(int productId);

    Task<bool> CanReviewAsync(int productId, string userId);

    Task<OperationResult> SaveAsync(
        int productId,
        string userId,
        ProductReviewInputViewModel review);
}
