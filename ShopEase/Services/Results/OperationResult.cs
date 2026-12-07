namespace ShopEase.Services.Results;

public sealed class OperationResult
{
    [System.Text.Json.Serialization.JsonConstructor]
    public OperationResult(bool succeeded, string? message)
    {
        Succeeded = succeeded;
        Message = message;
    }

    public bool Succeeded { get; }

    public string? Message { get; }

    public static OperationResult Success(string? message = null) => new(true, message);

    public static OperationResult Failure(string message) => new(false, message);
}
