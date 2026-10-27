using Microsoft.AspNetCore.Identity;
using ShopEase.Services.Interfaces;

namespace ShopEase.Services;

public class UserRoleService(
    UserManager<IdentityUser> userManager,
    IConfiguration configuration) : IUserRoleService
{
    private const string AdminRole = "Admin";
    private const string CustomerRole = "Customer";

    private readonly UserManager<IdentityUser> _userManager = userManager;
    private readonly IConfiguration _configuration = configuration;

    public async Task<IdentityResult> SynchronizeAsync(
        IdentityUser user,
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

        var normalizedEmail = email.Trim();
        var adminEmails = _configuration
            .GetSection("AdminUser:Emails")
            .Get<string[]>() ?? [];

        var shouldBeAdmin = adminEmails.Any(adminEmail =>
            !string.IsNullOrWhiteSpace(adminEmail) &&
            string.Equals(
                normalizedEmail,
                adminEmail.Trim(),
                StringComparison.OrdinalIgnoreCase));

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
}
