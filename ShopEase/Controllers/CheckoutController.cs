using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShopEase.Models;
using ShopEase.Services.Interfaces;
using ShopEase.Services.Results;
using ShopEase.ViewModels;

namespace ShopEase.Controllers;

[Authorize]
public class CheckoutController(
    ICartService cartService,
    IOrderService orderService,
    IProfileService profileService,
    ILogger<CheckoutController> logger) : Controller
{
    private const string PendingCheckoutKey = "PendingCheckoutId";
    private readonly ICartService _cartService = cartService;
    private readonly IOrderService _orderService = orderService;
    private readonly IProfileService _profileService = profileService;

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var cart = await _cartService.GetCartAsync();

        if (cart.Items.Count == 0)
        {
            return RedirectToAction("Index", "Cart");
        }

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Challenge();
        }

        var checkout = await _profileService.GetCheckoutDefaultsAsync(userId) ?? new CheckoutViewModel();
        checkout.CheckoutId = GetOrCreatePendingCheckout();

        ViewBag.CartTotal = cart.GrandTotal;
        return View(checkout);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Index(CheckoutViewModel checkout)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Challenge();
        }

        var hasCheckoutId = checkout.CheckoutId.GetValueOrDefault() != Guid.Empty;
        var isPendingCheckout = hasCheckoutId && checkout.CheckoutId == GetPendingCheckout();
        IReadOnlyList<CartItem> cartItems = isPendingCheckout || !hasCheckoutId
            ? await _cartService.GetItemsAsync()
            : [];
        if (!hasCheckoutId)
        {
            checkout.CheckoutId = GetOrCreatePendingCheckout();
            ModelState.Remove(nameof(CheckoutViewModel.CheckoutId));
            ModelState.AddModelError(string.Empty, "Your checkout form has expired. Review your details and try again.");
        }

        ViewBag.CartTotal = cartItems.Sum(item => item.Total);
        if (!ModelState.IsValid)
        {
            return View(checkout);
        }

        PlaceOrderResult result;
        try
        {
            result = await _orderService.PlaceOrderAsync(userId, checkout, cartItems);
        }
        catch (Exception exception) when (IsServiceFailure(exception))
        {
            logger.LogWarning(exception, "Could not confirm checkout {CheckoutId}.", checkout.CheckoutId);
            ModelState.AddModelError(string.Empty, "We couldn't confirm your order. Try again from this form.");
            return View(checkout);
        }

        if (!result.Succeeded)
        {
            if (!isPendingCheckout)
            {
                return RedirectToAction(nameof(Index));
            }

            ModelState.AddModelError(string.Empty, result.ErrorMessage ?? "The order could not be placed.");
            return View(checkout);
        }

        if (isPendingCheckout)
        {
            try
            {
                if (cartItems.Count > 0 && result.CartMatchesOrder)
                {
                    await _cartService.ClearAsync();
                }

                HttpContext.Session.Remove(PendingCheckoutKey);
            }
            catch (Exception exception) when (IsServiceFailure(exception))
            {
                logger.LogWarning(exception, "Order {OrderId} was saved but its cart could not be cleared.", result.OrderId);
                TempData["ErrorMessage"] = "Your order was placed. Return to checkout to retry clearing your cart.";
            }
        }

        return RedirectToAction( nameof(Confirmation), new { orderId = result.OrderId });
    }

    [HttpGet]
    public async Task<IActionResult> Confirmation(int orderId)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrWhiteSpace(userId))
        {
            return Challenge();
        }

        var order = await _orderService.GetOrderAsync( orderId, userId, User.IsInRole("Admin"));

        if (order is null)
        {
            return NotFound();
        }

        return View(order);
    }

    private Guid? GetPendingCheckout() =>
        Guid.TryParseExact(HttpContext.Session.GetString(PendingCheckoutKey), "N", out var checkoutId)
            ? checkoutId
            : null;

    private Guid GetOrCreatePendingCheckout()
    {
        if (GetPendingCheckout() is { } currentCheckout)
        {
            return currentCheckout;
        }

        var checkoutId = Guid.NewGuid();
        HttpContext.Session.SetString(PendingCheckoutKey, checkoutId.ToString("N"));
        return checkoutId;
    }

    private bool IsServiceFailure(Exception exception) =>
        exception is HttpRequestException ||
        (exception is TaskCanceledException && !HttpContext.RequestAborted.IsCancellationRequested);
}
