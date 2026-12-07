using Microsoft.EntityFrameworkCore;
using ShopEase.Models;

namespace ShopEase.Data;

public interface ICustomerDataContext
{
    DbSet<SavedAddress> SavedAddresses { get; }

    DbSet<WishlistItem> WishlistItems { get; }
}
