extern alias basketservice;

using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ShopEase.Models;
using BasketStore = basketservice::ShopEase.BasketService.Services.BasketStore;

namespace ShopEase.Tests.Services;

public class BasketStoreTests
{
    [Fact]
    public async Task MutateAsync_PersistsAndClearsBasket()
    {
        var services = new ServiceCollection();
        services.AddDistributedMemoryCache();
        await using var provider = services.BuildServiceProvider();
        var cache = provider.GetRequiredService<IDistributedCache>();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["BasketStorage:KeyPrefix"] = "Test:Basket:",
                ["BasketStorage:SlidingExpirationMinutes"] = "30"
            })
            .Build();
        var store = new BasketStore(cache, configuration);

        await store.MutateAsync("basket-1", items =>
        {
            items.Add(new CartItem
            {
                ProductId = 7,
                ProductName = "Headphones",
                Price = 2999m,
                Quantity = 2
            });
            return (true, true);
        });

        var storedItem = Assert.Single(await store.GetAsync("basket-1"));
        Assert.Equal(7, storedItem.ProductId);
        Assert.Equal(2, storedItem.Quantity);

        await store.ClearAsync("basket-1");

        Assert.Empty(await store.GetAsync("basket-1"));
    }
}
