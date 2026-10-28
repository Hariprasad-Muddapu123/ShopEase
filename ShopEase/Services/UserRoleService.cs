using Microsoft.AspNetCore.Identity;
using ShopEase.Models;
using ShopEase.Services.Interfaces;

namespace ShopEase.Services;

public class UserRoleService(
    UserManager<ApplicationUser> userManager,
    IConfiguration configuration) : IUserRoleService
{
    private const string AdminRole = "Admin";
    private const string CustomerRole = "Customer";

    private readonly UserManager<ApplicationUser> _userManager = userManager;
    private readonly IConfiguration _configuration = configuration;

    public async Task<IdentityResult> SynchronizeAsync(
        ApplicationUser user,
        string email)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return IdentityResult.Failed(new IdentityError
            {
                Code = "MissingEmail",
                Description = "An email address is required to assign a role."
            });
        }

        var shouldBeAdmin = IsAdminEmail(email);
        var requiredRole = shouldBeAdmin ? AdminRole : CustomerRole;
        var obsoleteRole = shouldBeAdmin ? CustomerRole : AdminRole;

        if (!await _userManager.IsInRoleAsync(user, requiredRole))
        {
            var addResult = await _userManager.AddToRoleAsync(
                user,
                requiredRole);

            if (!addResult.Succeeded)
            {
                return addResult;
            }
        }

        if (await _userManager.IsInRoleAsync(user, obsoleteRole))
        {
            var removeResult = await _userManager.RemoveFromRoleAsync(
                user,
                obsoleteRole);

            if (!removeResult.Succeeded)
            {
                return removeResult;
            }
        }

        return IdentityResult.Success;
    }

    public bool IsAdminEmail(string email)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return false;
        }

        var normalizedEmail = email.Trim();
        var adminEmails = _configuration
            .GetSection("AdminUser:Emails")
            .Get<string[]>() ?? [];

        return adminEmails.Any(adminEmail =>
            !string.IsNullOrWhiteSpace(adminEmail) &&
            string.Equals(
                normalizedEmail,
                adminEmail.Trim(),
                StringComparison.OrdinalIgnoreCase));
    }
}
