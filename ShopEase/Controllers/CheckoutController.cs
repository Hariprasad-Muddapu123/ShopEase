using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShopEase.Services.Interfaces;
using ShopEase.ViewModels;

namespace ShopEase.Controllers;

[Authorize]
public class CheckoutController : Controller
{
    private readonly ICartService _cartService;
    private readonly IOrderService _orderService;
    private readonly IProfileService _profileService;

    public CheckoutController(
        ICartService cartService,
        IOrderService orderService,
        IProfileService profileService)
    {
        _cartService = cartService;
        _orderService = orderService;
        _profileService = profileService;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var cart = _cartService.GetCart();

        if (cart.Items.Count == 0)
        {
            return RedirectToAction("Index", "Cart");
        }

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Challenge();
        }

        var checkout = await _profileService.GetCheckoutDefaultsAsync(userId)
            ?? new CheckoutViewModel();

        ViewBag.CartTotal = cart.GrandTotal;
        return View(checkout);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Index(CheckoutViewModel checkout)
    {
        var cartItems = _cartService.GetItems();

        if (cartItems.Count == 0)
        {
            ModelState.AddModelError(
                string.Empty,
                "Your shopping cart is empty.");
        }

        if (!ModelState.IsValid)
        {
            ViewBag.CartTotal = cartItems.Sum(item => item.Total);
            return View(checkout);
        }

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrWhiteSpace(userId))
        {
            return Challenge();
        }

        var result = await _orderService.PlaceOrderAsync(
            userId,
            checkout,
            cartItems);

        if (!result.Succeeded)
        {
            ModelState.AddModelError(
                string.Empty,
                result.ErrorMessage ?? "The order could not be placed.");

            ViewBag.CartTotal = cartItems.Sum(item => item.Total);
            return View(checkout);
        }

        _cartService.Clear();

        return RedirectToAction(
            nameof(Confirmation),
            new { orderId = result.OrderId });
    }

    [HttpGet]
    public async Task<IActionResult> Confirmation(int orderId)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrWhiteSpace(userId))
        {
            return Challenge();
        }

        var order = await _orderService.GetOrderAsync(
            orderId,
            userId,
            User.IsInRole("Admin"));

        if (order is null)
        {
            return NotFound();
        }

        return View(order);
    }
}
