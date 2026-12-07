using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShopEase.Services.Interfaces;

namespace ShopEase.Controllers;

/// <summary>
/// Shows the signed-in customer their order history.
/// </summary>
[Authorize]
public class OrdersController(IOrderService orderService) : Controller
{
    private readonly IOrderService _orderService = orderService;

    /// <summary>
    /// Lists orders placed by the current customer.
    /// </summary>
    /// <returns>The customer's order history, or a sign-in challenge if the user ID is missing.</returns>
    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrWhiteSpace(userId))
        {
            return Challenge();
        }

        var orders = await _orderService.GetOrdersForUserAsync(userId);
        return View(orders);
    }
}
