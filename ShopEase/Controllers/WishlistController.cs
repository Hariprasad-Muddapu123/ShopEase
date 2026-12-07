using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShopEase.Services.Interfaces;

namespace ShopEase.Controllers;

/// <summary>
/// Lets signed-in shoppers save products for later and manage their saved list.
/// </summary>
[Authorize]
public class WishlistController(IWishlistService wishlistService) : Controller
{
    private readonly IWishlistService _wishlistService = wishlistService;

    /// <summary>
    /// Shows the products the current shopper has saved for later.
    /// </summary>
    /// <returns>The shopper's wishlist page.</returns>
    [HttpGet]
    public async Task<IActionResult> Index()
    {
        return View(await _wishlistService.GetByUserIdAsync(GetUserId()));
    }

    /// <summary>
    /// Saves a product to the shopper's wishlist.
    /// </summary>
    /// <param name="productId">The ID of the product to save.</param>
    /// <param name="returnUrl">The preferred local destination after saving the product.</param>
    /// <returns>A redirect to the local return URL, or to the product page if no local URL was supplied.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Add(int productId, string? returnUrl)
    {
        var result = await _wishlistService.AddAsync(productId, GetUserId());
        TempData[result.Succeeded ? "SuccessMessage" : "ErrorMessage"] = result.Message;

        return LocalRedirectOrDetails(returnUrl, productId);
    }

    /// <summary>
    /// Removes a saved product from the shopper's wishlist.
    /// </summary>
    /// <param name="productId">The ID of the saved product to remove.</param>
    /// <returns>A redirect to the wishlist with a success or error message.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Remove(int productId)
    {
        var result = await _wishlistService.RemoveAsync(productId, GetUserId());
        TempData[result.Succeeded ? "SuccessMessage" : "ErrorMessage"] = result.Message;
        return RedirectToAction(nameof(Index));
    }

    private string GetUserId() => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    private IActionResult LocalRedirectOrDetails(string? returnUrl, int productId)
    {
        return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : RedirectToAction("Details", "Products", new { id = productId });
    }
}
