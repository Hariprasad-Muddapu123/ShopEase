using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using ShopEase.Services.Interfaces;
using ShopEase.ViewModels;

namespace ShopEase.Controllers;

/// <summary>
/// Lets shoppers browse the catalog and see reviews and wishlist status on each product page.
/// </summary>
public class ProductsController( IProductService productService, IProductReviewService productReviewService, IWishlistService wishlistService) : Controller
{
    private readonly IProductService _productService = productService;
    private readonly IProductReviewService _productReviewService = productReviewService;
    private readonly IWishlistService _wishlistService = wishlistService;

    /// <summary>
    /// Filters the public catalog by search text and category.
    /// </summary>
    /// <param name="searchTerm">Optional text to match in product names or descriptions.</param>
    /// <param name="category">The category to show, or blank for all categories.</param>
    /// <returns>The catalog page with matching products and the available categories.</returns>
    public async Task<IActionResult> Index(string? searchTerm, string? category)
    {
        var model = new ProductListViewModel
        {
            Products = await _productService.SearchAsync(searchTerm, category),
            Categories = await _productService.GetCategoriesAsync(),
            SearchTerm = searchTerm ?? string.Empty,
            SelectedCategory = category ?? string.Empty
        };

        return View(model);
    }

    /// <summary>
    /// Shows a product's details, reviews, and whether the shopper has saved it.
    /// </summary>
    /// <param name="id">The product ID.</param>
    /// <returns>The product page, or HTTP 404 if the product is missing or inactive.</returns>
    public async Task<IActionResult> Details(int id)
    {
        var product = await _productService.GetActiveByIdAsync(id);
        if (product is null)
        {
            return NotFound();
        }

        var reviews = await _productReviewService.GetByProductIdAsync(id);
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var isWishlisted = !string.IsNullOrWhiteSpace(userId) && await _wishlistService.IsWishlistedAsync(id, userId);

        return View(new ProductDetailsViewModel
        {
            Product = product,
            Reviews = reviews,
            IsWishlisted = isWishlisted
        });
    }
}
