using Microsoft.EntityFrameworkCore;
using ShopEase.Models;

namespace ShopEase.Data;

public interface IOrderingDataContext
{
    DbSet<Order> Orders { get; }

    DbSet<OrderItem> OrderItems { get; }
}
