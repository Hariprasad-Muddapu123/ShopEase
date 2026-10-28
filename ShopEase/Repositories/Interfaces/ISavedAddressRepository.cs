using ShopEase.Models;

namespace ShopEase.Repositories.Interfaces;

public interface ISavedAddressRepository
{
    Task<List<SavedAddress>> GetByUserIdAsync(string userId);

    Task<SavedAddress?> GetDefaultByUserIdAsync(string userId);

    Task<SavedAddress?> GetByIdAndUserIdAsync(int id, string userId);

    Task<SavedAddress?> GetForUpdateAsync(int id, string userId);

    Task<List<SavedAddress>> GetForUpdateByUserIdAsync(string userId);

    Task ClearDefaultAsync(string userId);

    Task AddAsync(SavedAddress address);

    void Remove(SavedAddress address);
}
