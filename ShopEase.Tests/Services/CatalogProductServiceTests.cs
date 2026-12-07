using System.Net;
using System.Net.Http.Json;
using ShopEase.Models;
using ShopEase.Services;

namespace ShopEase.Tests.Services;

public class CatalogProductServiceTests
{
    [Fact]
    public async Task GetFeaturedAsync_ReturnsProductsFromCatalogApi()
    {
        HttpRequestMessage? capturedRequest = null;
        var handler = new StubHttpMessageHandler(request =>
        {
            capturedRequest = request;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new[]
                {
                    new Product
                    {
                        Id = 42,
                        Name = "Headphones",
                        Category = "Electronics",
                        Price = 2999m,
                        StockQuantity = 5,
                        IsActive = true
                    }
                })
            };
        });
        var service = CreateService(handler);

        var products = await service.GetFeaturedAsync(4);

        Assert.Single(products);
        Assert.Equal(42, products[0].Id);
        Assert.Equal("/api/products/featured?count=4", capturedRequest?.RequestUri?.PathAndQuery);
    }

    [Fact]
    public async Task GetActiveByIdAsync_ReturnsNullWhenCatalogReturnsNotFound()
    {
        var service = CreateService(new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.NotFound)));

        var product = await service.GetActiveByIdAsync(999);

        Assert.Null(product);
    }

    [Fact]
    public async Task UpdateAsync_ReturnsFalseWhenProductDoesNotExist()
    {
        var service = CreateService(new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.NotFound)));

        var updated = await service.UpdateAsync(999, new Product());

        Assert.False(updated);
    }

    private static CatalogProductService CreateService(HttpMessageHandler handler)
    {
        return new CatalogProductService(new HttpClient(handler)
        {
            BaseAddress = new Uri("http://catalog.test")
        });
    }

    private sealed class StubHttpMessageHandler(
        Func<HttpRequestMessage, HttpResponseMessage> responseFactory)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            return Task.FromResult(responseFactory(request));
        }
    }
}
