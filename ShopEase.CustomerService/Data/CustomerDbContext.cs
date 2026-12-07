using Microsoft.EntityFrameworkCore;
using ShopEase.Data;
using ShopEase.Models;

namespace ShopEase.CustomerService.Data;

public sealed class CustomerDbContext(DbContextOptions<CustomerDbContext> options)
    : DbContext(options), ICustomerDataContext, IUnitOfWorkContext
{
    public DbSet<CustomerProfile> CustomerProfiles => Set<CustomerProfile>();

    public DbSet<SavedAddress> SavedAddresses => Set<SavedAddress>();

    public DbSet<WishlistItem> WishlistItems => Set<WishlistItem>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<SavedAddress>().HasIndex(address => address.UserId);
        modelBuilder.Entity<SavedAddress>()
            .HasIndex(address => new { address.UserId, address.IsDefault });
        modelBuilder.Entity<WishlistItem>()
            .HasIndex(item => new { item.UserId, item.ProductId })
            .IsUnique();
    }
}
