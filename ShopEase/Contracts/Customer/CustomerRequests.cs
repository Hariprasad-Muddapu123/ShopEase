using ShopEase.ViewModels;

namespace ShopEase.Contracts.Customer;

public sealed record CustomerProfileSyncRequest(
    string UserId,
    string FullName,
    string Email,
    string Phone);

public sealed record SaveAddressRequest(
    string UserId,
    SavedAddressViewModel Address);

public sealed record CustomerWishlistRequest(
    string UserId,
    int ProductId);
