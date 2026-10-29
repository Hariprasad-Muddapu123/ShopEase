using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShopEase.Services.Interfaces;

namespace ShopEase.Controllers;

[Authorize]
public class WishlistController(IWishlistService wishlistService) : Controller
{
    private readonly IWishlistService _wishlistService = wishlistService;

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        return View(await _wishlistService.GetByUserIdAsync(GetUserId()));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Add(int productId, string? returnUrl)
    {
        var result = await _wishlistService.AddAsync(productId, GetUserId());
        TempData[result.Succeeded ? "SuccessMessage" : "ErrorMessage"] = result.Message;

        return LocalRedirectOrDetails(returnUrl, productId);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Remove(int productId)
    {
        var result = await _wishlistService.RemoveAsync(productId, GetUserId());
        TempData[result.Succeeded ? "SuccessMessage" : "ErrorMessage"] = result.Message;
        return RedirectToAction(nameof(Index));
    }

    private string GetUserId() =>
        User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    private IActionResult LocalRedirectOrDetails(string? returnUrl, int productId)
    {
        return Url.IsLocalUrl(returnUrl)
            ? LocalRedirect(returnUrl)
            : RedirectToAction("Details", "Products", new { id = productId });
    }
}
