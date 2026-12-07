using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShopEase.Services.Interfaces;

namespace ShopEase.Controllers;

public class CartController( ICartService cartService, IWishlistService wishlistService) : Controller
{
    private readonly ICartService _cartService = cartService;
    private readonly IWishlistService _wishlistService = wishlistService;

    public async Task<IActionResult> Index()
    {
        return View(await _cartService.GetCartAsync());
    }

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

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Remove(int productId)
    {
        await _cartService.RemoveAsync(productId);
        return RedirectToAction(nameof(Index));
    }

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
