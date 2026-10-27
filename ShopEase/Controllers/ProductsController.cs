using Microsoft.AspNetCore.Mvc;
using ShopEase.Services.Interfaces;
using ShopEase.ViewModels;

namespace ShopEase.Controllers;

public class ProductsController : Controller
{
    private readonly IProductService _productService;

    public ProductsController(IProductService productService)
    {
        _productService = productService;
    }

    public async Task<IActionResult> Index(
        string? searchTerm,
        string? category)
    {
        var model = new ProductListViewModel
        {
            Products = await _productService.SearchAsync(
                searchTerm,
                category),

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

        return View(product);
    }
}
