using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using ShopEase.Models;

namespace ShopEase.Data;

public class ApplicationDbContext( DbContextOptions<ApplicationDbContext> options) : IdentityDbContext<ApplicationUser>(options), ICatalogDataContext, IOrderingDataContext, ICustomerDataContext
{
    public DbSet<Product> Products => Set<Product>();

    public DbSet<Order> Orders => Set<Order>();

    public DbSet<OrderItem> OrderItems => Set<OrderItem>();

    public DbSet<SavedAddress> SavedAddresses => Set<SavedAddress>();

    public DbSet<ProductReview> ProductReviews => Set<ProductReview>();

    public DbSet<WishlistItem> WishlistItems => Set<WishlistItem>();

    public DbSet<InventoryReservation> InventoryReservations => Set<InventoryReservation>();

    public DbSet<InventoryReservationItem> InventoryReservationItems => Set<InventoryReservationItem>();

    public DbSet<InventoryRestockOperation> InventoryRestockOperations => Set<InventoryRestockOperation>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<SavedAddress>()
            .HasIndex(address => address.UserId);

        builder.Entity<SavedAddress>()
            .HasIndex(address => new { address.UserId, address.IsDefault });

        builder.Entity<ProductReview>()
            .HasIndex(review => new { review.ProductId, review.UserId })
            .IsUnique();

        builder.Entity<WishlistItem>()
            .HasIndex(item => new { item.UserId, item.ProductId })
            .IsUnique();

        builder.Entity<ProductReview>()
            .HasOne(review => review.User)
            .WithMany()
            .HasForeignKey(review => review.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Entity<InventoryReservation>()
            .HasMany(reservation => reservation.Items)
            .WithOne(item => item.Reservation)
            .HasForeignKey(item => item.ReservationId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
