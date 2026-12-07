using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using ShopEase.Models;

namespace ShopEase.Data;

public interface IUnitOfWorkContext
{
    DatabaseFacade Database { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

public interface ICatalogDataContext : IUnitOfWorkContext
{
    DbSet<Product> Products { get; }

    DbSet<InventoryReservation> InventoryReservations { get; }

    DbSet<InventoryReservationItem> InventoryReservationItems { get; }

    DbSet<InventoryRestockOperation> InventoryRestockOperations { get; }
}
