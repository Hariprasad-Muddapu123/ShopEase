using ShopEase.Models;
using ShopEase.Services.Results;
using ShopEase.ViewModels;

namespace ShopEase.Services.Interfaces;

public interface ICartService
{
    CartViewModel GetCart();

    IReadOnlyList<CartItem> GetItems();

    Task<CartOperationResult> AddAsync(int productId, int quantity);

    Task<CartOperationResult> UpdateAsync(int productId, int quantity);

    void Remove(int productId);

    void Clear();
}
