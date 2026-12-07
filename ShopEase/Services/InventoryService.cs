using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using ShopEase.Contracts.Inventory;
using ShopEase.Data;
using ShopEase.Models;
using ShopEase.Services.Interfaces;
using ShopEase.Services.Results;

namespace ShopEase.Services;

public sealed class InventoryService(ICatalogDataContext context) : IInventoryService
{
    private readonly ICatalogDataContext _context = context;

    /// <summary>
    /// Reserves stock and reuses an active reservation when a retry requests the same quantities.
    /// </summary>
    /// <param name="reservationId">The ID shared by retries of this reservation request.</param>
    /// <param name="items">The products and quantities to reserve.</param>
    /// <returns>The reserved product details, or a failure result if the request is invalid or stock is unavailable.</returns>
    public async Task<InventoryReservationResult> ReserveAsync(
        string reservationId,
        IReadOnlyCollection<InventoryRequestItem> items)
    {
        if (string.IsNullOrWhiteSpace(reservationId) || reservationId.Length > 100)
        {
            return InventoryReservationResult.Failure("The inventory reservation identifier is invalid.");
        }

        var requestedItems = Normalize(items);
        if (requestedItems.Count == 0 || requestedItems.Any(item => item.Quantity <= 0))
        {
            return InventoryReservationResult.Failure("The inventory reservation does not contain valid items.");
        }

        IDbContextTransaction? ownedTransaction = null;
        if (_context.Database.CurrentTransaction is null)
        {
            ownedTransaction = await _context.Database.BeginTransactionAsync();
        }

        try
        {
            // A timed-out request may still be saving this reservation. Check after
            // entering the write transaction so concurrent retries see the saved row.
            var existing = await _context.InventoryReservations
                .AsNoTracking()
                .Include(reservation => reservation.Items)
                .SingleOrDefaultAsync(reservation => reservation.Id == reservationId);
            if (existing is not null)
            {
                if (existing.Status != InventoryReservationStatuses.Reserved)
                {
                    return InventoryReservationResult.Failure("The inventory reservation has already been released.");
                }

                var reservedItems = existing.Items.Select(item => new InventoryRequestItem(item.ProductId, item.Quantity));
                if (!requestedItems.OrderBy(item => item.ProductId)
                    .SequenceEqual(reservedItems.OrderBy(item => item.ProductId)))
                {
                    return InventoryReservationResult.Failure("The inventory reservation ID was used for different items.");
                }

                return InventoryReservationResult.Success(existing.Items.Select(ToSnapshot));
            }

            var productIds = requestedItems.Select(item => item.ProductId).ToList();
            var products = await _context.Products
                .AsNoTracking()
                .Where(product => productIds.Contains(product.Id))
                .ToDictionaryAsync(product => product.Id);

            foreach (var item in requestedItems)
            {
                if (!products.TryGetValue(item.ProductId, out var product) || !product.IsActive)
                {
                    await RollbackOwnedAsync(ownedTransaction);
                    return InventoryReservationResult.Failure(
                        "One or more products are unavailable.");
                }

                var affectedRows = await _context.Products
                    .Where(candidate =>
                        candidate.Id == item.ProductId &&
                        candidate.IsActive &&
                        candidate.StockQuantity >= item.Quantity)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(
                        candidate => candidate.StockQuantity,
                        candidate => candidate.StockQuantity - item.Quantity));

                if (affectedRows != 1)
                {
                    await RollbackOwnedAsync(ownedTransaction);
                    return InventoryReservationResult.Failure(
                        $"{product.Name} does not have sufficient stock.");
                }
            }

            var reservation = new InventoryReservation
            {
                Id = reservationId,
                Status = InventoryReservationStatuses.Reserved,
                CreatedAtUtc = DateTime.UtcNow,
                Items = requestedItems.Select(item =>
                {
                    var product = products[item.ProductId];
                    return new InventoryReservationItem
                    {
                        ReservationId = reservationId,
                        ProductId = product.Id,
                        ProductName = product.Name,
                        Price = product.Price,
                        Quantity = item.Quantity
                    };
                }).ToList()
            };

            _context.InventoryReservations.Add(reservation);
            await _context.SaveChangesAsync();

            if (ownedTransaction is not null)
            {
                await ownedTransaction.CommitAsync();
            }

            return InventoryReservationResult.Success(
                reservation.Items.Select(ToSnapshot));
        }
        catch
        {
            await RollbackOwnedAsync(ownedTransaction);
            throw;
        }
        finally
        {
            if (ownedTransaction is not null)
            {
                await ownedTransaction.DisposeAsync();
            }
        }
    }

    public async Task<bool> ReleaseAsync(string reservationId)
    {
        if (string.IsNullOrWhiteSpace(reservationId) || reservationId.Length > 100)
        {
            return false;
        }

        var reservation = await _context.InventoryReservations
            .Include(candidate => candidate.Items)
            .SingleOrDefaultAsync(candidate => candidate.Id == reservationId);

        if (reservation is null)
        {
            return false;
        }

        if (reservation.Status == InventoryReservationStatuses.Released)
        {
            return true;
        }

        IDbContextTransaction? ownedTransaction = null;
        if (_context.Database.CurrentTransaction is null)
        {
            ownedTransaction = await _context.Database.BeginTransactionAsync();
        }

        try
        {
            foreach (var item in reservation.Items)
            {
                var affectedRows = await _context.Products
                    .Where(product => product.Id == item.ProductId)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(
                        product => product.StockQuantity,
                        product => product.StockQuantity + item.Quantity));

                if (affectedRows != 1)
                {
                    await RollbackOwnedAsync(ownedTransaction);
                    return false;
                }
            }

            reservation.Status = InventoryReservationStatuses.Released;
            reservation.ReleasedAtUtc = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            if (ownedTransaction is not null)
            {
                await ownedTransaction.CommitAsync();
            }

            return true;
        }
        catch
        {
            await RollbackOwnedAsync(ownedTransaction);
            throw;
        }
        finally
        {
            if (ownedTransaction is not null)
            {
                await ownedTransaction.DisposeAsync();
            }
        }
    }

    public async Task<bool> RestockAsync(
        string operationId,
        IReadOnlyCollection<InventoryRequestItem> items)
    {
        if (string.IsNullOrWhiteSpace(operationId) || operationId.Length > 100)
        {
            return false;
        }

        if (await _context.InventoryRestockOperations
            .AsNoTracking()
            .AnyAsync(operation => operation.Id == operationId))
        {
            return true;
        }

        var requestedItems = Normalize(items);
        if (requestedItems.Count == 0 || requestedItems.Any(item => item.Quantity <= 0))
        {
            return false;
        }

        IDbContextTransaction? ownedTransaction = null;
        if (_context.Database.CurrentTransaction is null)
        {
            ownedTransaction = await _context.Database.BeginTransactionAsync();
        }

        try
        {
            foreach (var item in requestedItems)
            {
                var affectedRows = await _context.Products
                    .Where(product => product.Id == item.ProductId)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(
                        product => product.StockQuantity,
                        product => product.StockQuantity + item.Quantity));

                if (affectedRows != 1)
                {
                    await RollbackOwnedAsync(ownedTransaction);
                    return false;
                }
            }

            _context.InventoryRestockOperations.Add(new InventoryRestockOperation
            {
                Id = operationId,
                CreatedAtUtc = DateTime.UtcNow
            });
            await _context.SaveChangesAsync();

            if (ownedTransaction is not null)
            {
                await ownedTransaction.CommitAsync();
            }

            return true;
        }
        catch
        {
            await RollbackOwnedAsync(ownedTransaction);
            throw;
        }
        finally
        {
            if (ownedTransaction is not null)
            {
                await ownedTransaction.DisposeAsync();
            }
        }
    }

    public async Task<bool> ReinstateAsync(string reservationId)
    {
        if (string.IsNullOrWhiteSpace(reservationId) || reservationId.Length > 100)
        {
            return false;
        }

        var reservation = await _context.InventoryReservations
            .Include(candidate => candidate.Items)
            .SingleOrDefaultAsync(candidate => candidate.Id == reservationId);

        if (reservation is null)
        {
            return false;
        }

        if (reservation.Status == InventoryReservationStatuses.Reserved)
        {
            return true;
        }

        IDbContextTransaction? ownedTransaction = null;
        if (_context.Database.CurrentTransaction is null)
        {
            ownedTransaction = await _context.Database.BeginTransactionAsync();
        }

        try
        {
            foreach (var item in reservation.Items)
            {
                var affectedRows = await _context.Products
                    .Where(product =>
                        product.Id == item.ProductId &&
                        product.StockQuantity >= item.Quantity)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(
                        product => product.StockQuantity,
                        product => product.StockQuantity - item.Quantity));

                if (affectedRows != 1)
                {
                    await RollbackOwnedAsync(ownedTransaction);
                    return false;
                }
            }

            reservation.Status = InventoryReservationStatuses.Reserved;
            reservation.ReleasedAtUtc = null;
            await _context.SaveChangesAsync();

            if (ownedTransaction is not null)
            {
                await ownedTransaction.CommitAsync();
            }

            return true;
        }
        catch
        {
            await RollbackOwnedAsync(ownedTransaction);
            throw;
        }
        finally
        {
            if (ownedTransaction is not null)
            {
                await ownedTransaction.DisposeAsync();
            }
        }
    }

    public async Task<bool> UndoRestockAsync(
        string operationId,
        IReadOnlyCollection<InventoryRequestItem> items)
    {
        if (string.IsNullOrWhiteSpace(operationId) || operationId.Length > 100)
        {
            return false;
        }

        var operation = await _context.InventoryRestockOperations
            .SingleOrDefaultAsync(candidate => candidate.Id == operationId);

        if (operation is null)
        {
            return true;
        }

        var requestedItems = Normalize(items);
        if (requestedItems.Count == 0 || requestedItems.Any(item => item.Quantity <= 0))
        {
            return false;
        }

        IDbContextTransaction? ownedTransaction = null;
        if (_context.Database.CurrentTransaction is null)
        {
            ownedTransaction = await _context.Database.BeginTransactionAsync();
        }

        try
        {
            foreach (var item in requestedItems)
            {
                var affectedRows = await _context.Products
                    .Where(product =>
                        product.Id == item.ProductId &&
                        product.StockQuantity >= item.Quantity)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(
                        product => product.StockQuantity,
                        product => product.StockQuantity - item.Quantity));

                if (affectedRows != 1)
                {
                    await RollbackOwnedAsync(ownedTransaction);
                    return false;
                }
            }

            _context.InventoryRestockOperations.Remove(operation);
            await _context.SaveChangesAsync();

            if (ownedTransaction is not null)
            {
                await ownedTransaction.CommitAsync();
            }

            return true;
        }
        catch
        {
            await RollbackOwnedAsync(ownedTransaction);
            throw;
        }
        finally
        {
            if (ownedTransaction is not null)
            {
                await ownedTransaction.DisposeAsync();
            }
        }
    }

    private static List<InventoryRequestItem> Normalize(
        IEnumerable<InventoryRequestItem> items)
    {
        return items
            .GroupBy(item => item.ProductId)
            .Select(group => new InventoryRequestItem(
                group.Key,
                group.Sum(item => item.Quantity)))
            .ToList();
    }

    private static InventoryProductSnapshot ToSnapshot(
        InventoryReservationItem item) =>
        new(item.ProductId, item.ProductName, item.Price, item.Quantity);

    private static async Task RollbackOwnedAsync(
        IDbContextTransaction? ownedTransaction)
    {
        if (ownedTransaction is not null)
        {
            await ownedTransaction.RollbackAsync();
        }
    }
}
