namespace ShopEase.ViewModels;

public class ProductReviewPageViewModel
{
    public int ProductId { get; init; }

    public string ProductName { get; init; } = string.Empty;

    public string ReturnUrl { get; init; } = "/Orders";

    public ProductReviewInputViewModel Review { get; init; } = new();
}
