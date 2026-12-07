using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;
using ShopEase.Models;

namespace ShopEase.BasketService.Services;

public sealed class BasketStore(
    IDistributedCache cache,
    IConfiguration configuration)
{
    private readonly IDistributedCache _cache = cache;
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _locks = [];
    private readonly string _keyPrefix =
        configuration["BasketStorage:KeyPrefix"] ?? "ShopEase:Basket:";
    private readonly DistributedCacheEntryOptions _cacheOptions = new()
    {
        SlidingExpiration = TimeSpan.FromMinutes(
            configuration.GetValue("BasketStorage:SlidingExpirationMinutes", 30))
    };

    public async Task<List<CartItem>> GetAsync(string basketId)
    {
        var json = await _cache.GetStringAsync(CacheKey(basketId));
        return string.IsNullOrWhiteSpace(json)
            ? []
            : JsonSerializer.Deserialize<List<CartItem>>(json) ?? [];
    }

    /// <summary>
    /// Runs one edit at a time for this basket within the current process.
    /// </summary>
    /// <typeparam name="TResult">The type of result the edit produces.</typeparam>
    /// <param name="basketId">The ID of the basket to edit.</param>
    /// <param name="mutation">Edits the items and returns both a result and a flag indicating whether to save them.</param>
    /// <returns>The result of the edit, even when the items are left unsaved.</returns>
    public async Task<TResult> MutateAsync<TResult>(
        string basketId,
        Func<List<CartItem>, (TResult Result, bool Save)> mutation)
    {
        var basketLock = _locks.GetOrAdd(basketId, _ => new SemaphoreSlim(1, 1));
        await basketLock.WaitAsync();

        try
        {
            var items = await GetAsync(basketId);
            var outcome = mutation(items);

            if (outcome.Save)
            {
                await _cache.SetStringAsync(
                    CacheKey(basketId),
                    JsonSerializer.Serialize(items),
                    _cacheOptions);
            }

            return outcome.Result;
        }
        finally
        {
            basketLock.Release();
        }
    }

    public Task ClearAsync(string basketId) =>
        _cache.RemoveAsync(CacheKey(basketId));

    public Task ReplaceAsync(string basketId, IReadOnlyCollection<CartItem> items) =>
        _cache.SetStringAsync(
            CacheKey(basketId),
            JsonSerializer.Serialize(items),
            _cacheOptions);

    private string CacheKey(string basketId) => $"{_keyPrefix}{basketId}";
}
