using Microsoft.EntityFrameworkCore;
using ShopEase.Data;
using ShopEase.Models;

namespace ShopEase.CatalogService.Data;

public sealed class CatalogDbContext(
    DbContextOptions<CatalogDbContext> options) : DbContext(options), ICatalogDataContext
{
    public DbSet<Product> Products => Set<Product>();

    public DbSet<InventoryReservation> InventoryReservations => Set<InventoryReservation>();

    public DbSet<InventoryReservationItem> InventoryReservationItems => Set<InventoryReservationItem>();

    public DbSet<InventoryRestockOperation> InventoryRestockOperations => Set<InventoryRestockOperation>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.Entity<InventoryReservation>()
            .HasMany(reservation => reservation.Items)
            .WithOne(item => item.Reservation)
            .HasForeignKey(item => item.ReservationId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
