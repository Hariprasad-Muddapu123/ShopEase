using ShopEase.Models;

namespace ShopEase.ViewModels;

public class ProductListViewModel
{
    public List<Product> Products { get; set; } = [];

    public List<string> Categories { get; set; } = [];

    public string SearchTerm { get; set; } = string.Empty;

    public string SelectedCategory { get; set; } = string.Empty;
}