namespace ShopEase.Contracts.Inventory;

public sealed record InventoryRestockRequest(
    string OperationId,
    IReadOnlyCollection<InventoryRequestItem> Items);
