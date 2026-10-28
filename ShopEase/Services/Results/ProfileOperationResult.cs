namespace ShopEase.Services.Results;

public sealed record ProfileOperationResult(
    bool Succeeded,
    string? ErrorMessage)
{
    public static ProfileOperationResult Success() => new(true, null);

    public static ProfileOperationResult Failure(string errorMessage) =>
        new(false, errorMessage);
}
