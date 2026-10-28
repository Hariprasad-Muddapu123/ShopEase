using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using ShopEase.Models;
using ShopEase.Services.Interfaces;
using ShopEase.ViewModels;

namespace ShopEase.Controllers;

[Authorize]
public class ProfileController(
    IProfileService profileService,
    UserManager<ApplicationUser> userManager,
    SignInManager<ApplicationUser> signInManager) : Controller
{
    private readonly IProfileService _profileService = profileService;
    private readonly UserManager<ApplicationUser> _userManager = userManager;
    private readonly SignInManager<ApplicationUser> _signInManager = signInManager;

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var profile = await _profileService.GetProfileAsync(GetUserId());
        return profile is null ? Challenge() : View(profile);
    }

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

    [HttpGet]
    public async Task<IActionResult> Addresses()
    {
        var addresses = await _profileService.GetAddressesAsync(GetUserId());
        return View(addresses);
    }

    [HttpGet]
    public IActionResult CreateAddress()
    {
        return View(new SavedAddressViewModel { Label = "Home" });
    }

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

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SetDefaultAddress(int id)
    {
        var result = await _profileService.SetDefaultAddressAsync(id, GetUserId());
        TempData[result.Succeeded ? "SuccessMessage" : "ErrorMessage"] =
            result.Succeeded ? "Default address updated." : result.ErrorMessage;

        return RedirectToAction(nameof(Addresses));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteAddress(int id)
    {
        var result = await _profileService.DeleteAddressAsync(id, GetUserId());
        TempData[result.Succeeded ? "SuccessMessage" : "ErrorMessage"] =
            result.Succeeded ? "Saved address deleted." : result.ErrorMessage;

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
