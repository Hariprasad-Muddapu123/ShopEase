using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ShopEase.Data;
using ShopEase.ViewModels;

namespace ShopEase.Controllers;

public class ProductsController : Controller
{
    private readonly ApplicationDbContext _context;

    public ProductsController(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<IActionResult> Index(
        string? searchTerm,
        string? category)
    {
        var query = _context.Products
            .Where(product => product.IsActive)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            query = query.Where(product =>
                product.Name.Contains(searchTerm) ||
                product.Description.Contains(searchTerm));
        }

        if (!string.IsNullOrWhiteSpace(category))
        {
            query = query.Where(product =>
                product.Category == category);
        }

        var model = new ProductListViewModel
        {
            Products = await query
                .OrderBy(product => product.Name)
                .ToListAsync(),

            Categories = await _context.Products
                .Where(product => product.IsActive)
                .Select(product => product.Category)
                .Distinct()
                .OrderBy(categoryName => categoryName)
                .ToListAsync(),

            SearchTerm = searchTerm ?? string.Empty,
            SelectedCategory = category ?? string.Empty
        };

        return View(model);
    }

    public async Task<IActionResult> Details(int id)
    {
        var product = await _context.Products
            .FirstOrDefaultAsync(product =>
                product.Id == id && product.IsActive);

        if (product is null)
        {
            return NotFound();
        }

        return View(product);
    }
}