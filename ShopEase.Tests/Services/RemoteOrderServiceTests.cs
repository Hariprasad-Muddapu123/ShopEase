using System.Net;
using System.Text;
using System.Text.Json;
using ShopEase.Models;
using ShopEase.Services;
using ShopEase.Services.Results;
using ShopEase.ViewModels;

namespace ShopEase.Tests.Services;

public class RemoteOrderServiceTests
{
    [Fact]
    public async Task PlaceOrderAsync_ForwardsUserCheckoutAndCart()
    {
        var handler = new RecordingHandler(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = JsonContent(PlaceOrderResult.Success(42))
        });
        var service = new RemoteOrderService(new HttpClient(handler)
        {
            BaseAddress = new Uri("http://ordering/")
        });

        var result = await service.PlaceOrderAsync(
            "user-7",
            new CheckoutViewModel { CustomerName = "Customer" },
            [new CartItem { ProductId = 3, Quantity = 2, Price = 25m }]);

        Assert.True(result.Succeeded);
        Assert.Equal(42, result.OrderId);
        Assert.Equal(HttpMethod.Post, handler.Request!.Method);
        Assert.Equal("http://ordering/api/orders", handler.Request.RequestUri!.ToString());
        Assert.Contains("user-7", handler.Body);
        Assert.Contains("\"productId\":3", handler.Body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task GetOrderAsync_ReturnsNullForMissingOwnedOrder()
    {
        var handler = new RecordingHandler(new HttpResponseMessage(HttpStatusCode.NotFound));
        var service = new RemoteOrderService(new HttpClient(handler)
        {
            BaseAddress = new Uri("http://ordering/")
        });

        var order = await service.GetOrderAsync(9, "user one", false);

        Assert.Null(order);
        Assert.Equal(
            "http://ordering/api/orders/9?userId=user%20one",
            handler.Request!.RequestUri!.OriginalString);
    }

    private static StringContent JsonContent<T>(T value) => new(
        JsonSerializer.Serialize(value, new JsonSerializerOptions(JsonSerializerDefaults.Web)),
        Encoding.UTF8,
        "application/json");

    private sealed class RecordingHandler(HttpResponseMessage response)
        : HttpMessageHandler
    {
        public HttpRequestMessage? Request { get; private set; }
        public string Body { get; private set; } = string.Empty;

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Request = request;
            if (request.Content is not null)
            {
                Body = await request.Content.ReadAsStringAsync(cancellationToken);
            }
            return response;
        }
    }
}
