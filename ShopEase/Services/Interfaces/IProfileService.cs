using ShopEase.Models;
using ShopEase.Services.Results;
using ShopEase.ViewModels;

namespace ShopEase.Services.Interfaces;

public interface IProfileService
{
    Task<ProfileViewModel?> GetProfileAsync(string userId);

    Task<ProfileOperationResult> UpdateProfileAsync(
        string userId,
        ProfileViewModel profile);

    Task<List<SavedAddress>> GetAddressesAsync(string userId);

    Task<SavedAddress?> GetAddressAsync(int id, string userId);

    Task<ProfileOperationResult> SaveAddressAsync(
        string userId,
        SavedAddressViewModel address);

    Task<ProfileOperationResult> SetDefaultAddressAsync(
        int id,
        string userId);

    Task<ProfileOperationResult> DeleteAddressAsync(
        int id,
        string userId);

    Task<CheckoutViewModel?> GetCheckoutDefaultsAsync(string userId);
}
