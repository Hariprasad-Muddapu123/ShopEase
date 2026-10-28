using ShopEase.Models;
using ShopEase.Repositories.Interfaces;
using ShopEase.Services.Interfaces;
using ShopEase.Services.Results;
using ShopEase.ViewModels;

namespace ShopEase.Services;

public class OrderService : IOrderService
{
    private readonly IOrderRepository _orderRepository;
    private readonly IProductRepository _productRepository;
    private readonly IUnitOfWork _unitOfWork;

    public OrderService(
        IOrderRepository orderRepository,
        IProductRepository productRepository,
        IUnitOfWork unitOfWork)
    {
        _orderRepository = orderRepository;
        _productRepository = productRepository;
        _unitOfWork = unitOfWork;
    }

    public Task<List<Order>> GetOrdersForUserAsync(string userId)
    {
        return _orderRepository.GetByUserIdAsync(userId);
    }

    public Task<List<Order>> GetAllOrdersAsync()
    {
        return _orderRepository.GetAllAsync();
    }

    public async Task<PlaceOrderResult> PlaceOrderAsync(
        string userId,
        CheckoutViewModel checkout,
        IReadOnlyCollection<CartItem> cartItems)
    {
        if (cartItems.Count == 0)
        {
            return PlaceOrderResult.Failure(
                "Your shopping cart is empty.");
        }

        await using var transaction =
            await _unitOfWork.BeginTransactionAsync();

        try
        {
            var products = await _productRepository.GetByIdsAsync(
                cartItems.Select(item => item.ProductId));

            var productsById = products.ToDictionary(product => product.Id);
            var orderItems = new List<OrderItem>();

            foreach (var cartItem in cartItems)
            {
                if (!productsById.TryGetValue(
                        cartItem.ProductId,
                        out var product) ||
                    !product.IsActive ||
                    cartItem.Quantity <= 0)
                {
                    await transaction.RollbackAsync();

                    return PlaceOrderResult.Failure(
                        $"{cartItem.ProductName} does not have sufficient stock.");
                }

                var stockUpdated =
                    await _productRepository.TryDecreaseStockAsync(
                        product.Id,
                        cartItem.Quantity);

                if (!stockUpdated)
                {
                    await transaction.RollbackAsync();

                    return PlaceOrderResult.Failure(
                        $"{cartItem.ProductName} does not have sufficient stock.");
                }

                orderItems.Add(new OrderItem
                {
                    ProductId = product.Id,
                    ProductName = product.Name,
                    Price = cartItem.Price,
                    Quantity = cartItem.Quantity,
                    Total = cartItem.Price * cartItem.Quantity
                });
            }

            var order = new Order
            {
                UserId = userId,
                CustomerName = checkout.CustomerName,
                Email = checkout.Email,
                Phone = checkout.Phone,
                Address = checkout.Address,
                City = checkout.City,
                State = checkout.State,
                PostalCode = checkout.PostalCode,
                OrderDate = DateTime.UtcNow,
                TotalAmount = orderItems.Sum(item => item.Total),
                Status = OrderStatuses.Placed,
                OrderItems = orderItems
            };

            await _orderRepository.AddAsync(order);
            await _unitOfWork.SaveChangesAsync();
            await transaction.CommitAsync();

            return PlaceOrderResult.Success(order.Id);
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public Task<Order?> GetOrderAsync(
        int orderId,
        string userId,
        bool canViewAllOrders)
    {
        return canViewAllOrders
            ? _orderRepository.GetByIdAsync(orderId)
            : _orderRepository.GetByIdAndUserIdAsync(orderId, userId);
    }

    public async Task<UpdateOrderStatusResult> UpdateOrderStatusAsync(
        int orderId,
        string status)
    {
        if (!OrderStatuses.All.Contains(status))
        {
            return UpdateOrderStatusResult.Failure("Invalid order status.");
        }

        await using var transaction =
            await _unitOfWork.BeginTransactionAsync();

        try
        {
            var order = await _orderRepository.GetByIdAsync(orderId);

            if (order is null)
            {
                await transaction.RollbackAsync();
                return UpdateOrderStatusResult.Failure("Order not found.");
            }

            if (!OrderStatuses.CanTransition(order.Status, status))
            {
                await transaction.RollbackAsync();
                return UpdateOrderStatusResult.Failure(
                    $"An order with status '{order.Status}' cannot be changed to '{status}'.");
            }

            if (status == OrderStatuses.Cancelled)
            {
                foreach (var item in order.OrderItems)
                {
                    var stockRestored =
                        await _productRepository.TryIncreaseStockAsync(
                            item.ProductId,
                            item.Quantity);

                    if (!stockRestored)
                    {
                        await transaction.RollbackAsync();
                        return UpdateOrderStatusResult.Failure(
                            "Unable to restore stock for this order.");
                    }
                }
            }

            order.Status = status;
            _orderRepository.Update(order);
            await _unitOfWork.SaveChangesAsync();
            await transaction.CommitAsync();

            return UpdateOrderStatusResult.Success();
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }
}
