extern alias catalogservice;

using System.Net.Http.Json;
using ShopEase.Contracts.Inventory;
using ShopEase.Models;
using ShopEase.Services;

namespace ShopEase.Tests.Integration;

public sealed class CatalogReservationTests : IAsyncLifetime
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("shopease-reservation-");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReserveAsync_WhenCatalogResponseIsLost_ConcurrentRetriesReserveStockOnce(bool waitForTimeout)
    {
        var apiKey = Guid.NewGuid().ToString("N");
        await using var catalog = await TestApplication.StartAsync<catalogservice::Program>(
            _directory.FullName, new()
            {
                ["ConnectionStrings__CatalogConnection"] = $"Data Source={Path.Combine(_directory.FullName, "catalog.db")}",
                ["ConnectionStrings__LegacyCatalogConnection"] = $"Data Source={Path.Combine(_directory.FullName, "legacy.db")}",
                ["CatalogApi__ApiKey"] = apiKey
            });

        var transport = new LoseFirstReservationResponse(waitForTimeout);
        using var client = new HttpClient(transport)
        {
            BaseAddress = catalog.Address,
            Timeout = TimeSpan.FromSeconds(10)
        };
        client.DefaultRequestHeaders.Add("X-Internal-Api-Key", apiKey);
        var inventory = new CatalogInventoryService(client);
        var products = await client.GetFromJsonAsync<List<Product>>("api/products/");
        Assert.NotNull(products);
        var product = products.First(item => item.StockQuantity >= 4);
        const string reservationId = "retry-after-lost-response";
        InventoryRequestItem[] items = [new(product.Id, 2)];

        var reservations = await Task.WhenAll(
            inventory.ReserveAsync(reservationId, items),
            inventory.ReserveAsync(reservationId, items));

        Assert.All(reservations, reservation => Assert.True(reservation.Succeeded, reservation.ErrorMessage));
        var reservedItem = Assert.Single(reservations[0].Items);
        Assert.Equal(2, reservedItem.Quantity);
        Assert.Equal(reservedItem, Assert.Single(reservations[1].Items));
        var attempts = transport.ReservationRequests;
        // The other request can also hit its deadline when the test host is busy.
        Assert.InRange(attempts, 3, 4);
        Assert.Equal(product.StockQuantity - 2, await ReadStockAsync(client, product.Id));

        var conflict = await inventory.ReserveAsync(reservationId, [new(product.Id, 1)]);
        Assert.False(conflict.Succeeded);
        Assert.Equal(attempts + 1, transport.ReservationRequests);
        Assert.Equal(product.StockQuantity - 2, await ReadStockAsync(client, product.Id));

        Assert.True(await inventory.ReleaseAsync(reservationId));
        Assert.Equal(product.StockQuantity, await ReadStockAsync(client, product.Id));
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                _directory.Delete(recursive: true);
                return;
            }
            catch (DirectoryNotFoundException)
            {
                return;
            }
            catch (IOException) when (attempt < 20)
            {
                // Windows can keep a temporary SQLite file locked briefly after exit.
                await Task.Delay(100);
            }
        }
    }

    private static async Task<int> ReadStockAsync(HttpClient client, int productId)
    {
        var product = await client.GetFromJsonAsync<Product>($"api/products/{productId}");
        Assert.NotNull(product);
        return product.StockQuantity;
    }

    private sealed class LoseFirstReservationResponse(bool waitForTimeout)
        : DelegatingHandler(new HttpClientHandler { UseProxy = false })
    {
        private int _requests;
        private int _responseLost;

        public int ReservationRequests => Volatile.Read(ref _requests);

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var isReservation = request.Method == HttpMethod.Post;
            if (isReservation)
            {
                Interlocked.Increment(ref _requests);
            }

            var response = await base.SendAsync(request, cancellationToken);
            if (isReservation && response.IsSuccessStatusCode &&
                Interlocked.Exchange(ref _responseLost, 1) == 0)
            {
                response.Dispose();
                if (waitForTimeout)
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                }

                throw new HttpRequestException("Simulated loss of a Catalog reservation response.");
            }

            return response;
        }
    }
}
