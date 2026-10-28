using Microsoft.AspNetCore.Identity;
using ShopEase.Models;

namespace ShopEase.Services.Interfaces;

public interface IUserRoleService
{
    bool IsAdminEmail(string email);

    Task<IdentityResult> SynchronizeAsync(
        ApplicationUser user,
        string email);
}
