using ShopEase.Models;

namespace ShopEase.ViewModels;

public class CartViewModel
{
    public List<CartItem> Items { get; set; } = [];

    public decimal GrandTotal => Items.Sum(item => item.Total);

    public int TotalQuantity => Items.Sum(item => item.Quantity);
}