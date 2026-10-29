using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using ShopEase.Services.Interfaces;
using ShopEase.ViewModels;

namespace ShopEase.Controllers;

public class ProductsController(
    IProductService productService,
    IProductReviewService productReviewService,
    IWishlistService wishlistService) : Controller
{
    private readonly IProductService _productService = productService;
    private readonly IProductReviewService _productReviewService = productReviewService;
    private readonly IWishlistService _wishlistService = wishlistService;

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

    public async Task<IActionResult> Details(int id)
    {
        var product = await _productService.GetActiveByIdAsync(id);
        if (product is null)
        {
            return NotFound();
        }

        var reviews = await _productReviewService.GetByProductIdAsync(id);
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var isWishlisted = !string.IsNullOrWhiteSpace(userId) &&
                          await _wishlistService.IsWishlistedAsync(id, userId);

        return View(new ProductDetailsViewModel
        {
            Product = product,
            Reviews = reviews,
            IsWishlisted = isWishlisted
        });
    }
}
