namespace ShopEase.Contracts.Inventory;

public sealed record InventoryProductSnapshot(
    int ProductId,
    string ProductName,
    decimal Price,
    int Quantity);
