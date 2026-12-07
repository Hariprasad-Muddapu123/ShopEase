using Microsoft.EntityFrameworkCore;
using ShopEase.Contracts.Customer;
using ShopEase.CustomerService.Data;
using ShopEase.Models;
using ShopEase.Services.Interfaces;
using ShopEase.Services.Results;
using ShopEase.ViewModels;

namespace ShopEase.CustomerService.Services;

public sealed class CustomerStore(
    CustomerDbContext context,
    IProductService productService)
{
    public async Task<ProfileViewModel?> GetProfileAsync(string userId)
    {
        var profile = await context.CustomerProfiles.AsNoTracking()
            .SingleOrDefaultAsync(value => value.UserId == userId);
        return profile is null ? null : ToViewModel(profile);
    }

    public async Task<ProfileOperationResult> SyncProfileAsync(
        CustomerProfileSyncRequest request)
    {
        var profile = await context.CustomerProfiles
            .SingleOrDefaultAsync(value => value.UserId == request.UserId);
        if (profile is null)
        {
            profile = new CustomerProfile { UserId = request.UserId };
            context.CustomerProfiles.Add(profile);
        }

        profile.FullName = request.FullName.Trim();
        profile.Email = request.Email.Trim();
        profile.Phone = request.Phone.Trim();
        await context.SaveChangesAsync();
        return ProfileOperationResult.Success();
    }

    public Task<List<SavedAddress>> GetAddressesAsync(string userId) =>
        context.SavedAddresses.AsNoTracking()
            .Where(address => address.UserId == userId)
            .OrderByDescending(address => address.IsDefault)
            .ThenBy(address => address.Label)
            .ToListAsync();

    public Task<SavedAddress?> GetAddressAsync(int id, string userId) =>
        context.SavedAddresses.AsNoTracking()
            .SingleOrDefaultAsync(address => address.Id == id && address.UserId == userId);

    public async Task<ProfileOperationResult> SaveAddressAsync(SaveAddressRequest request)
    {
        await using var transaction = await context.Database.BeginTransactionAsync();
        var addresses = await context.SavedAddresses
            .Where(address => address.UserId == request.UserId)
            .OrderBy(address => address.Id)
            .ToListAsync();
        var address = request.Address.Id is null
            ? null
            : addresses.FirstOrDefault(value => value.Id == request.Address.Id);
        if (request.Address.Id is not null && address is null)
        {
            return ProfileOperationResult.Failure("Address not found.");
        }

        var isNew = address is null;
        address ??= new SavedAddress { UserId = request.UserId };
        var shouldBeDefault = request.Address.IsDefault || address.IsDefault || addresses.Count == 0;
        if (shouldBeDefault)
        {
            foreach (var value in addresses)
            {
                value.IsDefault = false;
            }
        }

        address.Label = request.Address.Label.Trim();
        address.RecipientName = request.Address.RecipientName.Trim();
        address.Phone = request.Address.Phone.Trim();
        address.AddressLine = request.Address.AddressLine.Trim();
        address.City = request.Address.City.Trim();
        address.State = request.Address.State.Trim();
        address.PostalCode = request.Address.PostalCode.Trim();
        address.IsDefault = shouldBeDefault;
        if (isNew)
        {
            context.SavedAddresses.Add(address);
        }

        await context.SaveChangesAsync();
        await transaction.CommitAsync();
        return ProfileOperationResult.Success();
    }

    public async Task<ProfileOperationResult> SetDefaultAddressAsync(int id, string userId)
    {
        await using var transaction = await context.Database.BeginTransactionAsync();
        var addresses = await context.SavedAddresses
            .Where(address => address.UserId == userId).ToListAsync();
        var selected = addresses.FirstOrDefault(address => address.Id == id);
        if (selected is null)
        {
            return ProfileOperationResult.Failure("Address not found.");
        }

        foreach (var address in addresses)
        {
            address.IsDefault = address.Id == id;
        }
        await context.SaveChangesAsync();
        await transaction.CommitAsync();
        return ProfileOperationResult.Success();
    }

    public async Task<ProfileOperationResult> DeleteAddressAsync(int id, string userId)
    {
        await using var transaction = await context.Database.BeginTransactionAsync();
        var addresses = await context.SavedAddresses
            .Where(address => address.UserId == userId)
            .OrderBy(address => address.Id).ToListAsync();
        var address = addresses.FirstOrDefault(value => value.Id == id);
        if (address is null)
        {
            return ProfileOperationResult.Failure("Address not found.");
        }

        if (address.IsDefault)
        {
            var replacement = addresses.FirstOrDefault(value => value.Id != id);
            if (replacement is not null)
            {
                replacement.IsDefault = true;
            }
        }
        context.SavedAddresses.Remove(address);
        await context.SaveChangesAsync();
        await transaction.CommitAsync();
        return ProfileOperationResult.Success();
    }

    public async Task<CheckoutViewModel?> GetCheckoutDefaultsAsync(string userId)
    {
        var profile = await context.CustomerProfiles.AsNoTracking()
            .SingleOrDefaultAsync(value => value.UserId == userId);
        if (profile is null)
        {
            return null;
        }
        var address = await context.SavedAddresses.AsNoTracking()
            .FirstOrDefaultAsync(value => value.UserId == userId && value.IsDefault);
        return new CheckoutViewModel
        {
            CustomerName = address?.RecipientName ?? profile.FullName,
            Email = profile.Email,
            Phone = address?.Phone ?? profile.Phone,
            Address = address?.AddressLine ?? string.Empty,
            City = address?.City ?? string.Empty,
            State = address?.State ?? string.Empty,
            PostalCode = address?.PostalCode ?? string.Empty
        };
    }

    public async Task<List<WishlistItem>> GetWishlistAsync(string userId)
    {
        var items = await context.WishlistItems.AsNoTracking()
            .Where(item => item.UserId == userId)
            .OrderByDescending(item => item.CreatedAtUtc).ToListAsync();
        var products = (await productService.GetAllAsync()).ToDictionary(product => product.Id);
        foreach (var item in items)
        {
            if (products.TryGetValue(item.ProductId, out var product))
            {
                item.Product = product;
            }
        }
        return items.Where(item => item.Product is not null).ToList();
    }

    public Task<bool> IsWishlistedAsync(int productId, string userId) =>
        context.WishlistItems.AnyAsync(item =>
            item.ProductId == productId && item.UserId == userId);

    public async Task<OperationResult> AddWishlistAsync(CustomerWishlistRequest request)
    {
        if (await productService.GetActiveByIdAsync(request.ProductId) is null)
        {
            return OperationResult.Failure("This product is no longer available.");
        }
        if (await IsWishlistedAsync(request.ProductId, request.UserId))
        {
            return OperationResult.Success("This product is already in your wishlist.");
        }
        context.WishlistItems.Add(new WishlistItem
        {
            UserId = request.UserId,
            ProductId = request.ProductId,
            CreatedAtUtc = DateTime.UtcNow
        });
        try
        {
            await context.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            return OperationResult.Success("This product is already in your wishlist.");
        }
        return OperationResult.Success("Product added to your wishlist.");
    }

    public async Task<OperationResult> RemoveWishlistAsync(CustomerWishlistRequest request)
    {
        var item = await context.WishlistItems.SingleOrDefaultAsync(value =>
            value.ProductId == request.ProductId && value.UserId == request.UserId);
        if (item is null)
        {
            return OperationResult.Failure("Wishlist item not found.");
        }
        context.WishlistItems.Remove(item);
        await context.SaveChangesAsync();
        return OperationResult.Success("Product removed from your wishlist.");
    }

    private static ProfileViewModel ToViewModel(CustomerProfile profile) => new()
    {
        FullName = profile.FullName,
        Email = profile.Email,
        Phone = profile.Phone
    };
}
