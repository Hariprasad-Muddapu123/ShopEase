using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ShopEase.Data;
using ShopEase.Models;
using ShopEase.Services;

namespace ShopEase.Tests.Services;

public class UserRoleServiceTests
{
    [Fact]
    public async Task SynchronizeAsync_PromotesConfiguredAdminAndRemovesCustomerRole()
    {
        await using var provider = CreateProvider("admin@example.com");
        var userManager = provider.GetRequiredService<UserManager<ApplicationUser>>();
        await CreateRolesAsync(provider);

        var user = new ApplicationUser
        {
            FullName = "Admin User",
            UserName = "admin@example.com",
            Email = "admin@example.com"
        };

        Assert.True((await userManager.CreateAsync(user)).Succeeded);
        Assert.True((await userManager.AddToRoleAsync(user, "Customer")).Succeeded);

        var service = new UserRoleService(
            userManager,
            provider.GetRequiredService<IConfiguration>());

        var result = await service.SynchronizeAsync(
            user,
            "ADMIN@example.com");

        Assert.True(result.Succeeded);
        Assert.True(await userManager.IsInRoleAsync(user, "Admin"));
        Assert.False(await userManager.IsInRoleAsync(user, "Customer"));
    }

    [Fact]
    public async Task SynchronizeAsync_DemotesStaleAdminAndAddsCustomerRole()
    {
        await using var provider = CreateProvider("new-admin@example.com");
        var userManager = provider.GetRequiredService<UserManager<ApplicationUser>>();
        await CreateRolesAsync(provider);

        var user = new ApplicationUser
        {
            FullName = "Former Admin",
            UserName = "former-admin@example.com",
            Email = "former-admin@example.com"
        };

        Assert.True((await userManager.CreateAsync(user)).Succeeded);
        Assert.True((await userManager.AddToRoleAsync(user, "Admin")).Succeeded);

        var service = new UserRoleService(
            userManager,
            provider.GetRequiredService<IConfiguration>());

        var result = await service.SynchronizeAsync(
            user,
            user.Email!);

        Assert.True(result.Succeeded);
        Assert.False(await userManager.IsInRoleAsync(user, "Admin"));
        Assert.True(await userManager.IsInRoleAsync(user, "Customer"));
    }

    [Fact]
    public async Task SynchronizeAsync_RecognizesAnyConfiguredAdminEmail()
    {
        await using var provider = CreateProvider(
            "first-admin@example.com",
            "second-admin@example.com");
        var userManager = provider.GetRequiredService<UserManager<ApplicationUser>>();
        await CreateRolesAsync(provider);

        var user = new ApplicationUser
        {
            FullName = "Second Admin",
            UserName = "second-admin@example.com",
            Email = "second-admin@example.com"
        };

        Assert.True((await userManager.CreateAsync(user)).Succeeded);

        var service = new UserRoleService(
            userManager,
            provider.GetRequiredService<IConfiguration>());

        var result = await service.SynchronizeAsync(user, user.Email!);

        Assert.True(result.Succeeded);
        Assert.True(await userManager.IsInRoleAsync(user, "Admin"));
        Assert.False(await userManager.IsInRoleAsync(user, "Customer"));
    }

    private static ServiceProvider CreateProvider(params string[] adminEmails)
    {
        var adminSettings = adminEmails
            .Select((adminEmail, index) => new KeyValuePair<string, string?>(
                $"AdminUser:Emails:{index}",
                adminEmail))
            .ToDictionary(
                setting => setting.Key,
                setting => setting.Value);

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(adminSettings)
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddDbContext<ApplicationDbContext>(options =>
            options.UseInMemoryDatabase(Guid.NewGuid().ToString()));
        services
            .AddIdentityCore<ApplicationUser>()
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<ApplicationDbContext>();

        return services.BuildServiceProvider();
    }

    private static async Task CreateRolesAsync(IServiceProvider provider)
    {
        var roleManager = provider.GetRequiredService<RoleManager<IdentityRole>>();
        Assert.True((await roleManager.CreateAsync(
            new IdentityRole("Admin"))).Succeeded);
        Assert.True((await roleManager.CreateAsync(
            new IdentityRole("Customer"))).Succeeded);
    }
}
