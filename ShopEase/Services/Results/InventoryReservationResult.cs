using ShopEase.Contracts.Inventory;

namespace ShopEase.Services.Results;

public sealed class InventoryReservationResult
{
    public bool Succeeded { get; init; }

    public string ErrorMessage { get; init; } = string.Empty;

    public List<InventoryProductSnapshot> Items { get; init; } = [];

    public static InventoryReservationResult Success(
        IEnumerable<InventoryProductSnapshot> items) =>
        new()
        {
            Succeeded = true,
            Items = items.ToList()
        };

    public static InventoryReservationResult Failure(string errorMessage) =>
        new()
        {
            ErrorMessage = errorMessage
        };
}
