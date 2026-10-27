using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using ShopEase.Data;
using ShopEase.Models;

namespace ShopEase.Tests.Controllers;

public class AuthenticationFlowTests :
    IClassFixture<ShopEaseWebApplicationFactory>
{
    private const string ValidPassword = "Valid1!Password";
    private readonly ShopEaseWebApplicationFactory _factory;

    public AuthenticationFlowTests(ShopEaseWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Register_InvalidInput_ShowsValidationMessages()
    {
        using var client = CreateClient();
        var token = await GetAntiforgeryTokenAsync(client, "/Account/Register");

        var response = await client.PostAsync(
            "/Account/Register",
            CreateForm(
                token,
                ("FullName", "A"),
                ("Email", "not-an-email"),
                ("Password", "short"),
                ("ConfirmPassword", "different"),
                ("ReturnUrl", "/")));

        var content = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Enter a valid email address.", content);
        Assert.Contains("Password must be at least 8 characters.", content);
        Assert.Contains(
            "Password and confirmation password do not match.",
            content);
    }

    [Fact]
    public async Task Register_ValidInput_CreatesCustomerAccount()
    {
        var email = $"register-{Guid.NewGuid():N}@example.com";
        using var client = CreateClient();
        var token = await GetAntiforgeryTokenAsync(client, "/Account/Register");

        var response = await client.PostAsync(
            "/Account/Register",
            CreateForm(
                token,
                ("FullName", "Registered Customer"),
                ("Email", email),
                ("Password", ValidPassword),
                ("ConfirmPassword", ValidPassword),
                ("ReturnUrl", "/")));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var userManager =
            scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await userManager.FindByEmailAsync(email);

        Assert.NotNull(user);
        Assert.Equal("Registered Customer", user.FullName);
        Assert.True(await userManager.IsInRoleAsync(user, "Customer"));
        Assert.False(await userManager.IsInRoleAsync(user, "Admin"));
    }

    [Fact]
    public async Task Register_ConfiguredAdminEmail_RequiresGoogleSignIn()
    {
        const string email = "test-admin@example.com";
        using var client = CreateClient();
        var token = await GetAntiforgeryTokenAsync(client, "/Account/Register");

        var response = await client.PostAsync(
            "/Account/Register",
            CreateForm(
                token,
                ("FullName", "Test Admin"),
                ("Email", email),
                ("Password", ValidPassword),
                ("ConfirmPassword", ValidPassword),
                ("ReturnUrl", "/")));

        var content = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(
            "Administrator accounts must use Google sign-in.",
            content);

        using var scope = _factory.Services.CreateScope();
        var userManager =
            scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.Null(await userManager.FindByEmailAsync(email));
    }

    [Fact]
    public async Task Login_ValidCredentials_SignsUserIn()
    {
        var email = $"login-{Guid.NewGuid():N}@example.com";
        await CreateUserAsync(email);

        using var client = CreateClient();
        var token = await GetAntiforgeryTokenAsync(client, "/Account/Login");

        var response = await client.PostAsync(
            "/Account/Login",
            CreateForm(
                token,
                ("Email", email),
                ("Password", ValidPassword),
                ("RememberMe", "false"),
                ("ReturnUrl", "/")));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/", response.Headers.Location?.OriginalString);
        Assert.Contains(
            response.Headers.GetValues("Set-Cookie"),
            value => value.Contains(".AspNetCore.Identity.Application"));
    }

    [Fact]
    public async Task Login_InvalidCredentials_ShowsGenericError()
    {
        var email = $"invalid-{Guid.NewGuid():N}@example.com";
        await CreateUserAsync(email);

        using var client = CreateClient();
        var token = await GetAntiforgeryTokenAsync(client, "/Account/Login");

        var response = await client.PostAsync(
            "/Account/Login",
            CreateForm(
                token,
                ("Email", email),
                ("Password", "Wrong1!Password"),
                ("RememberMe", "false"),
                ("ReturnUrl", "/")));

        var content = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Invalid email or password.", content);
        Assert.DoesNotContain("Wrong1!Password", content);
    }

    [Fact]
    public async Task AdminPage_AnonymousUser_RedirectsToLogin()
    {
        using var client = CreateClient();

        var response = await client.GetAsync("/Admin");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(
            "/Account/Login",
            response.Headers.Location?.AbsolutePath);
        Assert.Contains(
            "ReturnUrl",
            response.Headers.Location?.Query);
    }

    private HttpClient CreateClient()
    {
        return _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost")
        });
    }

    private async Task CreateUserAsync(string email)
    {
        using var scope = _factory.Services.CreateScope();
        var userManager =
            scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        var result = await userManager.CreateAsync(
            new ApplicationUser
            {
                FullName = "Test Customer",
                UserName = email,
                Email = email,
                EmailConfirmed = true
            },
            ValidPassword);

        Assert.True(result.Succeeded, FormatErrors(result));
    }

    private static async Task<string> GetAntiforgeryTokenAsync(
        HttpClient client,
        string path)
    {
        var response = await client.GetAsync(path);
        response.EnsureSuccessStatusCode();

        var content = await response.Content.ReadAsStringAsync();
        var match = Regex.Match(
            content,
            "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"");

        Assert.True(match.Success, "The antiforgery token was not rendered.");
        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }

    private static FormUrlEncodedContent CreateForm(
        string token,
        params (string Key, string Value)[] values)
    {
        var fields = values
            .Select(value =>
                new KeyValuePair<string, string>(value.Key, value.Value))
            .Append(new KeyValuePair<string, string>(
                "__RequestVerificationToken",
                token));

        return new FormUrlEncodedContent(fields);
    }

    private static string FormatErrors(IdentityResult result)
    {
        return string.Join(
            " ",
            result.Errors.Select(error => error.Description));
    }
}

public sealed class ShopEaseWebApplicationFactory :
    WebApplicationFactory<Program>
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");

    public ShopEaseWebApplicationFactory()
    {
        _connection.Open();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureLogging(logging => logging.ClearProviders());

        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Authentication:Google:ClientId"] = "test-client-id",
                ["Authentication:Google:ClientSecret"] = "test-client-secret",
                ["AdminUser:Emails:0"] = "test-admin@example.com"
            });
        });

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<ApplicationDbContext>>();
            services.RemoveAll<ApplicationDbContext>();
            services.AddSingleton(_connection);
            services.AddDbContext<ApplicationDbContext>((provider, options) =>
                options.UseSqlite(
                    provider.GetRequiredService<SqliteConnection>()));
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        if (disposing)
        {
            _connection.Dispose();
        }
    }
}
