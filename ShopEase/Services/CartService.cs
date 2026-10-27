using ShopEase.Extensions;
using ShopEase.Models;
using ShopEase.Services.Interfaces;
using ShopEase.Services.Results;
using ShopEase.ViewModels;

namespace ShopEase.Services;

public class CartService : ICartService
{
    private const string CartSessionKey = "ShoppingCart";

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IProductService _productService;

    public CartService(
        IHttpContextAccessor httpContextAccessor,
        IProductService productService)
    {
        _httpContextAccessor = httpContextAccessor;
        _productService = productService;
    }

    public CartViewModel GetCart()
    {
        return new CartViewModel
        {
            Items = ReadCart()
        };
    }

    public IReadOnlyList<CartItem> GetItems()
    {
        return ReadCart();
    }

    public async Task<CartOperationResult> AddAsync(
        int productId,
        int quantity)
    {
        var product = await _productService.GetActiveByIdAsync(productId);

        if (product is null || product.StockQuantity <= 0)
        {
            return CartOperationResult.Failure(
                "The selected product is unavailable.");
        }

        quantity = Math.Max(1, quantity);

        var cart = ReadCart();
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
            existingItem.ProductName = product.Name;
            existingItem.ImageUrl = product.ImageUrl;
            existingItem.Price = product.Price;
            existingItem.Quantity = Math.Min(
                existingItem.Quantity + quantity,
                product.StockQuantity);
        }

        SaveCart(cart);

        return CartOperationResult.Success(
            $"{product.Name} added to cart.");
    }

    public async Task<CartOperationResult> UpdateAsync(
        int productId,
        int quantity)
    {
        var cart = ReadCart();
        var item = cart.FirstOrDefault(cartItem =>
            cartItem.ProductId == productId);

        if (item is null)
        {
            return CartOperationResult.Failure(
                "The selected cart item could not be found.");
        }

        if (quantity <= 0)
        {
            cart.Remove(item);
            SaveCart(cart);

            return CartOperationResult.Success("Cart updated.");
        }

        var product = await _productService.GetActiveByIdAsync(productId);

        if (product is null || product.StockQuantity <= 0)
        {
            return CartOperationResult.Failure(
                "The selected product is unavailable.");
        }

        item.ProductName = product.Name;
        item.ImageUrl = product.ImageUrl;
        item.Price = product.Price;
        item.Quantity = Math.Min(quantity, product.StockQuantity);

        SaveCart(cart);
        return CartOperationResult.Success("Cart updated.");
    }

    public void Remove(int productId)
    {
        var cart = ReadCart();
        cart.RemoveAll(item => item.ProductId == productId);
        SaveCart(cart);
    }

    public void Clear()
    {
        Session.Remove(CartSessionKey);
    }

    private ISession Session =>
        _httpContextAccessor.HttpContext?.Session
        ?? throw new InvalidOperationException(
            "An active HTTP session is required to use the cart.");

    private List<CartItem> ReadCart()
    {
        return Session.GetObject<List<CartItem>>(CartSessionKey) ?? [];
    }

    private void SaveCart(List<CartItem> cart)
    {
        Session.SetObject(CartSessionKey, cart);
    }
}
