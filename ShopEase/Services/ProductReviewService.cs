using ShopEase.Models;
using ShopEase.Repositories.Interfaces;
using ShopEase.Services.Interfaces;
using ShopEase.Services.Results;
using ShopEase.ViewModels;

namespace ShopEase.Services;

public class ProductReviewService(
    IProductRepository productRepository,
    IOrderRepository orderRepository,
    IProductReviewRepository productReviewRepository,
    IUnitOfWork unitOfWork) : IProductReviewService
{
    private readonly IProductRepository _productRepository = productRepository;
    private readonly IOrderRepository _orderRepository = orderRepository;
    private readonly IProductReviewRepository _productReviewRepository =
        productReviewRepository;
    private readonly IUnitOfWork _unitOfWork = unitOfWork;

    public Task<List<ProductReview>> GetByProductIdAsync(int productId)
    {
        return _productReviewRepository.GetByProductIdAsync(productId);
    }

    public Task<bool> CanReviewAsync(int productId, string userId)
    {
        return _orderRepository.HasDeliveredProductAsync(userId, productId);
    }

    public async Task<OperationResult> SaveAsync(
        int productId,
        string userId,
        ProductReviewInputViewModel review)
    {
        if (!await CanReviewAsync(productId, userId))
        {
            return OperationResult.Failure(
                "You can review this product only after its order is delivered.");
        }

        var product = await _productRepository.GetActiveByIdAsync(productId);
        if (product is null)
        {
            return OperationResult.Failure("This product is no longer available for reviews.");
        }

        var existingReview = await _productReviewRepository
            .GetByProductAndUserAsync(productId, userId);
        var now = DateTime.UtcNow;

        if (existingReview is null)
        {
            await _productReviewRepository.AddAsync(new ProductReview
            {
                ProductId = productId,
                UserId = userId,
                Rating = review.Rating,
                Comment = review.Comment.Trim(),
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            });
        }
        else
        {
            existingReview.Rating = review.Rating;
            existingReview.Comment = review.Comment.Trim();
            existingReview.UpdatedAtUtc = now;
        }

        await _unitOfWork.SaveChangesAsync();
        return OperationResult.Success("Your review has been saved.");
    }
}
