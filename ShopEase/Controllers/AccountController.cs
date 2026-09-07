using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace ShopEase.Controllers;

public class AccountController( SignInManager<IdentityUser> signInManager, UserManager<IdentityUser> userManager, IConfiguration configuration) : Controller
{
    private readonly SignInManager<IdentityUser> _signInManager = signInManager;
    private readonly UserManager<IdentityUser> _userManager = userManager;
    private readonly IConfiguration _configuration = configuration;

    [HttpGet]
    [AllowAnonymous]
    public IActionResult Login(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true)
            return RedirectToAction("Index", "Home");

        ViewData["ReturnUrl"] = returnUrl;
        return View();
    }

    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public IActionResult ExternalLogin( string provider, string? returnUrl = null)
    {
        var redirectUrl = Url.Action( nameof(ExternalLoginCallback), "Account", new { returnUrl });

        var properties = _signInManager.ConfigureExternalAuthenticationProperties( provider, redirectUrl);

        return Challenge(properties, provider);
    }

    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> ExternalLoginCallback( string? returnUrl = null,  string? remoteError = null)
    {
        returnUrl ??= Url.Content("~/");

        if (!string.IsNullOrWhiteSpace(remoteError))
        {
            TempData["ErrorMessage"] = $"Google authentication failed: {remoteError}";

            return RedirectToAction(nameof(Login));
        }

        var loginInfo =
            await _signInManager.GetExternalLoginInfoAsync();

        if (loginInfo is null)
        {
            TempData["ErrorMessage"] = "Unable to obtain Google login information.";

            return RedirectToAction(nameof(Login));
        }

        var existingLoginResult = await _signInManager.ExternalLoginSignInAsync( loginInfo.LoginProvider, loginInfo.ProviderKey, isPersistent: false, bypassTwoFactor: true);

        if (existingLoginResult.Succeeded)
        {
            return LocalRedirect(returnUrl);
        }

        var email = loginInfo.Principal.FindFirstValue( ClaimTypes.Email);

        if (string.IsNullOrWhiteSpace(email))
        {
            TempData["ErrorMessage"] = "Google did not provide an email address.";

            return RedirectToAction(nameof(Login));
        }

        var user = await _userManager.FindByEmailAsync(email);

        if (user is null)
        {
            user = new IdentityUser
            {
                UserName = email,
                Email = email,
                EmailConfirmed = true
            };

            var createResult =
                await _userManager.CreateAsync(user);

            if (!createResult.Succeeded)
            {
                TempData["ErrorMessage"] = string.Join( " ", createResult.Errors.Select(error => error.Description));

                return RedirectToAction(nameof(Login));
            }
        }

        var userLogins = await _userManager.GetLoginsAsync(user);

        var googleLoginAlreadyExists = userLogins.Any(login => login.LoginProvider == loginInfo.LoginProvider && login.ProviderKey == loginInfo.ProviderKey);

        if (!googleLoginAlreadyExists)
        {
            var addLoginResult =
                await _userManager.AddLoginAsync(user, loginInfo);

            if (!addLoginResult.Succeeded)
            {
                TempData["ErrorMessage"] = string.Join( " ", addLoginResult.Errors.Select(error => error.Description));

                return RedirectToAction(nameof(Login));
            }
        }

        await AssignRoleAsync(user, email);

        await _signInManager.SignInAsync(
            user,
            isPersistent: false);

        return LocalRedirect(returnUrl);
    }

    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await _signInManager.SignOutAsync();

        return RedirectToAction("Index", "Home");
    }

    [HttpGet]
    public IActionResult AccessDenied()
    {
        return View();
    }

    private async Task AssignRoleAsync( IdentityUser user, string email)
    {
        var adminEmail =
            _configuration["AdminUser:Email"];

        var shouldBeAdmin = !string.IsNullOrWhiteSpace(adminEmail) && string.Equals( email, adminEmail, StringComparison.OrdinalIgnoreCase);

        var requiredRole = shouldBeAdmin ? "Admin" : "Customer";

        if (!await _userManager.IsInRoleAsync( user, requiredRole))
        {
            await _userManager.AddToRoleAsync( user, requiredRole);
        }
    }
}