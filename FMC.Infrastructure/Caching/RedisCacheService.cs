using System.Collections.Concurrent;
using System.Text.Json;
using FMC.Application.Interfaces;
using Microsoft.Extensions.Caching.Distributed;

namespace FMC.Infrastructure.Caching;

/// <summary>
/// Implementation of ICacheService using ASP.NET Core IDistributedCache (Redis in Production,
/// DistributedMemoryCache in Development). Redis calls are bounded by a short timeout:
/// when the cache is unreachable the service transparently falls back to an in-process
/// store instead of paying repeated multi-second connection timeouts on every request.
/// </summary>
public class RedisCacheService : ICacheService
{
    // 200ms is long enough for a healthy local/network Redis and short enough that an
    // unreachable endpoint never dominates a page load (which previously paid ~5s per call).
    private static readonly TimeSpan CacheTimeout = TimeSpan.FromMilliseconds(200);
    private static readonly ConcurrentDictionary<string, FallbackEntry> Fallback = new();
    // IDistributedCache has no prefix scan, so keys written with a known prefix are indexed here.
    private static readonly ConcurrentDictionary<string, byte> IndexedKeys = new();
    private const string RecentAuditPrefix = "RecentAuditLogs_";

    private readonly IDistributedCache _cache;

    public RedisCacheService(IDistributedCache cache)
    {
        _cache = cache;
    }

    private sealed record FallbackEntry(byte[] Value, DateTimeOffset ExpiresAt);

    private static async Task<T?> BoundedAsync<T>(Func<CancellationToken, Task<T>> operation, T? fallback)
    {
        using var cts = new CancellationTokenSource(CacheTimeout);
        try
        {
            return await operation(cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return fallback;
        }
        catch (Exception)
        {
            // Disconnected Redis providers throw RedisConnectionException/RedisTimeoutException,
            // not OperationCanceledException. A cache failure must never fail a page load.
            return fallback;
        }
    }

    public async Task<T?> GetAsync<T>(string key)
    {
        var cachedValue = await BoundedAsync(ct => _cache.GetStringAsync(key, ct), (string?)null).ConfigureAwait(false);
        if (cachedValue != null)
        {
            Mirror(key, cachedValue, null);
            try { return JsonSerializer.Deserialize<T>(cachedValue); }
            catch (JsonException) { return default; }
        }

        if (Fallback.TryGetValue(key, out var entry))
        {
            if (entry.ExpiresAt <= DateTimeOffset.UtcNow)
            {
                Fallback.TryRemove(key, out _);
                return default;
            }
            try { return JsonSerializer.Deserialize<T>(System.Text.Encoding.UTF8.GetString(entry.Value)); }
            catch (JsonException) { return default; }
        }

        return default;
    }

    public async Task SetAsync<T>(string key, T value, TimeSpan? expiration = null)
    {
        var serializedValue = JsonSerializer.Serialize(value);
        var options = new DistributedCacheEntryOptions();
        if (expiration.HasValue)
            options.AbsoluteExpirationRelativeToNow = expiration;

        Mirror(key, serializedValue, expiration);
        if (key.StartsWith(RecentAuditPrefix, StringComparison.Ordinal)) IndexedKeys.TryAdd(key, 0);
        await BoundedAsync(async ct => { await _cache.SetStringAsync(key, serializedValue, options, ct).ConfigureAwait(false); return true; }, false).ConfigureAwait(false);
    }

    public async Task RemoveAsync(string key)
    {
        Fallback.TryRemove(key, out _);
        IndexedKeys.TryRemove(key, out _);
        await BoundedAsync(async ct => { await _cache.RemoveAsync(key, ct).ConfigureAwait(false); return true; }, false).ConfigureAwait(false);
    }

    public async Task RemoveByPrefixAsync(string prefix)
    {
        var keys = (prefix == RecentAuditPrefix ? IndexedKeys.Keys : Fallback.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal))).ToList();
        foreach (var key in keys)
            await RemoveAsync(key).ConfigureAwait(false);
    }

    private static void Mirror(string key, string value, TimeSpan? expiration)
    {
        var expiresAt = expiration.HasValue ? DateTimeOffset.UtcNow.Add(expiration.Value) : DateTimeOffset.MaxValue;
        Fallback[key] = new FallbackEntry(System.Text.Encoding.UTF8.GetBytes(value), expiresAt);
        // Bound the fallback store so a long-lived process cannot grow without limit.
        if (Fallback.Count > 2000)
        {
            foreach (var stale in Fallback.Where(x => x.Value.ExpiresAt <= DateTimeOffset.UtcNow).Select(x => x.Key))
                Fallback.TryRemove(stale, out _);
        }
    }
}
