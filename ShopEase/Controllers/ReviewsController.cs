using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShopEase.Services.Interfaces;
using ShopEase.ViewModels;

namespace ShopEase.Controllers;

/// <summary>
/// Lets customers write or update a product review once their order has been delivered.
/// </summary>
[Authorize]
public class ReviewsController( IProductReviewService productReviewService, IProductService productService) : Controller
{
    private readonly IProductReviewService _productReviewService = productReviewService;
    private readonly IProductService _productService = productService;

    /// <summary>
    /// Opens the review form for a product the customer has received.
    /// </summary>
    /// <param name="productId">The ID of the product to review.</param>
    /// <param name="returnUrl">The local page to revisit after the review. Defaults to order history.</param>
    /// <returns>
    /// The review form, or a redirect to order history if the customer is ineligible.
    /// Returns HTTP 404 for an unavailable product or a sign-in challenge if the user ID is missing.
    /// </returns>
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
            TempData["ErrorMessage"] = "You can review this product after its order is delivered.";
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

    /// <summary>
    /// Creates or updates the customer's review for a delivered product.
    /// </summary>
    /// <param name="productId">The ID of the product being reviewed.</param>
    /// <param name="review">The rating and comment from the review form.</param>
    /// <param name="returnUrl">The preferred local destination after submitting the form.</param>
    /// <returns>
    /// A redirect to the local return URL or product page with a success or error message.
    /// A missing user ID on a valid submission triggers a sign-in challenge.
    /// </returns>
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
        return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : RedirectToAction("Details", "Products", new { id = productId });
    }
}
