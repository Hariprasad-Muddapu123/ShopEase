using System.Diagnostics;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using ShopEase.Models;
using ShopEase.Services.Interfaces;

namespace ShopEase.Controllers;

/// <summary>
/// Shows featured products on the home page and serves the privacy and error pages.
/// </summary>
public class HomeController( IProductService productService, ILogger<HomeController> logger) : Controller
{
    private readonly IProductService _productService = productService;
    private readonly ILogger<HomeController> _logger = logger;

    /// <summary>
    /// Highlights featured products on the storefront.
    /// </summary>
    /// <returns>The home page with the featured product list.</returns>
    public async Task<IActionResult> Index()
    {
        var featuredProducts = await _productService.GetFeaturedAsync(4);

        return View(featuredProducts);
    }

    /// <summary>
    /// Displays the store's privacy information.
    /// </summary>
    /// <returns>The privacy page.</returns>
    public IActionResult Privacy()
    {
        return View();
    }

    /// <summary>
    /// Shows the request ID and logs the exception when one is available.
    /// </summary>
    /// <returns>The error page with the request ID.</returns>
    [ResponseCache( Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        var exceptionFeature = HttpContext.Features.Get<IExceptionHandlerPathFeature>();
        var requestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier;

        if (exceptionFeature is not null)
        {
            _logger.LogError( exceptionFeature.Error, "Unhandled exception while processing {RequestPath}. RequestId: {RequestId}", exceptionFeature.Path, requestId);
        }

        return View(new ErrorViewModel
        {
            RequestId = requestId
        });
    }
}
