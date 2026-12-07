using ShopEase.Contracts.Inventory;
using ShopEase.Models;
using ShopEase.Repositories.Interfaces;
using ShopEase.Services.Interfaces;
using ShopEase.Services.Results;

namespace ShopEase.Services;

public sealed class LegacyRepositoryInventoryService(
    IProductRepository productRepository) : IInventoryService
{
    private readonly IProductRepository _productRepository = productRepository;
    private readonly Dictionary<string, ReservationState> _reservations = [];
    private readonly HashSet<string> _restockOperations = [];

    public async Task<InventoryReservationResult> ReserveAsync(
        string reservationId,
        IReadOnlyCollection<InventoryRequestItem> items)
    {
        if (_reservations.TryGetValue(reservationId, out var existing))
        {
            return existing.Released
                ? InventoryReservationResult.Failure(
                    "The inventory reservation has already been released.")
                : InventoryReservationResult.Success(existing.Items);
        }

        var requestedItems = items
            .GroupBy(item => item.ProductId)
            .Select(group => new InventoryRequestItem(
                group.Key,
                group.Sum(item => item.Quantity)))
            .ToList();
        var products = await _productRepository.GetByIdsAsync(
            requestedItems.Select(item => item.ProductId));
        var productsById = products.ToDictionary(product => product.Id);
        var reserved = new List<InventoryRequestItem>();

        foreach (var item in requestedItems)
        {
            if (!productsById.TryGetValue(item.ProductId, out var product) ||
                !product.IsActive ||
                item.Quantity <= 0 ||
                !await _productRepository.TryDecreaseStockAsync(
                    item.ProductId,
                    item.Quantity))
            {
                foreach (var previousItem in reserved)
                {
                    await _productRepository.TryIncreaseStockAsync(
                        previousItem.ProductId,
                        previousItem.Quantity);
                }

                return InventoryReservationResult.Failure(
                    $"{product?.Name ?? "The selected product"} does not have sufficient stock.");
            }

            reserved.Add(item);
        }

        var snapshots = requestedItems.Select(item =>
        {
            var product = productsById[item.ProductId];
            return new InventoryProductSnapshot(
                product.Id,
                product.Name,
                product.Price,
                item.Quantity);
        }).ToList();

        _reservations[reservationId] = new ReservationState(snapshots);
        return InventoryReservationResult.Success(snapshots);
    }

    public async Task<bool> ReleaseAsync(string reservationId)
    {
        if (!_reservations.TryGetValue(reservationId, out var reservation))
        {
            return false;
        }

        if (reservation.Released)
        {
            return true;
        }

        foreach (var item in reservation.Items)
        {
            if (!await _productRepository.TryIncreaseStockAsync(
                item.ProductId,
                item.Quantity))
            {
                return false;
            }
        }

        reservation.Released = true;
        return true;
    }

    public async Task<bool> ReinstateAsync(string reservationId)
    {
        if (!_reservations.TryGetValue(reservationId, out var reservation))
        {
            return false;
        }

        if (!reservation.Released)
        {
            return true;
        }

        foreach (var item in reservation.Items)
        {
            if (!await _productRepository.TryDecreaseStockAsync(
                item.ProductId,
                item.Quantity))
            {
                return false;
            }
        }

        reservation.Released = false;
        return true;
    }

    public async Task<bool> RestockAsync(
        string operationId,
        IReadOnlyCollection<InventoryRequestItem> items)
    {
        if (_restockOperations.Contains(operationId))
        {
            return true;
        }

        foreach (var item in items)
        {
            if (item.Quantity <= 0 ||
                !await _productRepository.TryIncreaseStockAsync(
                    item.ProductId,
                    item.Quantity))
            {
                return false;
            }
        }

        _restockOperations.Add(operationId);
        return true;
    }

    public async Task<bool> UndoRestockAsync(
        string operationId,
        IReadOnlyCollection<InventoryRequestItem> items)
    {
        if (!_restockOperations.Contains(operationId))
        {
            return true;
        }

        var reverted = new List<InventoryRequestItem>();

        foreach (var item in items)
        {
            if (item.Quantity <= 0 ||
                !await _productRepository.TryDecreaseStockAsync(
                    item.ProductId,
                    item.Quantity))
            {
                foreach (var previousItem in reverted)
                {
                    await _productRepository.TryIncreaseStockAsync(
                        previousItem.ProductId,
                        previousItem.Quantity);
                }

                return false;
            }

            reverted.Add(item);
        }

        _restockOperations.Remove(operationId);
        return true;
    }

    private sealed class ReservationState(
        List<InventoryProductSnapshot> items)
    {
        public List<InventoryProductSnapshot> Items { get; } = items;

        public bool Released { get; set; }
    }
}
