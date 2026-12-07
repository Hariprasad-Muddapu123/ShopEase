using System.Net;
using System.Text;
using System.Text.Json;
using ShopEase.Services;
using ShopEase.Services.Results;

namespace ShopEase.Tests.Services;

public class RemoteWishlistServiceTests
{
    [Fact]
    public async Task AddAsync_ForwardsUserAndProduct()
    {
        var handler = new RecordingHandler(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(
                JsonSerializer.Serialize(OperationResult.Success("added"),
                    new JsonSerializerOptions(JsonSerializerDefaults.Web)),
                Encoding.UTF8,
                "application/json")
        });
        var service = new RemoteWishlistService(new HttpClient(handler)
        {
            BaseAddress = new Uri("http://customer/")
        });

        var result = await service.AddAsync(12, "user-1");

        Assert.True(result.Succeeded);
        Assert.Equal("http://customer/api/customers/user-1/wishlist",
            handler.Request!.RequestUri!.ToString());
        Assert.Contains("\"productId\":12", handler.Body, StringComparison.OrdinalIgnoreCase);
    }

    private sealed class RecordingHandler(HttpResponseMessage response) : HttpMessageHandler
    {
        public HttpRequestMessage? Request { get; private set; }
        public string Body { get; private set; } = string.Empty;

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Request = request;
            Body = request.Content is null
                ? string.Empty
                : await request.Content.ReadAsStringAsync(cancellationToken);
            return response;
        }
    }
}
