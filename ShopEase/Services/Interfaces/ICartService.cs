using ShopEase.Models;
using ShopEase.Services.Results;
using ShopEase.ViewModels;

namespace ShopEase.Services.Interfaces;

public interface ICartService
{
    Task<CartViewModel> GetCartAsync();

    Task<IReadOnlyList<CartItem>> GetItemsAsync();

    Task<CartOperationResult> AddAsync(int productId, int quantity);

    Task<CartOperationResult> UpdateAsync(int productId, int quantity);

    Task RemoveAsync(int productId);

    Task ClearAsync();
}
