extern alias customerservice;

using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using ShopEase.Data;
using ShopEase.Models;
using CustomerDataMigrator = customerservice::ShopEase.CustomerService.Data.CustomerDataMigrator;
using CustomerDbContext = customerservice::ShopEase.CustomerService.Data.CustomerDbContext;

namespace ShopEase.Tests.Services;

public class CustomerDataMigratorTests
{
    [Fact]
    public async Task CopyLegacyDataAsync_PreservesCustomerDataAndIsIdempotent()
    {
        var directory = Directory.CreateTempSubdirectory("shopease-customer-test-");
        try
        {
            var legacyPath = Path.Combine(directory.FullName, "legacy.db");
            var customerPath = Path.Combine(directory.FullName, "customer.db");
            await using (var source = new ApplicationDbContext(
                new DbContextOptionsBuilder<ApplicationDbContext>()
                    .UseSqlite($"Data Source={legacyPath}").Options))
            {
                await source.Database.EnsureCreatedAsync();
                source.Users.Add(new ApplicationUser
                {
                    Id = "user-1",
                    UserName = "customer@example.com",
                    NormalizedUserName = "CUSTOMER@EXAMPLE.COM",
                    Email = "customer@example.com",
                    NormalizedEmail = "CUSTOMER@EXAMPLE.COM",
                    FullName = "Test Customer",
                    PhoneNumber = "9999999999",
                    SecurityStamp = Guid.NewGuid().ToString()
                });
                source.SavedAddresses.Add(new SavedAddress
                {
                    Id = 8, UserId = "user-1", Label = "Home",
                    RecipientName = "Test Customer", Phone = "9999999999",
                    AddressLine = "1 Test Street", City = "Hyderabad",
                    State = "Telangana", PostalCode = "500001", IsDefault = true
                });
                source.WishlistItems.Add(new WishlistItem
                {
                    Id = 9, UserId = "user-1", ProductId = 4,
                    CreatedAtUtc = DateTime.UtcNow
                });
                await source.SaveChangesAsync();
            }

            await using (var destination = new CustomerDbContext(
                new DbContextOptionsBuilder<CustomerDbContext>()
                    .UseSqlite($"Data Source={customerPath}").Options))
            {
                await SqliteServiceMigrations.ApplyAsync(destination);
                await CustomerDataMigrator.CopyLegacyDataAsync(
                    destination, $"Data Source={legacyPath}", NullLogger.Instance);
                await CustomerDataMigrator.CopyLegacyDataAsync(
                    destination, $"Data Source={legacyPath}", NullLogger.Instance);

                var profile = await destination.CustomerProfiles.SingleAsync();
                Assert.Equal("Test Customer", profile.FullName);
                Assert.Equal(8, (await destination.SavedAddresses.SingleAsync()).Id);
                Assert.Equal(9, (await destination.WishlistItems.SingleAsync()).Id);
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            directory.Delete(recursive: true);
        }
    }
}
