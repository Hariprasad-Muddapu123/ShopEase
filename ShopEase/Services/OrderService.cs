using ShopEase.Contracts.Inventory;
using ShopEase.Models;
using ShopEase.Repositories.Interfaces;
using ShopEase.Services.Interfaces;
using ShopEase.Services.Results;
using ShopEase.ViewModels;

namespace ShopEase.Services;

public class OrderService : IOrderService
{
    private readonly IOrderRepository _orderRepository;
    private readonly IInventoryService _inventoryService;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IOrderEventWriter? _eventWriter;

    public OrderService(
        IOrderRepository orderRepository,
        IInventoryService inventoryService,
        IUnitOfWork unitOfWork,
        IOrderEventWriter? eventWriter = null)
    {
        _orderRepository = orderRepository;
        _inventoryService = inventoryService;
        _unitOfWork = unitOfWork;
        _eventWriter = eventWriter;
    }

    public Task<List<Order>> GetOrdersForUserAsync(string userId)
    {
        return _orderRepository.GetByUserIdAsync(userId);
    }

    public Task<List<Order>> GetAllOrdersAsync()
    {
        return _orderRepository.GetAllAsync();
    }

    public Task<bool> HasDeliveredProductAsync(string userId, int productId)
    {
        return _orderRepository.HasDeliveredProductAsync(userId, productId);
    }

    /// <summary>
    /// Reserves stock and saves an order, or returns the existing order for a repeated checkout.
    /// </summary>
    /// <param name="userId">The customer placing the order.</param>
    /// <param name="checkout">The delivery details and optional ID used to recognize a repeated checkout.</param>
    /// <param name="cartItems">The product quantities and prices submitted at checkout.</param>
    /// <returns>The order ID and whether the cart still matches it, or a failure result if the order cannot be placed.</returns>
    public async Task<PlaceOrderResult> PlaceOrderAsync( string userId, CheckoutViewModel checkout, IReadOnlyCollection<CartItem> cartItems)
    {
        // Retried checkouts share a prefix. Each submission owns a separate reservation
        // so releasing a failed attempt cannot release the stock for the saved order.
        var reservationPrefix = checkout.CheckoutId is { } checkoutId && checkoutId != Guid.Empty
            ? $"checkout-{checkoutId:N}-"
            : null;
        var existing = await FindExistingCheckoutAsync(userId, reservationPrefix);
        if (existing is not null)
        {
            return ReplayOrder(existing, cartItems);
        }

        if (cartItems.Count == 0)
        {
            return PlaceOrderResult.Failure( "Your shopping cart is empty.");
        }

        var reservationId = reservationPrefix + Guid.NewGuid().ToString("N");
        var reservation = await _inventoryService.ReserveAsync(
            reservationId,
            cartItems.Select(item => new InventoryRequestItem(
                item.ProductId,
                item.Quantity)).ToList());

        if (!reservation.Succeeded)
        {
            existing = await FindExistingCheckoutAsync(userId, reservationPrefix);
            return existing is null
                ? PlaceOrderResult.Failure(reservation.ErrorMessage)
                : ReplayOrder(existing, cartItems);
        }

        var orderSaved = false;
        try
        {
            var productsById = reservation.Items.ToDictionary(item => item.ProductId);
            var orderItems = new List<OrderItem>();

            foreach (var cartItem in cartItems)
            {
                if (!productsById.TryGetValue(cartItem.ProductId, out var product) ||
                    cartItem.Quantity <= 0)
                {
                    return PlaceOrderResult.Failure(
                        $"{cartItem.ProductName} does not have sufficient stock.");
                }

                orderItems.Add(new OrderItem
                {
                    ProductId = product.ProductId,
                    ProductName = product.ProductName,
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
                InventoryReservationId = reservationId,
                OrderItems = orderItems
            };

            await using var transaction = await _unitOfWork.BeginTransactionAsync();

            try
            {
                // Recheck under SQLite's write transaction before inserting an order.
                existing = await FindExistingCheckoutAsync(userId, reservationPrefix);
                if (existing is not null)
                {
                    return ReplayOrder(existing, cartItems);
                }

                await _orderRepository.AddAsync(order);
                await _unitOfWork.SaveChangesAsync();
                if (_eventWriter is not null)
                {
                    await _eventWriter.AddOrderPlacedAsync(order);
                    await _unitOfWork.SaveChangesAsync();
                }
                await transaction.CommitAsync();
                orderSaved = true;
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }

            return PlaceOrderResult.Success(order.Id);
        }
        finally
        {
            if (!orderSaved)
            {
                await _inventoryService.ReleaseAsync(reservationId);
            }
        }
    }

    private Task<Order?> FindExistingCheckoutAsync(string userId, string? reservationPrefix) =>
        reservationPrefix is null
            ? Task.FromResult<Order?>(null)
            : _orderRepository.FindByReservationPrefixAsync(userId, reservationPrefix);

    private static PlaceOrderResult ReplayOrder(Order order, IReadOnlyCollection<CartItem> cartItems) =>
        PlaceOrderResult.Success(order.Id) with
        {
            CartMatchesOrder = order.OrderItems.Select(item => (item.ProductId, item.Quantity, item.Price))
                .Order().SequenceEqual(cartItems.Select(item => (item.ProductId, item.Quantity, item.Price)).Order())
        };

    public Task<Order?> GetOrderAsync( int orderId, string userId, bool canViewAllOrders)
    {
        return canViewAllOrders ? _orderRepository.GetByIdAsync(orderId) : _orderRepository.GetByIdAndUserIdAsync(orderId, userId);
    }

    /// <summary>
    /// Changes an order's status. For cancellations, it restores stock and tries to undo that change if saving fails.
    /// </summary>
    /// <param name="orderId">The ID of the order to update.</param>
    /// <param name="status">The requested order status.</param>
    /// <returns>Success, or a failure result for a missing order, an invalid status change, or stock that could not be restored.</returns>
    public async Task<UpdateOrderStatusResult> UpdateOrderStatusAsync( int orderId, string status)
    {
        if (!OrderStatuses.All.Contains(status))
        {
            return UpdateOrderStatusResult.Failure("Invalid order status.");
        }

        var order = await _orderRepository.GetByIdAsync(orderId);

        if (order is null)
        {
            return UpdateOrderStatusResult.Failure("Order not found.");
        }

        if (!OrderStatuses.CanTransition(order.Status, status))
        {
            return UpdateOrderStatusResult.Failure( $"An order with status '{order.Status}' cannot be changed to '{status}'.");
        }

        var inventoryChanged = false;
        var restockOperationId = $"cancel-order-{order.Id}";
        var inventoryItems = order.OrderItems.Select(item => new InventoryRequestItem(
            item.ProductId,
            item.Quantity)).ToList();

        if (status == OrderStatuses.Cancelled)
        {
            inventoryChanged = !string.IsNullOrWhiteSpace(order.InventoryReservationId)
                ? await _inventoryService.ReleaseAsync(order.InventoryReservationId)
                : await _inventoryService.RestockAsync(
                    restockOperationId,
                    inventoryItems);

            if (!inventoryChanged)
            {
                return UpdateOrderStatusResult.Failure(
                    "Unable to restore stock for this order.");
            }
        }

        try
        {
            await using var transaction = await _unitOfWork.BeginTransactionAsync();

            try
            {
                order.Status = status;
                _orderRepository.Update(order);
                if (_eventWriter is not null)
                {
                    await _eventWriter.AddOrderStatusChangedAsync(order);
                }
                await _unitOfWork.SaveChangesAsync();
                await transaction.CommitAsync();
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }

            return UpdateOrderStatusResult.Success();
        }
        catch (Exception exception)
        {
            if (inventoryChanged)
            {
                var compensated = !string.IsNullOrWhiteSpace(order.InventoryReservationId)
                    ? await _inventoryService.ReinstateAsync(order.InventoryReservationId)
                    : await _inventoryService.UndoRestockAsync(
                        restockOperationId,
                        inventoryItems);

                if (!compensated)
                {
                    throw new InvalidOperationException(
                        "The order update failed and its inventory change could not be compensated.",
                        exception);
                }
            }

            throw;
        }
    }
}
