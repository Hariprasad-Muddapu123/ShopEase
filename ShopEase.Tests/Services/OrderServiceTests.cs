using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using ShopEase.Data;
using ShopEase.Models;
using ShopEase.Repositories;
using ShopEase.Repositories.Interfaces;
using ShopEase.Services;
using ShopEase.ViewModels;

namespace ShopEase.Tests.Services;

public class OrderServiceTests
{
    [Fact]
    public async Task PlaceOrderAsync_UsesDisplayedCartPriceAndReducesStock()
    {
        var product = new Product
        {
            Id = 7,
            Name = "Headphones",
            Price = 3499m,
            StockQuantity = 5,
            IsActive = true
        };

        var productRepository = new FakeProductRepository(product);
        var orderRepository = new FakeOrderRepository();
        var unitOfWork = new FakeUnitOfWork();
        var service = new OrderService(
            orderRepository,
            new LegacyRepositoryInventoryService(productRepository),
            unitOfWork);

        var result = await service.PlaceOrderAsync(
            "user-1",
            CreateCheckout(),
            [new CartItem
            {
                ProductId = product.Id,
                ProductName = product.Name,
                Price = 2999m,
                Quantity = 2
            }]);

        Assert.True(result.Succeeded);
        Assert.Equal(101, result.OrderId);
        Assert.Equal(3, product.StockQuantity);

        var order = Assert.Single(orderRepository.Orders);
        var orderItem = Assert.Single(order.OrderItems);
        Assert.Equal(2999m, orderItem.Price);
        Assert.Equal(5998m, orderItem.Total);
        Assert.Equal(5998m, order.TotalAmount);
        Assert.False(string.IsNullOrWhiteSpace(order.InventoryReservationId));
        Assert.Equal(1, unitOfWork.SaveCount);
        Assert.Equal(1, unitOfWork.BeginCount);
        Assert.True(unitOfWork.Transaction.Committed);
        Assert.False(unitOfWork.Transaction.RolledBack);
    }

    [Fact]
    public async Task PlaceOrderAsync_WhenStockUpdateFails_RollsBack()
    {
        var product = new Product
        {
            Id = 3,
            Name = "Coffee Maker",
            Price = 3499m,
            StockQuantity = 1,
            IsActive = true
        };

        var productRepository = new FakeProductRepository(product);
        var orderRepository = new FakeOrderRepository();
        var unitOfWork = new FakeUnitOfWork();
        var service = new OrderService(
            orderRepository,
            new LegacyRepositoryInventoryService(productRepository),
            unitOfWork);

        var result = await service.PlaceOrderAsync(
            "user-1",
            CreateCheckout(),
            [new CartItem
            {
                ProductId = product.Id,
                ProductName = product.Name,
                Price = product.Price,
                Quantity = 2
            }]);

        Assert.False(result.Succeeded);
        Assert.Contains("sufficient stock", result.ErrorMessage);
        Assert.Empty(orderRepository.Orders);
        Assert.Equal(0, unitOfWork.SaveCount);
        Assert.Equal(0, unitOfWork.BeginCount);
        Assert.False(unitOfWork.Transaction.Committed);
        Assert.False(unitOfWork.Transaction.RolledBack);
    }

    [Fact]
    public async Task PlaceOrderAsync_WhenLaterItemIsUnavailable_RestoresEarlierStock()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(connection)
            .Options;

        await using var context = new ApplicationDbContext(options);
        await context.Database.EnsureCreatedAsync();

        var availableProduct = new Product
        {
            Name = "Laptop Backpack",
            Category = "Accessories",
            Price = 1499m,
            StockQuantity = 5,
            IsActive = true
        };

        var unavailableProduct = new Product
        {
            Name = "Coffee Maker",
            Category = "Home Appliances",
            Price = 3499m,
            StockQuantity = 0,
            IsActive = true
        };

        context.Products.AddRange(availableProduct, unavailableProduct);
        await context.SaveChangesAsync();

        var service = new OrderService(
            new OrderRepository(context),
            new InventoryService(context),
            new EfUnitOfWork(context));

        var result = await service.PlaceOrderAsync(
            "user-1",
            CreateCheckout(),
            [
                new CartItem
                {
                    ProductId = availableProduct.Id,
                    ProductName = availableProduct.Name,
                    Price = availableProduct.Price,
                    Quantity = 2
                },
                new CartItem
                {
                    ProductId = unavailableProduct.Id,
                    ProductName = unavailableProduct.Name,
                    Price = unavailableProduct.Price,
                    Quantity = 1
                }
            ]);

        Assert.False(result.Succeeded);

        context.ChangeTracker.Clear();
        var remainingStock = await context.Products
            .Where(product => product.Id == availableProduct.Id)
            .Select(product => product.StockQuantity)
            .SingleAsync();

        Assert.Equal(5, remainingStock);
        Assert.Empty(await context.Orders.ToListAsync());
    }

    [Fact]
    public async Task GetOrderAsync_UsesOwnerFilterForCustomers()
    {
        var ownedOrder = new Order { Id = 11, UserId = "user-1" };
        var orderRepository = new FakeOrderRepository
        {
            OwnedOrder = ownedOrder,
            AnyOrder = new Order { Id = 11, UserId = "user-2" }
        };

        var service = new OrderService(
            orderRepository,
            new LegacyRepositoryInventoryService(new FakeProductRepository()),
            new FakeUnitOfWork());

        var result = await service.GetOrderAsync(
            11,
            "user-1",
            canViewAllOrders: false);

        Assert.Same(ownedOrder, result);
        Assert.Equal(1, orderRepository.OwnerLookupCount);
        Assert.Equal(0, orderRepository.UnrestrictedLookupCount);
    }

    [Fact]
    public async Task GetOrdersForUserAsync_ReturnsOnlyTheCurrentUsersOrders()
    {
        var orderRepository = new FakeOrderRepository
        {
            Orders =
            [
                new Order { Id = 1, UserId = "user-1" },
                new Order { Id = 2, UserId = "user-1" }
            ]
        };

        var service = new OrderService(
            orderRepository,
            new LegacyRepositoryInventoryService(new FakeProductRepository()),
            new FakeUnitOfWork());

        var orders = await service.GetOrdersForUserAsync("user-1");

        Assert.Equal(2, orders.Count);
        Assert.Equal("user-1", orderRepository.RequestedUserId);
    }

    [Fact]
    public async Task UpdateOrderStatusAsync_CancellingPlacedOrder_RestoresStock()
    {
        var product = new Product
        {
            Id = 5,
            Name = "Smart Watch",
            StockQuantity = 3,
            IsActive = true
        };
        var order = new Order
        {
            Id = 22,
            UserId = "user-1",
            Status = OrderStatuses.Placed,
            OrderItems =
            [
                new OrderItem
                {
                    ProductId = product.Id,
                    Quantity = 2
                }
            ]
        };
        var orderRepository = new FakeOrderRepository
        {
            AnyOrder = order
        };
        var unitOfWork = new FakeUnitOfWork();
        var service = new OrderService(
            orderRepository,
            new LegacyRepositoryInventoryService(new FakeProductRepository(product)),
            unitOfWork);

        var result = await service.UpdateOrderStatusAsync(
            order.Id,
            OrderStatuses.Cancelled);

        Assert.True(result.Succeeded);
        Assert.Equal(OrderStatuses.Cancelled, order.Status);
        Assert.Equal(5, product.StockQuantity);
        Assert.Equal(1, unitOfWork.SaveCount);
        Assert.True(unitOfWork.Transaction.Committed);
    }

    [Fact]
    public async Task UpdateOrderStatusAsync_RejectsInvalidTransition()
    {
        var order = new Order
        {
            Id = 23,
            UserId = "user-1",
            Status = OrderStatuses.Delivered
        };
        var unitOfWork = new FakeUnitOfWork();
        var service = new OrderService(
            new FakeOrderRepository { AnyOrder = order },
            new LegacyRepositoryInventoryService(new FakeProductRepository()),
            unitOfWork);

        var result = await service.UpdateOrderStatusAsync(
            order.Id,
            OrderStatuses.Cancelled);

        Assert.False(result.Succeeded);
        Assert.Equal(OrderStatuses.Delivered, order.Status);
        Assert.Equal(0, unitOfWork.SaveCount);
        Assert.Equal(0, unitOfWork.BeginCount);
        Assert.False(unitOfWork.Transaction.RolledBack);
    }

    [Fact]
    public async Task UpdateOrderStatusAsync_WhenSaveFails_UndoesLegacyRestock()
    {
        var product = new Product
        {
            Id = 8,
            Name = "Keyboard",
            StockQuantity = 3,
            IsActive = true
        };
        var order = new Order
        {
            Id = 24,
            UserId = "user-1",
            Status = OrderStatuses.Placed,
            OrderItems =
            [
                new OrderItem
                {
                    ProductId = product.Id,
                    Quantity = 2
                }
            ]
        };
        var unitOfWork = new FakeUnitOfWork { ThrowOnSave = true };
        var service = new OrderService(
            new FakeOrderRepository { AnyOrder = order },
            new LegacyRepositoryInventoryService(new FakeProductRepository(product)),
            unitOfWork);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.UpdateOrderStatusAsync(order.Id, OrderStatuses.Cancelled));

        Assert.Equal(3, product.StockQuantity);
        Assert.Equal(1, unitOfWork.BeginCount);
        Assert.True(unitOfWork.Transaction.RolledBack);
    }

    private static CheckoutViewModel CreateCheckout() => new()
    {
        CustomerName = "Test Customer",
        Email = "customer@example.com",
        Phone = "9999999999",
        Address = "1 Test Street",
        City = "Hyderabad",
        State = "Telangana",
        PostalCode = "500001"
    };

    private sealed class FakeOrderRepository : IOrderRepository
    {
        public List<Order> Orders { get; init; } = [];

        public Order? OwnedOrder { get; init; }

        public Order? AnyOrder { get; init; }

        public int OwnerLookupCount { get; private set; }

        public int UnrestrictedLookupCount { get; private set; }

        public string? RequestedUserId { get; private set; }

        public Task<List<Order>> GetAllAsync() =>
            Task.FromResult(Orders);

        public Task<List<Order>> GetByUserIdAsync(string userId)
        {
            RequestedUserId = userId;
            return Task.FromResult(
                Orders.Where(order => order.UserId == userId).ToList());
        }

        public Task<Order?> GetByIdAsync(int orderId)
        {
            UnrestrictedLookupCount++;
            return Task.FromResult(AnyOrder);
        }

        public Task<Order?> GetByIdAndUserIdAsync(
            int orderId,
            string userId)
        {
            OwnerLookupCount++;
            return Task.FromResult(OwnedOrder);
        }

        public Task<Order?> FindByReservationPrefixAsync(string userId, string reservationPrefix) =>
            Task.FromResult(Orders.FirstOrDefault(order => order.UserId == userId &&
                order.InventoryReservationId?.StartsWith(reservationPrefix, StringComparison.Ordinal) == true));

        public Task<bool> HasDeliveredProductAsync(string userId, int productId)
        {
            return Task.FromResult(Orders.Any(order =>
                order.UserId == userId &&
                order.Status == OrderStatuses.Delivered &&
                order.OrderItems.Any(item => item.ProductId == productId)));
        }

        public Task AddAsync(Order order)
        {
            order.Id = 101;
            Orders.Add(order);
            return Task.CompletedTask;
        }

        public void Update(Order order)
        {
        }
    }

    private sealed class FakeProductRepository(
        params Product[] products) : IProductRepository
    {
        private readonly Dictionary<int, Product> _products =
            products.ToDictionary(product => product.Id);

        public Task<List<Product>> GetAllAsync() =>
            Task.FromResult(_products.Values.ToList());

        public Task<List<Product>> GetActiveAsync() =>
            Task.FromResult(
                _products.Values.Where(product => product.IsActive).ToList());

        public Task<List<Product>> GetFeaturedAsync(int count) =>
            Task.FromResult(_products.Values.Take(count).ToList());

        public Task<List<Product>> SearchAsync(
            string? searchTerm,
            string? category) => GetAllAsync();

        public Task<List<string>> GetCategoriesAsync() =>
            Task.FromResult(new List<string>());

        public Task<Product?> GetByIdAsync(int id) =>
            Task.FromResult(_products.GetValueOrDefault(id));

        public Task<Product?> GetActiveByIdAsync(int id) =>
            GetByIdAsync(id);

        public Task<List<Product>> GetByIdsAsync(IEnumerable<int> ids)
        {
            var result = ids
                .Distinct()
                .Where(_products.ContainsKey)
                .Select(id => _products[id])
                .ToList();

            return Task.FromResult(result);
        }

        public Task<bool> TryDecreaseStockAsync(
            int productId,
            int quantity)
        {
            if (!_products.TryGetValue(productId, out var product) ||
                !product.IsActive ||
                quantity <= 0 ||
                product.StockQuantity < quantity)
            {
                return Task.FromResult(false);
            }

            product.StockQuantity -= quantity;
            return Task.FromResult(true);
        }

        public Task<bool> TryIncreaseStockAsync(
            int productId,
            int quantity)
        {
            if (!_products.TryGetValue(productId, out var product) ||
                quantity <= 0)
            {
                return Task.FromResult(false);
            }

            product.StockQuantity += quantity;
            return Task.FromResult(true);
        }

        public Task AddAsync(Product product)
        {
            _products[product.Id] = product;
            return Task.CompletedTask;
        }

        public void Update(Product product) =>
            _products[product.Id] = product;

        public void Delete(Product product) =>
            _products.Remove(product.Id);

        public Task<bool> ExistsAsync(int id) =>
            Task.FromResult(_products.ContainsKey(id));
    }

    private sealed class FakeUnitOfWork : IUnitOfWork
    {
        public FakeTransaction Transaction { get; } = new();

        public bool ThrowOnSave { get; init; }

        public int BeginCount { get; private set; }

        public int SaveCount { get; private set; }

        public Task<IUnitOfWorkTransaction> BeginTransactionAsync()
        {
            BeginCount++;
            return Task.FromResult<IUnitOfWorkTransaction>(Transaction);
        }

        public Task<int> SaveChangesAsync()
        {
            SaveCount++;

            if (ThrowOnSave)
            {
                throw new InvalidOperationException("The test save failed.");
            }

            return Task.FromResult(1);
        }
    }

    private sealed class FakeTransaction : IUnitOfWorkTransaction
    {
        public bool Committed { get; private set; }

        public bool RolledBack { get; private set; }

        public Task CommitAsync()
        {
            Committed = true;
            return Task.CompletedTask;
        }

        public Task RollbackAsync()
        {
            RolledBack = true;
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
