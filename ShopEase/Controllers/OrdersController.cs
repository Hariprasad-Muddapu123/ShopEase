using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShopEase.Services.Interfaces;

namespace ShopEase.Controllers;

[Authorize]
public class OrdersController(IOrderService orderService) : Controller
{
    private readonly IOrderService _orderService = orderService;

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
