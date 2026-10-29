using ShopEase.Models;

namespace ShopEase.ViewModels;

public class ProductDetailsViewModel
{
    public Product Product { get; init; } = null!;

    public IReadOnlyList<ProductReview> Reviews { get; init; } = [];

    public bool IsWishlisted { get; init; }

    public double? AverageRating => Reviews.Count == 0
        ? null
        : Reviews.Average(review => review.Rating);
}
