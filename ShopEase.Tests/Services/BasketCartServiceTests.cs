using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using ShopEase.Models;
using ShopEase.Services;
using ShopEase.Services.Results;

namespace ShopEase.Tests.Services;

public class BasketCartServiceTests
{
    [Fact]
    public async Task GetItemsAsync_UsesBasketIdStoredInSession()
    {
        HttpRequestMessage? capturedRequest = null;
        var service = CreateService(request =>
        {
            capturedRequest = request;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new[]
                {
                    new CartItem
                    {
                        ProductId = 12,
                        ProductName = "Backpack",
                        Price = 1499m,
                        Quantity = 1
                    }
                })
            };
        });

        var items = await service.GetItemsAsync();

        Assert.Single(items);
        Assert.Equal(
            "/api/baskets/test-basket",
            capturedRequest?.RequestUri?.AbsolutePath);
    }

    [Fact]
    public async Task AddAsync_ReturnsBasketOperationResult()
    {
        var service = CreateService(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = JsonContent.Create(
                CartOperationResult.Success("Product added to cart."))
        });

        var result = await service.AddAsync(12, 2);

        Assert.True(result.Succeeded);
        Assert.Equal("Product added to cart.", result.Message);
    }

    [Fact]
    public async Task GetItemsAsync_ImportsLegacySessionCartOnce()
    {
        var legacyItems = new List<CartItem>
        {
            new()
            {
                ProductId = 4,
                ProductName = "Running Shoes",
                Price = 2499m,
                Quantity = 1
            }
        };
        var service = CreateService(
            request => request.Method == HttpMethod.Get
                ? new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(Array.Empty<CartItem>())
                }
                : new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(legacyItems)
                },
            session => session.SetString(
                "ShoppingCart",
                JsonSerializer.Serialize(legacyItems)));

        var items = await service.GetItemsAsync();

        Assert.Single(items);
        Assert.Equal(4, items[0].ProductId);
    }

    private static BasketCartService CreateService(
        Func<HttpRequestMessage, HttpResponseMessage> responseFactory,
        Action<ISession>? configureSession = null)
    {
        var session = new TestSession();
        session.SetString("BasketId", "test-basket");
        configureSession?.Invoke(session);
        var context = new DefaultHttpContext();
        context.Features.Set<ISessionFeature>(new TestSessionFeature
        {
            Session = session
        });
        var accessor = new HttpContextAccessor { HttpContext = context };
        var client = new HttpClient(new StubHttpMessageHandler(responseFactory))
        {
            BaseAddress = new Uri("http://basket.test")
        };

        return new BasketCartService(accessor, client);
    }

    private sealed class TestSessionFeature : ISessionFeature
    {
        public ISession Session { get; set; } = null!;
    }

    private sealed class TestSession : ISession
    {
        private readonly Dictionary<string, byte[]> _values = [];

        public bool IsAvailable => true;

        public string Id { get; } = Guid.NewGuid().ToString("N");

        public IEnumerable<string> Keys => _values.Keys;

        public void Clear() => _values.Clear();

        public Task CommitAsync(CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task LoadAsync(CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public void Remove(string key) => _values.Remove(key);

        public void Set(string key, byte[] value) => _values[key] = value;

        public bool TryGetValue(string key, out byte[] value) =>
            _values.TryGetValue(key, out value!);
    }

    private sealed class StubHttpMessageHandler(
        Func<HttpRequestMessage, HttpResponseMessage> responseFactory)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            Task.FromResult(responseFactory(request));
    }
}
