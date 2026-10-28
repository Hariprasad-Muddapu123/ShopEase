namespace ShopEase.Models;

public static class OrderStatuses
{
    public const string Placed = "Placed";
    public const string Processing = "Processing";
    public const string Shipped = "Shipped";
    public const string Delivered = "Delivered";
    public const string Cancelled = "Cancelled";

    public static IReadOnlyList<string> All { get; } =
    [
        Placed,
        Processing,
        Shipped,
        Delivered,
        Cancelled
    ];

    public static IReadOnlyList<string> GetNextStatuses(string currentStatus)
    {
        return currentStatus switch
        {
            Placed => [Processing, Cancelled],
            Processing => [Shipped, Cancelled],
            Shipped => [Delivered],
            _ => []
        };
    }

    public static bool CanTransition(string currentStatus, string nextStatus)
    {
        return GetNextStatuses(currentStatus).Contains(nextStatus);
    }
}
