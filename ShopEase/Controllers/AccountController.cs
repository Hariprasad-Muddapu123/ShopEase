using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using ShopEase.Services.Interfaces;

namespace ShopEase.Controllers;

public class AccountController : Controller
{
    private const string GoogleProvider = "Google";

    private readonly SignInManager<IdentityUser> _signInManager;
    private readonly UserManager<IdentityUser> _userManager;
    private readonly IUserRoleService _userRoleService;

    public AccountController(
        SignInManager<IdentityUser> signInManager,
        UserManager<IdentityUser> userManager,
        IUserRoleService userRoleService)
    {
        _signInManager = signInManager;
        _userManager = userManager;
        _userRoleService = userRoleService;
    }

    [HttpGet]
    [AllowAnonymous]
    public IActionResult Login(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectToAction("Index", "Home");
        }

        ViewData["ReturnUrl"] = returnUrl;
        return View();
    }

    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public IActionResult ExternalLogin(
        string provider,
        string? returnUrl = null)
    {
        if (!string.Equals(
                provider,
                GoogleProvider,
                StringComparison.Ordinal))
        {
            return BadRequest("Unsupported authentication provider.");
        }

        var redirectUrl = Url.Action(
            nameof(ExternalLoginCallback),
            "Account",
            new { returnUrl });

        var properties =
            _signInManager.ConfigureExternalAuthenticationProperties(
                GoogleProvider,
                redirectUrl);

        return Challenge(properties, GoogleProvider);
    }

    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> ExternalLoginCallback(
        string? returnUrl = null,
        string? remoteError = null)
    {
        returnUrl ??= Url.Content("~/");

        if (!string.IsNullOrWhiteSpace(remoteError))
        {
            TempData["ErrorMessage"] =
                $"Google authentication failed: {remoteError}";

            return RedirectToAction(nameof(Login));
        }

        var loginInfo = await _signInManager.GetExternalLoginInfoAsync();

        if (loginInfo is null)
        {
            TempData["ErrorMessage"] =
                "Unable to obtain Google login information.";

            return RedirectToAction(nameof(Login));
        }

        var linkedUser = await _userManager.FindByLoginAsync(
            loginInfo.LoginProvider,
            loginInfo.ProviderKey);

        var email = loginInfo.Principal.FindFirstValue(ClaimTypes.Email)
                    ?? linkedUser?.Email;

        if (string.IsNullOrWhiteSpace(email))
        {
            TempData["ErrorMessage"] =
                "Google did not provide an email address.";

            return RedirectToAction(nameof(Login));
        }

        var existingLoginResult =
            await _signInManager.ExternalLoginSignInAsync(
                loginInfo.LoginProvider,
                loginInfo.ProviderKey,
                isPersistent: false,
                bypassTwoFactor: true);

        if (existingLoginResult.Succeeded)
        {
            if (linkedUser is null)
            {
                await _signInManager.SignOutAsync();
                TempData["ErrorMessage"] =
                    "Unable to locate the linked user account.";

                return RedirectToAction(nameof(Login));
            }

            if (!await TrySynchronizeRoleAsync(linkedUser, email))
            {
                await _signInManager.SignOutAsync();
                return RedirectToAction(nameof(Login));
            }

            await _signInManager.RefreshSignInAsync(linkedUser);
            return LocalRedirect(returnUrl);
        }

        if (existingLoginResult.IsLockedOut)
        {
            TempData["ErrorMessage"] =
                "This account is currently locked. Please try again later.";

            return RedirectToAction(nameof(Login));
        }

        if (existingLoginResult.IsNotAllowed)
        {
            TempData["ErrorMessage"] =
                "This account is not allowed to sign in.";

            return RedirectToAction(nameof(Login));
        }

        if (linkedUser is not null)
        {
            TempData["ErrorMessage"] =
                "Unable to sign in with the linked Google account.";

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

            var createResult = await _userManager.CreateAsync(user);

            if (!createResult.Succeeded)
            {
                TempData["ErrorMessage"] = FormatErrors(createResult);
                return RedirectToAction(nameof(Login));
            }
        }

        var userLogins = await _userManager.GetLoginsAsync(user);
        var googleLoginAlreadyExists = userLogins.Any(login =>
            login.LoginProvider == loginInfo.LoginProvider &&
            login.ProviderKey == loginInfo.ProviderKey);

        if (!googleLoginAlreadyExists)
        {
            var addLoginResult =
                await _userManager.AddLoginAsync(user, loginInfo);

            if (!addLoginResult.Succeeded)
            {
                TempData["ErrorMessage"] = FormatErrors(addLoginResult);
                return RedirectToAction(nameof(Login));
            }
        }

        if (!await TrySynchronizeRoleAsync(user, email))
        {
            return RedirectToAction(nameof(Login));
        }

        await _signInManager.SignInAsync(user, isPersistent: false);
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

    private async Task<bool> TrySynchronizeRoleAsync(
        IdentityUser user,
        string email)
    {
        var roleResult = await _userRoleService.SynchronizeAsync(user, email);

        if (roleResult.Succeeded)
        {
            return true;
        }

        TempData["ErrorMessage"] = FormatErrors(roleResult);
        return false;
    }

    private static string FormatErrors(IdentityResult result)
    {
        return string.Join(
            " ",
            result.Errors.Select(error => error.Description));
    }
}
