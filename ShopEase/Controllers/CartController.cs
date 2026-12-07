using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShopEase.Services.Interfaces;

namespace ShopEase.Controllers;

/// <summary>
/// Handles cart items and lets signed-in shoppers move products to their wishlist.
/// </summary>
public class CartController( ICartService cartService, IWishlistService wishlistService) : Controller
{
    private readonly ICartService _cartService = cartService;
    private readonly IWishlistService _wishlistService = wishlistService;

    /// <summary>
    /// Shows the items in the shopper's cart.
    /// </summary>
    /// <returns>The cart page with quantities and totals.</returns>
    public async Task<IActionResult> Index()
    {
        return View(await _cartService.GetCartAsync());
    }

    /// <summary>
    /// Adds units of a product to the shopper's cart.
    /// </summary>
    /// <param name="productId">The ID of the product to add.</param>
    /// <param name="quantity">The number of units to add.</param>
    /// <returns>A redirect to the cart on success, or to the catalog if the product cannot be added.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Add(int productId, int quantity = 1)
    {
        var result = await _cartService.AddAsync(productId, quantity);

        if (!result.Succeeded)
        {
            TempData["ErrorMessage"] = result.Message;
            return RedirectToAction("Index", "Products");
        }

        TempData["SuccessMessage"] = result.Message;
        return RedirectToAction(nameof(Index));
    }

    /// <summary>
    /// Changes how many units of a cart item the shopper wants.
    /// </summary>
    /// <param name="productId">The product ID of the cart item.</param>
    /// <param name="quantity">The new quantity. Zero or less removes the item.</param>
    /// <returns>A redirect to the cart, with an error message if the change fails.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Update(int productId, int quantity)
    {
        var result = await _cartService.UpdateAsync(productId, quantity);

        if (!result.Succeeded)
        {
            TempData["ErrorMessage"] = result.Message;
        }

        return RedirectToAction(nameof(Index));
    }

    /// <summary>
    /// Removes the entire product line from the cart.
    /// </summary>
    /// <param name="productId">The ID of the product to remove.</param>
    /// <returns>A redirect to the cart.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Remove(int productId)
    {
        await _cartService.RemoveAsync(productId);
        return RedirectToAction(nameof(Index));
    }

    /// <summary>
    /// Saves a cart item to the wishlist before removing it from the cart.
    /// </summary>
    /// <param name="productId">The ID of the product to save for later.</param>
    /// <returns>A redirect to the cart with the result, or a sign-in challenge if the user ID is missing.</returns>
    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MoveToWishlist(int productId)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Challenge();
        }

        var result = await _wishlistService.AddAsync(productId, userId);
        if (result.Succeeded)
        {
            await _cartService.RemoveAsync(productId);
            TempData["SuccessMessage"] = "Product moved to your wishlist.";
        }
        else
        {
            TempData["ErrorMessage"] = result.Message;
        }

        return RedirectToAction(nameof(Index));
    }
}
