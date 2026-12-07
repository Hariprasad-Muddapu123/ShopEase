namespace ShopEase.Contracts.Inventory;

public sealed record InventoryReservationRequest(
    string ReservationId,
    IReadOnlyCollection<InventoryRequestItem> Items);
