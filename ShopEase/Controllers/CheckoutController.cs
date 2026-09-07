using Microsoft.AspNetCore.Authorization;
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ShopEase.Data;
using ShopEase.Extensions;
using ShopEase.Models;
using ShopEase.ViewModels;

namespace ShopEase.Controllers;

[Authorize]
public class CheckoutController : Controller
{
    private const string CartSessionKey = "ShoppingCart";

    private readonly ApplicationDbContext _context;

    public CheckoutController(ApplicationDbContext context)
    {
        _context = context;
    }

    [HttpGet]
    public IActionResult Index()
    {
        var cart = GetCart();

        if (cart.Count == 0)
        {
            return RedirectToAction("Index", "Cart");
        }

        ViewBag.CartTotal = cart.Sum(item => item.Total);

        return View(new CheckoutViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Index(
        CheckoutViewModel checkout)
    {
        var cart = GetCart();

        if (cart.Count == 0)
        {
            ModelState.AddModelError(
                string.Empty,
                "Your shopping cart is empty.");
        }

        if (!ModelState.IsValid)
        {
            ViewBag.CartTotal = cart.Sum(item => item.Total);
            return View(checkout);
        }

        await using var transaction =
            await _context.Database.BeginTransactionAsync();

        try
        {
            foreach (var cartItem in cart)
            {
                var product = await _context.Products
                    .FirstOrDefaultAsync(product =>
                        product.Id == cartItem.ProductId);

                if (product is null ||
                    !product.IsActive ||
                    product.StockQuantity < cartItem.Quantity)
                {
                    ModelState.AddModelError(
                        string.Empty,
                        $"{cartItem.ProductName} does not have sufficient stock.");

                    ViewBag.CartTotal = cart.Sum(item => item.Total);
                    return View(checkout);
                }

                product.StockQuantity -= cartItem.Quantity;
            }

            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (string.IsNullOrWhiteSpace(userId))
            {
                return Challenge();
            }

            var order = new Order
            {
                UserId = userId,
                CustomerName = checkout.CustomerName,
                Email = checkout.Email,
                Phone = checkout.Phone,
                Address = checkout.Address,
                City = checkout.City,
                State = checkout.State,
                PostalCode = checkout.PostalCode,
                OrderDate = DateTime.UtcNow,
                TotalAmount = cart.Sum(item => item.Total),
                Status = "Placed",
                OrderItems = cart.Select(item => new OrderItem
                {
                    ProductId = item.ProductId,
                    ProductName = item.ProductName,
                    Price = item.Price,
                    Quantity = item.Quantity,
                    Total = item.Total
                }).ToList()
            };

            _context.Orders.Add(order);
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            HttpContext.Session.Remove(CartSessionKey);

            return RedirectToAction(
                nameof(Confirmation),
                new { orderId = order.Id });
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task<IActionResult> Confirmation(int orderId)
    {
        var order = await _context.Orders
            .Include(order => order.OrderItems)
            .FirstOrDefaultAsync(order => order.Id == orderId);

        if (order is null)
        {
            return NotFound();
        }

        return View(order);
    }

    private List<CartItem> GetCart()
    {
        return HttpContext.Session
            .GetObject<List<CartItem>>(CartSessionKey) ?? [];
    }
}