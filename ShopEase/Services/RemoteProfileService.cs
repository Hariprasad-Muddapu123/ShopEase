using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using ShopEase.Contracts.Customer;
using ShopEase.Models;
using ShopEase.Services.Interfaces;
using ShopEase.Services.Results;
using ShopEase.ViewModels;

namespace ShopEase.Services;

/// <summary>
/// Uses the local Identity account to fill in a missing customer profile and keeps contact changes in sync.
/// </summary>
public sealed class RemoteProfileService(
    HttpClient httpClient,
    UserManager<ApplicationUser> userManager) : IProfileService
{
    public async Task<ProfileViewModel?> GetProfileAsync(string userId)
    {
        var profile = await GetOrNullAsync<ProfileViewModel>(
            $"api/customers/{Encode(userId)}/profile");
        if (profile is not null)
        {
            return profile;
        }

        var user = await userManager.FindByIdAsync(userId);
        if (user is null)
        {
            return null;
        }
        profile = new ProfileViewModel
        {
            FullName = user.FullName,
            Email = user.Email ?? string.Empty,
            Phone = user.PhoneNumber ?? string.Empty
        };
        var result = await PutResultAsync(
            $"api/customers/{Encode(userId)}/profile",
            new CustomerProfileSyncRequest(
                userId, profile.FullName, profile.Email, profile.Phone));
        return result.Succeeded ? profile : null;
    }

    public async Task<ProfileOperationResult> UpdateProfileAsync(
        string userId,
        ProfileViewModel profile)
    {
        var user = await userManager.FindByIdAsync(userId);
        if (user is null)
        {
            return ProfileOperationResult.Failure("User account not found.");
        }
        var previous = await GetProfileAsync(userId);
        if (previous is null)
        {
            return ProfileOperationResult.Failure("Customer profile not found.");
        }

        var request = new CustomerProfileSyncRequest(
            userId,
            profile.FullName,
            user.Email ?? profile.Email,
            profile.Phone);
        var remoteResult = await PutResultAsync(
            $"api/customers/{Encode(userId)}/profile",
            request);
        if (!remoteResult.Succeeded)
        {
            return remoteResult;
        }

        user.FullName = profile.FullName.Trim();
        user.PhoneNumber = profile.Phone.Trim();
        var identityResult = await userManager.UpdateAsync(user);
        if (identityResult.Succeeded)
        {
            return ProfileOperationResult.Success();
        }

        await PutResultAsync(
            $"api/customers/{Encode(userId)}/profile",
            new CustomerProfileSyncRequest(
                userId,
                previous.FullName,
                previous.Email,
                previous.Phone));
        return ProfileOperationResult.Failure(string.Join(
            " ", identityResult.Errors.Select(error => error.Description)));
    }

    public async Task<List<SavedAddress>> GetAddressesAsync(string userId) =>
        await httpClient.GetFromJsonAsync<List<SavedAddress>>(
            $"api/customers/{Encode(userId)}/addresses") ?? [];

    public Task<SavedAddress?> GetAddressAsync(int id, string userId) =>
        GetOrNullAsync<SavedAddress>($"api/customers/{Encode(userId)}/addresses/{id}");

    public Task<ProfileOperationResult> SaveAddressAsync(
        string userId,
        SavedAddressViewModel address) =>
        PostResultAsync(
            $"api/customers/{Encode(userId)}/addresses",
            new SaveAddressRequest(userId, address));

    public Task<ProfileOperationResult> SetDefaultAddressAsync(int id, string userId) =>
        PutResultAsync<object?>(
            $"api/customers/{Encode(userId)}/addresses/{id}/default",
            null);

    public Task<ProfileOperationResult> DeleteAddressAsync(int id, string userId) =>
        DeleteResultAsync($"api/customers/{Encode(userId)}/addresses/{id}");

    public async Task<CheckoutViewModel?> GetCheckoutDefaultsAsync(string userId)
    {
        var uri = $"api/customers/{Encode(userId)}/checkout-defaults";
        var checkout = await GetOrNullAsync<CheckoutViewModel>(uri);
        if (checkout is not null)
        {
            return checkout;
        }

        return await GetProfileAsync(userId) is null
            ? null
            : await GetOrNullAsync<CheckoutViewModel>(uri);
    }

    private async Task<T?> GetOrNullAsync<T>(string uri)
    {
        var response = await httpClient.GetAsync(uri);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return default;
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<T>();
    }

    private async Task<ProfileOperationResult> PostResultAsync<T>(string uri, T value)
    {
        var response = await httpClient.PostAsJsonAsync(uri, value);
        response.EnsureSuccessStatusCode();
        return await ReadResultAsync(response);
    }

    private async Task<ProfileOperationResult> PutResultAsync<T>(string uri, T value)
    {
        var response = await httpClient.PutAsJsonAsync(uri, value);
        response.EnsureSuccessStatusCode();
        return await ReadResultAsync(response);
    }

    private async Task<ProfileOperationResult> DeleteResultAsync(string uri)
    {
        var response = await httpClient.DeleteAsync(uri);
        response.EnsureSuccessStatusCode();
        return await ReadResultAsync(response);
    }

    private static async Task<ProfileOperationResult> ReadResultAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<ProfileOperationResult>()
            ?? ProfileOperationResult.Failure("The Customer service returned an empty response.");

    private static string Encode(string value) => Uri.EscapeDataString(value);
}
