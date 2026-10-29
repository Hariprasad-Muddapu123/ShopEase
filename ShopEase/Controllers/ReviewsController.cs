using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShopEase.Services.Interfaces;
using ShopEase.ViewModels;

namespace ShopEase.Controllers;

[Authorize]
public class ReviewsController(
    IProductReviewService productReviewService,
    IProductService productService) : Controller
{
    private readonly IProductReviewService _productReviewService = productReviewService;
    private readonly IProductService _productService = productService;

    [HttpGet]
    public async Task<IActionResult> Create(int productId, string? returnUrl)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Challenge();
        }

        if (!await _productReviewService.CanReviewAsync(productId, userId))
        {
            TempData["ErrorMessage"] =
                "You can review this product after its order is delivered.";
            return RedirectToAction("Index", "Orders");
        }

        var product = await _productService.GetActiveByIdAsync(productId);
        if (product is null)
        {
            return NotFound();
        }

        return View(new ProductReviewPageViewModel
        {
            ProductId = product.Id,
            ProductName = product.Name,
            ReturnUrl = Url.IsLocalUrl(returnUrl) ? returnUrl! : "/Orders"
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(
        int productId,
        [Bind(Prefix = "Review")] ProductReviewInputViewModel review,
        string? returnUrl)
    {
        if (!ModelState.IsValid)
        {
            TempData["ErrorMessage"] = "Please provide a rating and review comment.";
            return LocalRedirectOrDetails(returnUrl, productId);
        }

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Challenge();
        }

        var result = await _productReviewService.SaveAsync(productId, userId, review);
        TempData[result.Succeeded ? "SuccessMessage" : "ErrorMessage"] = result.Message;

        return LocalRedirectOrDetails(returnUrl, productId);
    }

    private IActionResult LocalRedirectOrDetails(string? returnUrl, int productId)
    {
        return Url.IsLocalUrl(returnUrl)
            ? LocalRedirect(returnUrl)
            : RedirectToAction("Details", "Products", new { id = productId });
    }
}
