using ShopEase.Contracts.Inventory;
using ShopEase.Services.Results;

namespace ShopEase.Services.Interfaces;

public interface IInventoryService
{
    Task<InventoryReservationResult> ReserveAsync(
        string reservationId,
        IReadOnlyCollection<InventoryRequestItem> items);

    Task<bool> ReleaseAsync(string reservationId);

    Task<bool> ReinstateAsync(string reservationId);

    Task<bool> RestockAsync(
        string operationId,
        IReadOnlyCollection<InventoryRequestItem> items);

    Task<bool> UndoRestockAsync(
        string operationId,
        IReadOnlyCollection<InventoryRequestItem> items);
}
