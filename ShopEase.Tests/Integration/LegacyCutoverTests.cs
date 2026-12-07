extern alias catalogservice;
extern alias customerservice;
extern alias orderingservice;

using Microsoft.Data.Sqlite;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using ShopEase.Data;
using ShopEase.Models;
using ShopEase.Repositories;
using ShopEase.Services;
using ShopEase.ViewModels;
using Xunit.Abstractions;
using CatalogDataMigrator = catalogservice::ShopEase.CatalogService.Data.CatalogDataMigrator;
using CatalogDbContext = catalogservice::ShopEase.CatalogService.Data.CatalogDbContext;
using CustomerDataMigrator = customerservice::ShopEase.CustomerService.Data.CustomerDataMigrator;
using CustomerDbContext = customerservice::ShopEase.CustomerService.Data.CustomerDbContext;
using OrderingDataMigrator = orderingservice::ShopEase.OrderingService.Data.OrderingDataMigrator;
using OrderingDbContext = orderingservice::ShopEase.OrderingService.Data.OrderingDbContext;

namespace ShopEase.Tests.Integration;

public sealed class LegacyCutoverTests(ITestOutputHelper output) : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("shopease-cutover-");
    private string SnapshotPath => Path.Combine(_directory.FullName, "legacy.db");

    [Fact]
    public async Task LegacySnapshot_ImportsOwnedRows_AndStaysSeparateAfterCutover()
    {
        await CreateSnapshotAsync();
        var legacy = ConnectionString(SnapshotPath, SqliteOpenMode.ReadOnly);
        var catalogPath = Path.Combine(_directory.FullName, "catalog.db");
        var orderingPath = Path.Combine(_directory.FullName, "ordering.db");
        var customerPath = Path.Combine(_directory.FullName, "customer.db");

        await using var catalog = new CatalogDbContext(Options<CatalogDbContext>(catalogPath));
        await using var ordering = new OrderingDbContext(Options<OrderingDbContext>(orderingPath));
        await using var customer = new CustomerDbContext(Options<CustomerDbContext>(customerPath));

        await CatalogDataMigrator.InitializeAsync(catalog, legacy, NullLogger.Instance);
        await SqliteServiceMigrations.ApplyAsync(ordering);
        await OrderingDataMigrator.CopyLegacyDataAsync(ordering, legacy, NullLogger.Instance);
        await SqliteServiceMigrations.ApplyAsync(customer);
        await CustomerDataMigrator.CopyLegacyDataAsync(customer, legacy, NullLogger.Instance);

        await using var audit = new SqliteConnection(legacy);
        await audit.OpenAsync();
        await AttachAsync(audit, catalogPath, "catalog");
        await AttachAsync(audit, orderingPath, "ordering");
        await AttachAsync(audit, customerPath, "customer");

        await AssertOwnedRowsMatchAsync(audit);

        // Simulate a service-owned stock change, then repeat the real Catalog startup.
        var product = await catalog.Products.AsNoTracking()
            .Where(item => item.IsActive && item.StockQuantity > 0).OrderBy(item => item.Id).FirstAsync();
        await catalog.Products.Where(item => item.Id == product.Id)
            .ExecuteUpdateAsync(update => update.SetProperty(item => item.StockQuantity, product.StockQuantity + 1));
        await CatalogDataMigrator.InitializeAsync(catalog, legacy, NullLogger.Instance);
        var difference = await CompareAsync(audit,
            "SELECT Id, StockQuantity FROM main.Products",
            "SELECT Id, StockQuantity FROM catalog.Products");
        Assert.Equal(1, difference.LegacyOnly);
        Assert.Equal(1, difference.ServiceOnly);
        output.WriteLine("The simulated stock change survived Catalog restart and did not update the legacy snapshot.");

        await RehearseRollbackAsync(new RollbackSnapshots(SnapshotPath, catalogPath, orderingPath, customerPath),
            catalog, ordering, customer, product);
    }

    private async Task AssertOwnedRowsMatchAsync(SqliteConnection audit)
    {
        await AssertMatchAsync(audit, "Products", "catalog", "Id, Name, Category, Description, Price, StockQuantity, ImageUrl, IsActive");
        await AssertMatchAsync(audit, "InventoryReservations", "catalog", "Id, Status, CreatedAtUtc, ReleasedAtUtc");
        await AssertMatchAsync(audit, "InventoryReservationItems", "catalog", "Id, ReservationId, ProductId, ProductName, Price, Quantity");
        await AssertMatchAsync(audit, "InventoryRestockOperations", "catalog", "Id, CreatedAtUtc");
        await AssertMatchAsync(audit, "Orders", "ordering",
            "Id, UserId, CustomerName, Email, Phone, Address, City, State, PostalCode, OrderDate, TotalAmount, Status, InventoryReservationId");
        await AssertMatchAsync(audit, "OrderItems", "ordering", "Id, OrderId, ProductId, ProductName, Price, Quantity, Total");
        await AssertMatchAsync(audit, "SavedAddresses", "customer",
            "Id, UserId, Label, RecipientName, Phone, AddressLine, City, State, PostalCode, IsDefault");
        await AssertMatchAsync(audit, "WishlistItems", "customer", "Id, UserId, ProductId, CreatedAtUtc");
        await AssertProjectionMatchAsync(audit, "CustomerProfiles",
            "SELECT Id, FullName, COALESCE(Email, ''), COALESCE(PhoneNumber, '') FROM main.AspNetUsers",
            "SELECT UserId, FullName, Email, Phone FROM customer.CustomerProfiles");
    }

    private async Task RehearseRollbackAsync(RollbackSnapshots snapshots, CatalogDbContext catalog,
        OrderingDbContext ordering, CustomerDbContext customer, Product product)
    {
        var profile = await customer.CustomerProfiles.AsNoTracking().OrderBy(value => value.UserId).FirstAsync();
        var orderingService = new OrderService(new OrderRepository(ordering), new InventoryService(catalog),
            new EfUnitOfWork(ordering));
        var placed = await orderingService.PlaceOrderAsync(profile.UserId,
            new CheckoutViewModel { CheckoutId = Guid.NewGuid(), CustomerName = profile.FullName },
            [new CartItem { ProductId = product.Id, ProductName = product.Name, Price = product.Price, Quantity = 1 }]);
        Assert.True(placed.Succeeded, placed.ErrorMessage);
        Assert.NotNull(placed.OrderId);

        var heldProducts = await ordering.OrderItems
            .Where(item => item.Order!.Status == OrderStatuses.Placed || item.Order.Status == OrderStatuses.Processing)
            .Select(item => item.ProductId).Distinct().ToListAsync();
        var deletableProduct = await catalog.Products.Where(item => !heldProducts.Contains(item.Id))
            .OrderBy(item => item.Id).Select(item => (int?)item.Id).FirstOrDefaultAsync();
        if (deletableProduct.HasValue)
        {
            await catalog.Products.Where(item => item.Id == deletableProduct.Value).ExecuteDeleteAsync();
        }

        var before = await customer.SavedAddresses.AsNoTracking().OrderBy(value => value.Id).FirstOrDefaultAsync();
        if (before is not null)
        {
            await customer.SavedAddresses.Where(value => value.Id == before.Id).ExecuteDeleteAsync();
        }

        var retained = new SavedAddress { UserId = profile.UserId, Label = "Added after cutover" };
        customer.SavedAddresses.Add(retained);
        await customer.SaveChangesAsync();
        var removed = new SavedAddress { Id = retained.Id + 100, UserId = profile.UserId, Label = "Deleted after cutover" };
        customer.SavedAddresses.Add(removed);
        await customer.SaveChangesAsync();
        customer.SavedAddresses.Remove(removed);
        await customer.SaveChangesAsync();

        var candidatePath = Path.Combine(_directory.FullName, "rollback.db");
        await LegacyRollbackCandidate.CreateAsync(snapshots, candidatePath);
        await Assert.ThrowsAsync<IOException>(() => LegacyRollbackCandidate.CreateAsync(snapshots, candidatePath));
        await using var rollback = new ApplicationDbContext(Options<ApplicationDbContext>(candidatePath));
        await DbInitializer.SeedProductsAsync(rollback);
        await using var candidateAudit = new SqliteConnection(ConnectionString(candidatePath, SqliteOpenMode.ReadOnly));
        await candidateAudit.OpenAsync();
        await AttachAsync(candidateAudit, snapshots.Mvc, "mvc");
        await AttachAsync(candidateAudit, snapshots.Catalog, "catalog");
        await AttachAsync(candidateAudit, snapshots.Ordering, "ordering");
        await AttachAsync(candidateAudit, snapshots.Customer, "customer");
        await AssertOwnedRowsMatchAsync(candidateAudit);
        if (deletableProduct.HasValue)
        {
            Assert.False(await rollback.Products.AnyAsync(item => item.Id == deletableProduct.Value));
        }

        foreach (var table in new[] { "AspNetUsers", "AspNetUserRoles", "AspNetUserLogins", "ProductReviews" })
        {
            await AssertProjectionMatchAsync(candidateAudit, table, $"SELECT * FROM mvc.{table}", $"SELECT * FROM main.{table}");
        }
        await using (var sequence = candidateAudit.CreateCommand())
        {
            sequence.CommandText = "SELECT seq FROM main.sqlite_sequence WHERE name = 'SavedAddresses';";
            Assert.True(Assert.IsType<long>(await sequence.ExecuteScalarAsync()) >= removed.Id);
        }

        var sourceStock = await catalog.Products.AsNoTracking()
            .Where(value => value.Id == product.Id).Select(value => value.StockQuantity).SingleAsync();
        var localOrders = new OrderService(new OrderRepository(rollback), new InventoryService(rollback),
            new EfUnitOfWork(rollback));
        var cancelled = await localOrders.UpdateOrderStatusAsync(placed.OrderId.Value, OrderStatuses.Cancelled);
        Assert.True(cancelled.Succeeded, cancelled.ErrorMessage);
        Assert.Equal(sourceStock + 1, await rollback.Products.AsNoTracking()
            .Where(value => value.Id == product.Id).Select(value => value.StockQuantity).SingleAsync());
        Assert.Equal(OrderStatuses.Placed, await ordering.Orders.AsNoTracking().Where(value => value.Id == placed.OrderId)
            .Select(value => value.Status).SingleAsync());

        await customer.CustomerProfiles.Where(value => value.UserId == profile.UserId)
            .ExecuteUpdateAsync(update => update.SetProperty(value => value.FullName, "Unreconciled remote profile"));
        var failedCandidate = Path.Combine(_directory.FullName, "conflict.db");
        var conflict = await Assert.ThrowsAsync<InvalidOperationException>(
            () => LegacyRollbackCandidate.CreateAsync(snapshots, failedCandidate));
        Assert.Contains("MVC Identity", conflict.Message);
        Assert.False(File.Exists(failedCandidate));
        output.WriteLine("Rollback preserved MVC account and review data, copied remote writes, and released stock on cancellation.");
    }

    public void Dispose() => _directory.Delete(recursive: true);

    private async Task CreateSnapshotAsync()
    {
        var sourcePath = Environment.GetEnvironmentVariable("SHOPEASE_CUTOVER_SOURCE");
        if (!string.IsNullOrWhiteSpace(sourcePath))
        {
            await using var original = new SqliteConnection(
                ConnectionString(Path.GetFullPath(sourcePath), SqliteOpenMode.ReadOnly));
            await using var snapshot = new SqliteConnection(ConnectionString(SnapshotPath));
            await original.OpenAsync();
            await snapshot.OpenAsync();
            original.BackupDatabase(snapshot);
            return;
        }

        await using var legacy = new ApplicationDbContext(Options<ApplicationDbContext>(SnapshotPath));
        await legacy.Database.MigrateAsync();
        const string userId = "cutover-customer";
        const string reservationId = "cutover-reservation";
        var product = new Product
        {
            Id = 21,
            Name = "Laptop Backpack",
            Category = "Bags",
            Price = 89.50m,
            StockQuantity = 7,
            ImageUrl = "/images/products/custom-backpack.png",
            IsActive = true
        };
        legacy.Products.Add(product);
        legacy.Products.Add(new Product { Id = 23, Name = "Discontinued Product", StockQuantity = 4, IsActive = true });
        legacy.Users.Add(new ApplicationUser { Id = userId, FullName = "Cutover Customer" });
        legacy.Roles.Add(new IdentityRole { Id = "customer-role", Name = "Customer", NormalizedName = "CUSTOMER" });
        legacy.UserRoles.Add(new IdentityUserRole<string> { UserId = userId, RoleId = "customer-role" });
        legacy.UserLogins.Add(new IdentityUserLogin<string>
        {
            LoginProvider = "Fixture", ProviderKey = "login-key", UserId = userId
        });
        legacy.ProductReviews.Add(new ProductReview
        {
            ProductId = 23, UserId = userId, Rating = 4, Comment = "A newer review retained in MVC.",
            CreatedAtUtc = DateTime.UnixEpoch, UpdatedAtUtc = DateTime.UnixEpoch
        });
        legacy.InventoryReservations.Add(new InventoryReservation
        {
            Id = reservationId,
            CreatedAtUtc = DateTime.UnixEpoch,
            Items = [new InventoryReservationItem
            {
                ProductId = product.Id, ProductName = product.Name, Price = product.Price, Quantity = 1
            }]
        });
        legacy.InventoryRestockOperations.Add(new InventoryRestockOperation
        {
            Id = "past-restock", CreatedAtUtc = DateTime.UnixEpoch
        });
        legacy.Orders.Add(new Order
        {
            Id = 14, UserId = userId, Status = OrderStatuses.Processing,
            InventoryReservationId = reservationId, TotalAmount = product.Price,
            OrderItems = [new OrderItem
            {
                ProductId = product.Id, ProductName = product.Name, Price = product.Price, Quantity = 1, Total = product.Price
            }]
        });
        legacy.SavedAddresses.Add(new SavedAddress { UserId = userId, Label = "Home", IsDefault = true });
        legacy.WishlistItems.Add(new WishlistItem { UserId = userId, ProductId = product.Id, CreatedAtUtc = DateTime.UnixEpoch });
        await legacy.SaveChangesAsync();
    }

    private Task AssertMatchAsync(SqliteConnection audit, string table, string service, string columns) =>
        AssertProjectionMatchAsync(audit, table, $"SELECT {columns} FROM main.{table}",
            $"SELECT {columns} FROM {service}.{table}");

    private async Task AssertProjectionMatchAsync(
        SqliteConnection audit, string label, string legacyQuery, string serviceQuery)
    {
        var difference = await CompareAsync(audit, legacyQuery, serviceQuery);
        output.WriteLine($"{label}: {difference.LegacyCount} legacy rows, {difference.ServiceCount} service rows, " +
            $"{difference.LegacyOnly} missing or changed, {difference.ServiceOnly} extra or changed.");
        Assert.True(difference.LegacyCount == difference.ServiceCount &&
            difference.LegacyOnly == 0 && difference.ServiceOnly == 0, $"{label} differed from the legacy snapshot.");
    }

    private static async Task<RowComparison> CompareAsync(SqliteConnection audit, string legacyQuery, string serviceQuery)
    {
        await using var command = audit.CreateCommand();
        command.CommandText = $"""
            SELECT
                (SELECT COUNT(*) FROM ({legacyQuery})),
                (SELECT COUNT(*) FROM ({serviceQuery})),
                (SELECT COUNT(*) FROM ({legacyQuery} EXCEPT {serviceQuery})),
                (SELECT COUNT(*) FROM ({serviceQuery} EXCEPT {legacyQuery}));
            """;
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        return new(reader.GetInt64(0), reader.GetInt64(1), reader.GetInt64(2), reader.GetInt64(3));
    }

    private static async Task AttachAsync(SqliteConnection audit, string path, string alias)
    {
        await using var command = audit.CreateCommand();
        command.CommandText = $"ATTACH DATABASE $path AS {alias};";
        command.Parameters.AddWithValue("$path", path);
        await command.ExecuteNonQueryAsync();
    }

    private static DbContextOptions<TContext> Options<TContext>(string path) where TContext : DbContext =>
        new DbContextOptionsBuilder<TContext>().UseSqlite(ConnectionString(path)).Options;

    private static string ConnectionString(string path, SqliteOpenMode mode = SqliteOpenMode.ReadWriteCreate) =>
        new SqliteConnectionStringBuilder { DataSource = path, Mode = mode, Pooling = false }.ConnectionString;

    private sealed record RowComparison(long LegacyCount, long ServiceCount, long LegacyOnly, long ServiceOnly);
}
