using System.Diagnostics;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using ShopEase.Models;
using ShopEase.Services.Interfaces;

namespace ShopEase.Controllers;

public class HomeController : Controller
{
    private readonly IProductService _productService;
    private readonly ILogger<HomeController> _logger;

    public HomeController(
        IProductService productService,
        ILogger<HomeController> logger)
    {
        _productService = productService;
        _logger = logger;
    }

    public async Task<IActionResult> Index()
    {
        var featuredProducts =
            await _productService.GetFeaturedAsync(4);

        return View(featuredProducts);
    }

    public IActionResult Privacy()
    {
        return View();
    }

    [ResponseCache(
        Duration = 0,
        Location = ResponseCacheLocation.None,
        NoStore = true)]
    public IActionResult Error()
    {
        var exceptionFeature = HttpContext.Features
            .Get<IExceptionHandlerPathFeature>();
        var requestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier;

        if (exceptionFeature is not null)
        {
            _logger.LogError(
                exceptionFeature.Error,
                "Unhandled exception while processing {RequestPath}. RequestId: {RequestId}",
                exceptionFeature.Path,
                requestId);
        }

        return View(new ErrorViewModel
        {
            RequestId = requestId
        });
    }
}
