using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using ShopEase.Models;
using ShopEase.Services.Interfaces;
using ShopEase.ViewModels;

namespace ShopEase.Controllers;

/// <summary>
/// Handles registration, password and Google sign-in, and sign-out for the storefront.
/// </summary>
public class AccountController( SignInManager<ApplicationUser> signInManager, UserManager<ApplicationUser> userManager, IUserRoleService userRoleService) : Controller
{
    private const string GoogleProvider = "Google";
    private const string InvalidCredentialsMessage =
        "Invalid email or password.";

    private readonly SignInManager<ApplicationUser> _signInManager = signInManager;
    private readonly UserManager<ApplicationUser> _userManager = userManager;
    private readonly IUserRoleService _userRoleService = userRoleService;

    /// <summary>
    /// Opens the password sign-in form.
    /// </summary>
    /// <param name="returnUrl">The local page to open after sign-in.</param>
    /// <returns>The sign-in form, or a redirect home if the shopper is already signed in.</returns>
    [HttpGet]
    [AllowAnonymous]
    public IActionResult Login(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectToAction("Index", "Home");
        }

        return View(new LoginViewModel
        {
            ReturnUrl = GetSafeReturnUrl(returnUrl)
        });
    }

    /// <summary>
    /// Signs the shopper in with their email and password.
    /// </summary>
    /// <param name="model">The email, password, remember-me choice, and return URL from the form.</param>
    /// <returns>A redirect to the local return URL on success, or the sign-in form with an error.</returns>
    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginViewModel model)
    {
        model.ReturnUrl = GetSafeReturnUrl(model.ReturnUrl);

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var email = model.Email.Trim();
        var user = await _userManager.FindByEmailAsync(email);

        if (user is null)
        {
            ModelState.AddModelError(string.Empty, InvalidCredentialsMessage);
            return View(model);
        }

        var result = await _signInManager.PasswordSignInAsync( user, model.Password, model.RememberMe, lockoutOnFailure: true);

        if (result.Succeeded)
        {
            return LocalRedirect(model.ReturnUrl);
        }

        if (result.IsLockedOut)
        {
            ModelState.AddModelError( string.Empty, "Your account is temporarily locked. Please try again later.");
            return View(model);
        }

        ModelState.AddModelError(string.Empty, InvalidCredentialsMessage);
        return View(model);
    }

    /// <summary>
    /// Opens the form for creating a customer account.
    /// </summary>
    /// <param name="returnUrl">The local page to open after registration.</param>
    /// <returns>The registration form, or a redirect home if the shopper is already signed in.</returns>
    [HttpGet]
    [AllowAnonymous]
    public IActionResult Register(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectToAction("Index", "Home");
        }

        return View(new RegisterViewModel
        {
            ReturnUrl = GetSafeReturnUrl(returnUrl)
        });
    }

    /// <summary>
    /// Creates a customer account and signs the new customer in.
    /// </summary>
    /// <param name="model">The name, email, password details, and return URL from the form.</param>
    /// <returns>A redirect to the local return URL on success, or the registration form with errors.</returns>
    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(RegisterViewModel model)
    {
        model.ReturnUrl = GetSafeReturnUrl(model.ReturnUrl);

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var email = model.Email.Trim();

        if (_userRoleService.IsAdminEmail(email))
        {
            ModelState.AddModelError( nameof(model.Email), "Administrator accounts must use Google sign-in.");
            return View(model);
        }

        if (await _userManager.FindByEmailAsync(email) is not null)
        {
            ModelState.AddModelError( nameof(model.Email), "An account with this email already exists.");
            return View(model);
        }

        var user = new ApplicationUser
        {
            FullName = model.FullName.Trim(),
            UserName = email,
            Email = email,
            EmailConfirmed = false
        };

        var createResult = await _userManager.CreateAsync( user, model.Password);

        if (!createResult.Succeeded)
        {
            AddIdentityErrors(createResult);
            return View(model);
        }

        var roleResult = await _userManager.AddToRoleAsync(user, "Customer");

        if (!roleResult.Succeeded)
        {
            await _userManager.DeleteAsync(user);
            AddIdentityErrors(roleResult);
            return View(model);
        }

        await _signInManager.SignInAsync(user, isPersistent: false);
        return LocalRedirect(model.ReturnUrl);
    }

    /// <summary>
    /// Starts sign-in with Google.
    /// </summary>
    /// <param name="provider">The requested sign-in provider.</param>
    /// <param name="returnUrl">The local page to open after sign-in.</param>
    /// <returns>A Google sign-in challenge, or HTTP 400 if the provider is unsupported.</returns>
    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public IActionResult ExternalLogin( string provider, string? returnUrl = null)
    {
        if (!string.Equals( provider, GoogleProvider, StringComparison.Ordinal))
        {
            return BadRequest("Unsupported authentication provider.");
        }

        var redirectUrl = Url.Action( nameof(ExternalLoginCallback), "Account", new { returnUrl = GetSafeReturnUrl(returnUrl) });

        var properties = _signInManager.ConfigureExternalAuthenticationProperties( GoogleProvider, redirectUrl);

        return Challenge(properties, GoogleProvider);
    }

    /// <summary>
    /// Completes Google sign-in, creating or linking a local account when needed.
    /// </summary>
    /// <param name="returnUrl">The local page to open after sign-in.</param>
    /// <param name="remoteError">The error reported by the external provider, if any.</param>
    /// <returns>A redirect to the local return URL on success, or back to sign-in if authentication fails.</returns>
    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> ExternalLoginCallback( string? returnUrl = null, string? remoteError = null)
    {
        returnUrl = GetSafeReturnUrl(returnUrl);

        if (!string.IsNullOrWhiteSpace(remoteError))
        {
            TempData["ErrorMessage"] = "Google authentication failed. Please try again.";

            return RedirectToAction(nameof(Login));
        }

        var loginInfo = await _signInManager.GetExternalLoginInfoAsync();

        if (loginInfo is null)
        {
            TempData["ErrorMessage"] = "Unable to obtain Google login information.";

            return RedirectToAction(nameof(Login));
        }

        var linkedUser = await _userManager.FindByLoginAsync( loginInfo.LoginProvider, loginInfo.ProviderKey);

        var email = loginInfo.Principal.FindFirstValue(ClaimTypes.Email) ?? linkedUser?.Email;

        if (string.IsNullOrWhiteSpace(email))
        {
            TempData["ErrorMessage"] = "Google did not provide an email address.";

            return RedirectToAction(nameof(Login));
        }

        var existingLoginResult =
            await _signInManager.ExternalLoginSignInAsync( loginInfo.LoginProvider, loginInfo.ProviderKey, isPersistent: false, bypassTwoFactor: false);

        if (existingLoginResult.Succeeded)
        {
            if (linkedUser is null)
            {
                await _signInManager.SignOutAsync();
                TempData["ErrorMessage"] = "Unable to locate the linked user account.";

                return RedirectToAction(nameof(Login));
            }

            if (!await TrySetFullNameAsync( linkedUser, GetExternalFullName(loginInfo.Principal, email)) || !await TrySynchronizeRoleAsync(linkedUser, email))
            {
                await _signInManager.SignOutAsync();
                return RedirectToAction(nameof(Login));
            }

            await _signInManager.RefreshSignInAsync(linkedUser);
            return LocalRedirect(returnUrl);
        }

        if (existingLoginResult.IsLockedOut)
        {
            TempData["ErrorMessage"] = "This account is currently locked. Please try again later.";

            return RedirectToAction(nameof(Login));
        }

        if (existingLoginResult.IsNotAllowed)
        {
            TempData["ErrorMessage"] = "This account is not allowed to sign in.";

            return RedirectToAction(nameof(Login));
        }

        if (linkedUser is not null)
        {
            TempData["ErrorMessage"] = "Unable to sign in with the linked Google account.";

            return RedirectToAction(nameof(Login));
        }

        var user = await _userManager.FindByEmailAsync(email);

        if (user is null)
        {
            user = new ApplicationUser
            {
                FullName = GetExternalFullName(loginInfo.Principal, email),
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
        else if (!await TrySetFullNameAsync( user, GetExternalFullName(loginInfo.Principal, email)))
        {
            return RedirectToAction(nameof(Login));
        }

        var userLogins = await _userManager.GetLoginsAsync(user);
        var googleLoginAlreadyExists = userLogins.Any(login =>
            login.LoginProvider == loginInfo.LoginProvider &&
            login.ProviderKey == loginInfo.ProviderKey);

        if (!googleLoginAlreadyExists)
        {
            var addLoginResult = await _userManager.AddLoginAsync(user, loginInfo);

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

    /// <summary>
    /// Ends the shopper's sign-in session.
    /// </summary>
    /// <returns>A redirect to the home page.</returns>
    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await _signInManager.SignOutAsync();
        return RedirectToAction("Index", "Home");
    }

    /// <summary>
    /// Explains that the current account cannot access the requested page.
    /// </summary>
    /// <returns>The access-denied page.</returns>
    [HttpGet]
    public IActionResult AccessDenied()
    {
        return View();
    }

    private async Task<bool> TrySynchronizeRoleAsync( ApplicationUser user, string email)
    {
        var roleResult = await _userRoleService.SynchronizeAsync(user, email);

        if (roleResult.Succeeded)
        {
            return true;
        }

        TempData["ErrorMessage"] = FormatErrors(roleResult);
        return false;
    }

    private async Task<bool> TrySetFullNameAsync( ApplicationUser user, string fullName)
    {
        if (!string.IsNullOrWhiteSpace(user.FullName))
        {
            return true;
        }

        user.FullName = fullName;
        var result = await _userManager.UpdateAsync(user);

        if (result.Succeeded)
        {
            return true;
        }

        TempData["ErrorMessage"] = FormatErrors(result);
        return false;
    }

    private string GetSafeReturnUrl(string? returnUrl)
    {
        return !string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl) ? returnUrl : Url.Content("~/");
    }

    private void AddIdentityErrors(IdentityResult result)
    {
        foreach (var error in result.Errors)
        {
            ModelState.AddModelError(string.Empty, error.Description);
        }
    }

    private static string GetExternalFullName( ClaimsPrincipal principal, string email)
    {
        var fullName = principal.FindFirstValue(ClaimTypes.Name)?.Trim();

        if (string.IsNullOrWhiteSpace(fullName))
        {
            fullName = email.Split('@')[0];
        }

        return fullName.Length <= 100 ? fullName : fullName[..100];
    }

    private static string FormatErrors(IdentityResult result)
    {
        return string.Join( " ", result.Errors.Select(error => error.Description));
    }
}
