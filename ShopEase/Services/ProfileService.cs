using Microsoft.AspNetCore.Identity;
using ShopEase.Models;
using ShopEase.Repositories.Interfaces;
using ShopEase.Services.Interfaces;
using ShopEase.Services.Results;
using ShopEase.ViewModels;

namespace ShopEase.Services;

public class ProfileService(
    UserManager<ApplicationUser> userManager,
    ISavedAddressRepository savedAddressRepository,
    IUnitOfWork unitOfWork) : IProfileService
{
    private readonly UserManager<ApplicationUser> _userManager = userManager;
    private readonly ISavedAddressRepository _savedAddressRepository =
        savedAddressRepository;
    private readonly IUnitOfWork _unitOfWork = unitOfWork;

    public async Task<ProfileViewModel?> GetProfileAsync(string userId)
    {
        var user = await _userManager.FindByIdAsync(userId);

        return user is null
            ? null
            : new ProfileViewModel
            {
                FullName = user.FullName,
                Email = user.Email ?? string.Empty,
                Phone = user.PhoneNumber ?? string.Empty
            };
    }

    public async Task<ProfileOperationResult> UpdateProfileAsync(
        string userId,
        ProfileViewModel profile)
    {
        var user = await _userManager.FindByIdAsync(userId);

        if (user is null)
        {
            return ProfileOperationResult.Failure("User account not found.");
        }

        user.FullName = profile.FullName.Trim();
        user.PhoneNumber = profile.Phone.Trim();

        var result = await _userManager.UpdateAsync(user);

        return result.Succeeded
            ? ProfileOperationResult.Success()
            : ProfileOperationResult.Failure(string.Join(
                " ",
                result.Errors.Select(error => error.Description)));
    }

    public Task<List<SavedAddress>> GetAddressesAsync(string userId)
    {
        return _savedAddressRepository.GetByUserIdAsync(userId);
    }

    public Task<SavedAddress?> GetAddressAsync(int id, string userId)
    {
        return _savedAddressRepository.GetByIdAndUserIdAsync(id, userId);
    }

    public async Task<ProfileOperationResult> SaveAddressAsync(
        string userId,
        SavedAddressViewModel addressModel)
    {
        await using var transaction =
            await _unitOfWork.BeginTransactionAsync();

        try
        {
            var addresses = await _savedAddressRepository
                .GetForUpdateByUserIdAsync(userId);
            var address = addressModel.Id is null
                ? null
                : addresses.FirstOrDefault(savedAddress =>
                    savedAddress.Id == addressModel.Id.Value);

            if (addressModel.Id is not null && address is null)
            {
                await transaction.RollbackAsync();
                return ProfileOperationResult.Failure("Address not found.");
            }

            var isNewAddress = address is null;
            address ??= new SavedAddress { UserId = userId };

            var shouldBeDefault = addressModel.IsDefault ||
                                  address.IsDefault ||
                                  addresses.Count == 0;

            if (shouldBeDefault)
            {
                await _savedAddressRepository.ClearDefaultAsync(userId);
            }

            address.Label = addressModel.Label.Trim();
            address.RecipientName = addressModel.RecipientName.Trim();
            address.Phone = addressModel.Phone.Trim();
            address.AddressLine = addressModel.AddressLine.Trim();
            address.City = addressModel.City.Trim();
            address.State = addressModel.State.Trim();
            address.PostalCode = addressModel.PostalCode.Trim();
            address.IsDefault = shouldBeDefault;

            if (isNewAddress)
            {
                await _savedAddressRepository.AddAsync(address);
            }

            await _unitOfWork.SaveChangesAsync();
            await transaction.CommitAsync();

            return ProfileOperationResult.Success();
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task<ProfileOperationResult> SetDefaultAddressAsync(
        int id,
        string userId)
    {
        await using var transaction =
            await _unitOfWork.BeginTransactionAsync();

        try
        {
            var address = await _savedAddressRepository
                .GetForUpdateAsync(id, userId);

            if (address is null)
            {
                await transaction.RollbackAsync();
                return ProfileOperationResult.Failure("Address not found.");
            }

            await _savedAddressRepository.ClearDefaultAsync(userId);
            address.IsDefault = true;
            await _unitOfWork.SaveChangesAsync();
            await transaction.CommitAsync();

            return ProfileOperationResult.Success();
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task<ProfileOperationResult> DeleteAddressAsync(
        int id,
        string userId)
    {
        await using var transaction =
            await _unitOfWork.BeginTransactionAsync();

        try
        {
            var addresses = await _savedAddressRepository
                .GetForUpdateByUserIdAsync(userId);
            var address = addresses.FirstOrDefault(savedAddress =>
                savedAddress.Id == id);

            if (address is null)
            {
                await transaction.RollbackAsync();
                return ProfileOperationResult.Failure("Address not found.");
            }

            var replacementDefault = address.IsDefault
                ? addresses.FirstOrDefault(savedAddress =>
                    savedAddress.Id != address.Id)
                : null;

            if (replacementDefault is not null)
            {
                replacementDefault.IsDefault = true;
            }

            _savedAddressRepository.Remove(address);
            await _unitOfWork.SaveChangesAsync();
            await transaction.CommitAsync();

            return ProfileOperationResult.Success();
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task<CheckoutViewModel?> GetCheckoutDefaultsAsync(
        string userId)
    {
        var user = await _userManager.FindByIdAsync(userId);

        if (user is null)
        {
            return null;
        }

        var defaultAddress = await _savedAddressRepository
            .GetDefaultByUserIdAsync(userId);

        return new CheckoutViewModel
        {
            CustomerName = defaultAddress?.RecipientName ?? user.FullName,
            Email = user.Email ?? string.Empty,
            Phone = defaultAddress?.Phone ?? user.PhoneNumber ?? string.Empty,
            Address = defaultAddress?.AddressLine ?? string.Empty,
            City = defaultAddress?.City ?? string.Empty,
            State = defaultAddress?.State ?? string.Empty,
            PostalCode = defaultAddress?.PostalCode ?? string.Empty
        };
    }
}
