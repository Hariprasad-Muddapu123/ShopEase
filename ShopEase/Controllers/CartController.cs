using Microsoft.AspNetCore.Mvc;
using ShopEase.Data;
using ShopEase.Extensions;
using ShopEase.Models;
using ShopEase.ViewModels;

namespace ShopEase.Controllers;

public class CartController : Controller
{
    private const string CartSessionKey = "ShoppingCart";

    private readonly ApplicationDbContext _context;

    public CartController(ApplicationDbContext context)
    {
        _context = context;
    }

    public IActionResult Index()
    {
        var cart = GetCart();

        return View(new CartViewModel
        {
            Items = cart
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Add(int productId, int quantity = 1)
    {
        var product = await _context.Products.FindAsync(productId);

        if (product is null ||
            !product.IsActive ||
            product.StockQuantity <= 0)
        {
            TempData["ErrorMessage"] = "The selected product is unavailable.";
            return RedirectToAction("Index", "Products");
        }

        quantity = Math.Max(1, quantity);

        var cart = GetCart();
        var existingItem = cart.FirstOrDefault(item =>
            item.ProductId == productId);

        if (existingItem is null)
        {
            cart.Add(new CartItem
            {
                ProductId = product.Id,
                ProductName = product.Name,
                ImageUrl = product.ImageUrl,
                Price = product.Price,
                Quantity = Math.Min(quantity, product.StockQuantity)
            });
        }
        else
        {
            existingItem.Quantity = Math.Min(
                existingItem.Quantity + quantity,
                product.StockQuantity);
        }

        SaveCart(cart);

        TempData["SuccessMessage"] = $"{product.Name} added to cart.";

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Update(int productId, int quantity)
    {
        var cart = GetCart();
        var item = cart.FirstOrDefault(cartItem =>
            cartItem.ProductId == productId);

        if (item is null)
        {
            return RedirectToAction(nameof(Index));
        }

        if (quantity <= 0)
        {
            cart.Remove(item);
        }
        else
        {
            var product = await _context.Products.FindAsync(productId);

            if (product is not null)
            {
                item.Quantity = Math.Min(
                    quantity,
                    product.StockQuantity);
            }
        }

        SaveCart(cart);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Remove(int productId)
    {
        var cart = GetCart();

        cart.RemoveAll(item =>
            item.ProductId == productId);

        SaveCart(cart);

        return RedirectToAction(nameof(Index));
    }

    private List<CartItem> GetCart()
    {
        return HttpContext.Session
            .GetObject<List<CartItem>>(CartSessionKey) ?? [];
    }

    private void SaveCart(List<CartItem> cart)
    {
        HttpContext.Session.SetObject(CartSessionKey, cart);
    }
}