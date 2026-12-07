using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using ShopEase.Models;
using ShopEase.Services.Interfaces;
using ShopEase.ViewModels;

namespace ShopEase.Controllers;

/// <summary>
/// Handles customer contact details, saved delivery addresses, and the default address for checkout.
/// </summary>
[Authorize]
public class ProfileController( IProfileService profileService, UserManager<ApplicationUser> userManager, SignInManager<ApplicationUser> signInManager) : Controller
{
    private readonly IProfileService _profileService = profileService;
    private readonly UserManager<ApplicationUser> _userManager = userManager;
    private readonly SignInManager<ApplicationUser> _signInManager = signInManager;

    /// <summary>
    /// Loads the signed-in customer's contact details for editing.
    /// </summary>
    /// <returns>The profile form, or a sign-in challenge if the profile is unavailable.</returns>
    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var profile = await _profileService.GetProfileAsync(GetUserId());
        return profile is null ? Challenge() : View(profile);
    }

    /// <summary>
    /// Updates the customer's name and phone number and refreshes their sign-in.
    /// </summary>
    /// <param name="profile">The name and phone number submitted by the customer.</param>
    /// <returns>A redirect to the profile on success, or the form with validation or save errors.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Index(ProfileViewModel profile)
    {
        if (!ModelState.IsValid)
        {
            return View(profile);
        }

        var userId = GetUserId();
        var result = await _profileService.UpdateProfileAsync(userId, profile);

        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, result.ErrorMessage!);
            return View(profile);
        }

        var user = await _userManager.FindByIdAsync(userId);
        if (user is not null)
        {
            await _signInManager.RefreshSignInAsync(user);
        }

        TempData["SuccessMessage"] = "Your profile has been updated.";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>
    /// Lists the customer's saved delivery addresses.
    /// </summary>
    /// <returns>The address book page.</returns>
    [HttpGet]
    public async Task<IActionResult> Addresses()
    {
        var addresses = await _profileService.GetAddressesAsync(GetUserId());
        return View(addresses);
    }

    /// <summary>
    /// Opens the form for adding a delivery address.
    /// </summary>
    /// <returns>A new address form with the label set to Home.</returns>
    [HttpGet]
    public IActionResult CreateAddress()
    {
        return View(new SavedAddressViewModel { Label = "Home" });
    }

    /// <summary>
    /// Adds a delivery address to the customer's address book.
    /// </summary>
    /// <param name="address">The delivery address and default-address choice from the form.</param>
    /// <returns>A redirect to the address book, or the form with validation or save errors.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateAddress(SavedAddressViewModel address)
    {
        if (!ModelState.IsValid)
        {
            return View(address);
        }

        var result = await _profileService.SaveAddressAsync(GetUserId(), address);
        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, result.ErrorMessage!);
            return View(address);
        }

        TempData["SuccessMessage"] = "Saved address added.";
        return RedirectToAction(nameof(Addresses));
    }

    /// <summary>
    /// Loads one of the customer's saved addresses for editing.
    /// </summary>
    /// <param name="id">The saved address ID.</param>
    /// <returns>The address form, or HTTP 404 if the address cannot be found for this customer.</returns>
    [HttpGet]
    public async Task<IActionResult> EditAddress(int id)
    {
        var address = await _profileService.GetAddressAsync(id, GetUserId());
        if (address is null)
        {
            return NotFound();
        }

        return View(ToViewModel(address));
    }

    /// <summary>
    /// Saves changes to the customer's selected address.
    /// </summary>
    /// <param name="id">The saved address ID from the URL.</param>
    /// <param name="address">The updated address details and default-address choice.</param>
    /// <returns>A redirect to the address book, or the form with validation or save errors.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EditAddress(int id, SavedAddressViewModel address)
    {
        address.Id = id;

        if (!ModelState.IsValid)
        {
            return View(address);
        }

        var result = await _profileService.SaveAddressAsync(GetUserId(), address);
        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, result.ErrorMessage!);
            return View(address);
        }

        TempData["SuccessMessage"] = "Saved address updated.";
        return RedirectToAction(nameof(Addresses));
    }

    /// <summary>
    /// Selects the saved address to use by default at checkout.
    /// </summary>
    /// <param name="id">The ID of the address to use by default.</param>
    /// <returns>A redirect to the address book with a success or error message.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SetDefaultAddress(int id)
    {
        var result = await _profileService.SetDefaultAddressAsync(id, GetUserId());
        TempData[result.Succeeded ? "SuccessMessage" : "ErrorMessage"] = result.Succeeded ? "Default address updated." : result.ErrorMessage;

        return RedirectToAction(nameof(Addresses));
    }

    /// <summary>
    /// Removes a delivery address from the customer's address book.
    /// </summary>
    /// <param name="id">The ID of the saved address to remove.</param>
    /// <returns>A redirect to the address book with a success or error message.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteAddress(int id)
    {
        var result = await _profileService.DeleteAddressAsync(id, GetUserId());
        TempData[result.Succeeded ? "SuccessMessage" : "ErrorMessage"] = result.Succeeded ? "Saved address deleted." : result.ErrorMessage;

        return RedirectToAction(nameof(Addresses));
    }

    private string GetUserId()
    {
        return User.FindFirstValue(ClaimTypes.NameIdentifier)!;
    }

    private static SavedAddressViewModel ToViewModel(SavedAddress address)
    {
        return new SavedAddressViewModel
        {
            Id = address.Id,
            Label = address.Label,
            RecipientName = address.RecipientName,
            Phone = address.Phone,
            AddressLine = address.AddressLine,
            City = address.City,
            State = address.State,
            PostalCode = address.PostalCode,
            IsDefault = address.IsDefault
        };
    }
}
