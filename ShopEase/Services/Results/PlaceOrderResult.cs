namespace ShopEase.Services.Results;

public sealed record PlaceOrderResult( bool Succeeded, int? OrderId, string? ErrorMessage)
{
    public bool CartMatchesOrder { get; init; } = true;

    public static PlaceOrderResult Success(int orderId) => new(true, orderId, null);

    public static PlaceOrderResult Failure(string errorMessage) => new(false, null, errorMessage);
}
