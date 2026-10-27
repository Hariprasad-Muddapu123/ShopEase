namespace ShopEase.Services.Results;

public sealed record CartOperationResult(
    bool Succeeded,
    string Message)
{
    public static CartOperationResult Success(string message) =>
        new(true, message);

    public static CartOperationResult Failure(string message) =>
        new(false, message);
}
