extern alias basketservice;
extern alias catalogservice;
extern alias customerservice;
extern alias orderingservice;

using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ShopEase.Models;
using ShopEase.Services;
using ShopEase.Services.Interfaces;
using ShopEase.Services.Results;

namespace ShopEase.Tests.Integration;

public sealed class MicroservicesCheckoutTests : IDisposable
{
    private const string CustomerName = "Smoke Test Customer";
    private const string Email = "checkout@example.test";
    private const string Address = "12 Smoke Test Lane";
    private const string City = "Hyderabad";
    private const string State = "Telangana";
    private const string PostalCode = "500001";
    private const string Phone = "9999999999";
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("shopease-smoke-");
    private readonly string _apiKey = Guid.NewGuid().ToString("N");

    [Fact]
    public async Task Checkout_UsesServiceDatabases_AndCancellationRestoresStock()
    {
        var legacy = ConnectionString("storefront");
        await using var catalog = await StartAsync<catalogservice::Program>(new()
        {
            ["ConnectionStrings__CatalogConnection"] = ConnectionString("catalog"),
            ["ConnectionStrings__LegacyCatalogConnection"] = legacy,
            ["CatalogApi__ApiKey"] = _apiKey
        });
        await using var basket = await StartAsync<basketservice::Program>(new()
        {
            ["BasketStorage__Provider"] = "Memory",
            ["BasketApi__ApiKey"] = _apiKey,
            ["Services__Catalog__BaseUrl"] = catalog.Address.AbsoluteUri,
            ["Services__Catalog__ApiKey"] = _apiKey
        });
        await using var ordering = await StartAsync<orderingservice::Program>(new()
        {
            ["ConnectionStrings__OrderingConnection"] = ConnectionString("ordering"),
            ["ConnectionStrings__LegacyOrderingConnection"] = legacy,
            ["OrderingApi__ApiKey"] = _apiKey,
            ["Services__Catalog__BaseUrl"] = catalog.Address.AbsoluteUri,
            ["Services__Catalog__ApiKey"] = _apiKey
        });
        await using var customer = await StartAsync<customerservice::Program>(new()
        {
            ["ConnectionStrings__CustomerConnection"] = ConnectionString("customer"),
            ["ConnectionStrings__LegacyCustomerConnection"] = legacy,
            ["CustomerApi__ApiKey"] = _apiKey,
            ["Services__Catalog__BaseUrl"] = catalog.Address.AbsoluteUri,
            ["Services__Catalog__ApiKey"] = _apiKey
        });

        var settings = new Dictionary<string, string?>
        {
            [HostDefaults.EnvironmentKey] = "SmokeTest",
            ["ConnectionStrings:DefaultConnection"] = legacy,
            ["Authentication:Google:ClientId"] = "smoke-test",
            ["Authentication:Google:ClientSecret"] = "smoke-test"
        };
        ConfigureRemoteService(settings, "Catalog", catalog.Address);
        ConfigureRemoteService(settings, "Basket", basket.Address);
        ConfigureRemoteService(settings, "Ordering", ordering.Address);
        ConfigureRemoteService(settings, "Customer", customer.Address);
        await using var storefront = new StorefrontFactory(settings, _directory.FullName);
        using var browser = storefront.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false
        });
        browser.Timeout = TimeSpan.FromSeconds(20);
        using var serviceClient = new HttpClient(new HttpClientHandler { UseProxy = false })
        {
            Timeout = TimeSpan.FromSeconds(20)
        };
        serviceClient.DefaultRequestHeaders.Add("X-Internal-Api-Key", _apiKey);
        foreach (var service in new[] { catalog, basket, ordering, customer })
        {
            using var health = await serviceClient.GetAsync(new Uri(service.Address, "health"));
            Assert.Equal(HttpStatusCode.OK, health.StatusCode);
        }

        var products = await serviceClient.GetFromJsonAsync<List<Product>>(
            new Uri(catalog.Address, "api/products/"));
        var product = Assert.IsType<List<Product>>(products).First(item => item.StockQuantity >= 2);
        var productPage = $"/Products/Details/{product.Id}";
        Assert.Contains(product.Name, await browser.GetStringAsync(productPage));

        const string password = "SmokeTest!Password19";
        await SubmitAsync(browser, "/Account/Register", "/Account/Register", new()
        {
            ["FullName"] = CustomerName,
            ["Email"] = Email,
            ["Password"] = password,
            ["ConfirmPassword"] = password,
            ["ReturnUrl"] = "/Profile"
        });
        Assert.Contains(CustomerName, await browser.GetStringAsync("/Profile"));
        await SubmitAsync(browser, "/Profile/CreateAddress", "/Profile/CreateAddress", new()
        {
            ["Label"] = "Home",
            ["RecipientName"] = CustomerName,
            ["Phone"] = Phone,
            ["AddressLine"] = Address,
            ["City"] = City,
            ["State"] = State,
            ["PostalCode"] = PostalCode,
            ["IsDefault"] = "true"
        });
        await SubmitAsync(browser, productPage, "/Wishlist/Add", new()
        {
            ["productId"] = product.Id.ToString(CultureInfo.InvariantCulture),
            ["returnUrl"] = productPage
        });
        Assert.Contains(product.Name, await browser.GetStringAsync("/Wishlist"));

        var firstOrderId = await CheckoutAsync(browser, product, simulateServiceFailures: true);
        Assert.Equal(product.StockQuantity - 1, await GetStockAsync(serviceClient, catalog.Address, product.Id));
        Assert.DoesNotContain(product.Name, await browser.GetStringAsync("/Cart"));
        Assert.Contains($"#{firstOrderId:D6}", await browser.GetStringAsync("/Orders"));

        var reviewPage = $"/Reviews/Create?productId={product.Id}";
        using (var beforeDelivery = await browser.GetAsync(reviewPage))
        {
            Assert.Equal(HttpStatusCode.Redirect, beforeDelivery.StatusCode);
            Assert.Equal("/Orders", beforeDelivery.Headers.Location?.OriginalString);
        }

        foreach (var status in new[] { OrderStatuses.Processing, OrderStatuses.Shipped, OrderStatuses.Delivered })
        {
            await ChangeStatusAsync(serviceClient, ordering.Address, firstOrderId, status);
        }

        const string comment = "Confirmed purchase after delivery.";
        await SubmitAsync(browser, reviewPage, "/Reviews/Save", new()
        {
            ["productId"] = product.Id.ToString(CultureInfo.InvariantCulture),
            ["Review.Rating"] = "5",
            ["Review.Comment"] = comment,
            ["returnUrl"] = productPage
        });
        Assert.Contains(comment, await browser.GetStringAsync(productPage));

        var cancelledOrderId = await CheckoutAsync(browser, product);
        Assert.NotEqual(firstOrderId, cancelledOrderId);
        Assert.Equal(product.StockQuantity - 2, await GetStockAsync(serviceClient, catalog.Address, product.Id));
        await ChangeStatusAsync(serviceClient, ordering.Address, cancelledOrderId, OrderStatuses.Cancelled);
        Assert.Equal(product.StockQuantity - 1, await GetStockAsync(serviceClient, catalog.Address, product.Id));

        Assert.Equal(2, await CountAsync("ordering", "Orders"));
        Assert.Equal(1, await CountAsync("customer", "SavedAddresses"));
        Assert.Equal(1, await CountAsync("customer", "WishlistItems"));
        Assert.Equal(0, await CountAsync("storefront", "Orders"));
        Assert.Equal(0, await CountAsync("storefront", "SavedAddresses"));
        Assert.Equal(0, await CountAsync("storefront", "Products"));
        Assert.Equal(1, await CountAsync("storefront", "ProductReviews"));
    }

    public void Dispose() => _directory.Delete(recursive: true);

    private Task<TestApplication> StartAsync<TProgram>(Dictionary<string, string> settings) =>
        TestApplication.StartAsync<TProgram>(_directory.FullName, settings);

    private void ConfigureRemoteService(Dictionary<string, string?> settings, string service, Uri baseUrl)
    {
        settings[$"Services:{service}:UseRemote"] = "true";
        settings[$"Services:{service}:BaseUrl"] = baseUrl.AbsoluteUri;
        settings[$"Services:{service}:ApiKey"] = _apiKey;
    }

    private static async Task<int> CheckoutAsync(HttpClient browser, Product product, bool simulateServiceFailures = false)
    {
        var productPage = $"/Products/Details/{product.Id}";
        await SubmitAsync(browser, productPage, "/Cart/Add", new()
        {
            ["productId"] = product.Id.ToString(CultureInfo.InvariantCulture),
            ["quantity"] = "1"
        });
        Assert.Contains(product.Name, await browser.GetStringAsync("/Cart"));

        var checkoutForm = await browser.GetStringAsync("/Checkout");
        Assert.Contains(Address, checkoutForm);
        var checkoutId = HiddenValue(checkoutForm, "CheckoutId");
        var fields = new Dictionary<string, string>
        {
            ["CheckoutId"] = checkoutId,
            ["CustomerName"] = CustomerName,
            ["Email"] = Email,
            ["Phone"] = Phone,
            ["Address"] = Address,
            ["City"] = City,
            ["State"] = State,
            ["PostalCode"] = PostalCode
        };

        if (simulateServiceFailures)
        {
            using var uncertain = await PostFormAsync(browser, checkoutForm, "/Checkout", fields);
            Assert.Equal(HttpStatusCode.OK, uncertain.StatusCode);
            checkoutForm = await uncertain.Content.ReadAsStringAsync();
            Assert.Contains("Try again from this form.", checkoutForm);
            Assert.Equal(checkoutId, HiddenValue(checkoutForm, "CheckoutId"));
            Assert.Contains(product.Name, await browser.GetStringAsync("/Cart"));
        }

        var submission = PostFormAsync(browser, checkoutForm, "/Checkout", fields);
        var simultaneous = simulateServiceFailures
            ? null
            : PostFormAsync(browser, checkoutForm, "/Checkout", new(fields));
        using var submitted = await submission;
        using var duplicate = simultaneous is null ? null : await simultaneous;
        var confirmation = RedirectLocation(browser, submitted, "/Checkout");
        if (duplicate is not null)
        {
            Assert.Equal(confirmation, RedirectLocation(browser, duplicate, "/Checkout"));
        }

        Assert.Equal("/Checkout/Confirmation", confirmation.AbsolutePath);
        var id = int.Parse(QueryHelpers.ParseQuery(confirmation.Query)["orderId"].ToString(),
            CultureInfo.InvariantCulture);
        using var confirmationPage = await browser.GetAsync(confirmation);
        Assert.Equal(HttpStatusCode.OK, confirmationPage.StatusCode);
        if (simulateServiceFailures)
        {
            Assert.Contains("Your order was placed. Return to checkout to retry clearing your cart.",
                await confirmationPage.Content.ReadAsStringAsync());
            Assert.Contains(product.Name, await browser.GetStringAsync("/Cart"));
            using var recovered = await PostFormAsync(browser, checkoutForm, "/Checkout", fields);
            Assert.Equal(confirmation, RedirectLocation(browser, recovered, "/Checkout"));
            Assert.DoesNotContain(product.Name, await browser.GetStringAsync("/Cart"));

            using var replay = await PostFormAsync(browser, checkoutForm, "/Checkout", fields);
            Assert.Equal(confirmation, RedirectLocation(browser, replay, "/Checkout"));
        }

        return id;
    }

    private static async Task<Uri> SubmitAsync(HttpClient browser, string page, string action,
        Dictionary<string, string> form)
    {
        var markup = await browser.GetStringAsync(page);
        using var response = await PostFormAsync(browser, markup, action, form);
        return RedirectLocation(browser, response, action);
    }

    private static async Task<HttpResponseMessage> PostFormAsync(HttpClient browser, string markup, string action,
        Dictionary<string, string> form)
    {
        form["__RequestVerificationToken"] = HiddenValue(markup, "__RequestVerificationToken");
        using var content = new FormUrlEncodedContent(form);
        return await browser.PostAsync(action, content);
    }

    private static string HiddenValue(string markup, string name)
    {
        var value = Regex.Match(markup, $"name=\"{Regex.Escape(name)}\"[^>]*value=\"([^\"]+)\"");
        Assert.True(value.Success, $"Could not find the {name} form field.");
        return WebUtility.HtmlDecode(value.Groups[1].Value);
    }

    private static Uri RedirectLocation(HttpClient browser, HttpResponseMessage response, string action)
    {
        Assert.True(response.StatusCode == HttpStatusCode.Redirect, $"{action} returned {response.StatusCode}.");
        Assert.NotNull(response.Headers.Location);
        return new Uri(browser.BaseAddress!, response.Headers.Location);
    }

    private static async Task<int> GetStockAsync(HttpClient client, Uri catalog, int productId)
    {
        var product = await client.GetFromJsonAsync<Product>(new Uri(catalog, $"api/products/{productId}"));
        return Assert.IsType<Product>(product).StockQuantity;
    }

    private static async Task ChangeStatusAsync(HttpClient client, Uri ordering, int orderId, string status)
    {
        using var response = await client.PutAsJsonAsync(
            new Uri(ordering, $"api/orders/{orderId}/status"), new { status });
        response.EnsureSuccessStatusCode();
        var result = Assert.IsType<UpdateOrderStatusResult>(
            await response.Content.ReadFromJsonAsync<UpdateOrderStatusResult>());
        Assert.True(result.Succeeded, result.ErrorMessage);
    }

    private string ConnectionString(string database, SqliteOpenMode mode = SqliteOpenMode.ReadWriteCreate) =>
        new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(_directory.FullName, database + ".db"),
            Mode = mode,
            Pooling = false
        }.ConnectionString;

    private async Task<long> CountAsync(string database, string table)
    {
        await using var connection = new SqliteConnection(ConnectionString(database, SqliteOpenMode.ReadOnly));
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT COUNT(*) FROM {table}";
        return Assert.IsType<long>(await command.ExecuteScalarAsync());
    }

    private sealed class StorefrontFactory(Dictionary<string, string?> settings, string contentRoot)
        : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseContentRoot(contentRoot);
            builder.ConfigureTestServices(services =>
            {
                services.AddHttpClient<IOrderService, RemoteOrderService>()
                    .AddHttpMessageHandler(() => new LoseFirstCheckoutResponse());
                services.AddHttpClient<ICartService, BasketCartService>()
                    .AddHttpMessageHandler(() => new FailFirstCartClear());
            });
        }

        protected override IHost CreateHost(IHostBuilder builder)
        {
            // The entry point reads feature flags before configuring its services.
            builder.ConfigureHostConfiguration(config => config.AddInMemoryCollection(settings));
            return base.CreateHost(builder);
        }
    }

    private sealed class LoseFirstCheckoutResponse : DelegatingHandler
    {
        private int _responseLost;

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = await base.SendAsync(request, cancellationToken);
            if (request.Method == HttpMethod.Post && response.IsSuccessStatusCode &&
                Interlocked.Exchange(ref _responseLost, 1) == 0)
            {
                response.Dispose();
                throw new HttpRequestException("Simulated loss of the first Ordering response.");
            }

            return response;
        }
    }

    private sealed class FailFirstCartClear : DelegatingHandler
    {
        private int _clearFailed;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Method == HttpMethod.Delete && Interlocked.Exchange(ref _clearFailed, 1) == 0)
            {
                throw new HttpRequestException("Simulated Basket outage while clearing the cart.");
            }

            return base.SendAsync(request, cancellationToken);
        }
    }
}
