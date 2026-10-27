using Microsoft.AspNetCore.Identity;

namespace ShopEase.Services.Interfaces;

public interface IUserRoleService
{
    Task<IdentityResult> SynchronizeAsync(
        IdentityUser user,
        string email);
}
