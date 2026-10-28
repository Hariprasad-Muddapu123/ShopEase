namespace ShopEase.Services.Results;

public sealed record UpdateOrderStatusResult(
    bool Succeeded,
    string? ErrorMessage)
{
    public static UpdateOrderStatusResult Success() => new(true, null);

    public static UpdateOrderStatusResult Failure(string errorMessage) =>
        new(false, errorMessage);
}
