using ShopEase.Models;

namespace ShopEase.Services.Interfaces;

public interface IOrderEventWriter
{
    Task AddOrderPlacedAsync(Order order);

    Task AddOrderStatusChangedAsync(Order order);
}
