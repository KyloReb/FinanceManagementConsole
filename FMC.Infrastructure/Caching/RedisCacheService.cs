using System.Collections.Concurrent;
using System.Text.Json;
using FMC.Application.Interfaces;
using Microsoft.Extensions.Caching.Distributed;
using StackExchange.Redis;

namespace FMC.Infrastructure.Caching;

/// <summary>
/// Implementation of ICacheService using ASP.NET Core IDistributedCache (Redis in Production,
/// DistributedMemoryCache in Development). Redis calls are bounded by a short timeout:
/// when the cache is unreachable the service transparently falls back to an in-process
/// store instead of paying repeated multi-second connection timeouts on every request.
/// When Redis backs the distributed cache, a shared <see cref="IConnectionMultiplexer"/> is
/// also used for server-side prefix eviction so keys written by another process/instance
/// are not left stale.
/// </summary>
public class RedisCacheService : ICacheService
{
    // 200ms is long enough for a healthy local/network Redis and short enough that an
    // unreachable endpoint never dominates a page load (which previously paid ~5s per call).
    private static readonly TimeSpan CacheTimeout = TimeSpan.FromMilliseconds(200);
    private static readonly ConcurrentDictionary<string, FallbackEntry> Fallback = new();

    private readonly IDistributedCache _cache;
    // Null in Development, where the in-memory provider is process-local and the fallback
    // dictionary is the complete cache. Non-null in Production where Redis is shared.
    private readonly IConnectionMultiplexer? _redis;

    /// <param name="cache">The configured distributed cache provider.</param>
    /// <param name="redis">Shared Redis connection, registered only when Redis is the provider.</param>
    public RedisCacheService(IDistributedCache cache, IConnectionMultiplexer? redis = null)
    {
        _cache = cache;
        _redis = redis;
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
        await BoundedAsync(async ct => { await _cache.SetStringAsync(key, serializedValue, options, ct).ConfigureAwait(false); return true; }, false).ConfigureAwait(false);
    }

    public async Task RemoveAsync(string key)
    {
        Fallback.TryRemove(key, out _);
        await BoundedAsync(async ct => { await _cache.RemoveAsync(key, ct).ConfigureAwait(false); return true; }, false).ConfigureAwait(false);
    }

    /// <summary>
    /// Removes every entry whose key starts with <paramref name="prefix"/>. In Development the
    /// in-memory provider is the whole cache, so clearing the local store is sufficient. In
    /// Production the Redis keyspace is scanned server-side as well, which evicts entries
    /// written by another application instance (a process-local index cannot do that).
    /// </summary>
    public async Task RemoveByPrefixAsync(string prefix)
    {
        // Guard against an accidental empty prefix turning the scan into "delete everything".
        if (string.IsNullOrWhiteSpace(prefix)) return;

        // Local entries (the whole cache with DistributedMemoryCache, a read-through mirror
        // with Redis). Materialise the keys first because RemoveAsync mutates the dictionary.
        foreach (var key in Fallback.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToList())
            await RemoveAsync(key).ConfigureAwait(false);

        if (_redis is null || !_redis.IsConnected) return;

        // The prefix is supplied by trusted server-side code (e.g. "org-txns:{orgId}:"), so
        // appending '*' only widens the match within that one key namespace. SCAN with a
        // bounded page size avoids blocking the Redis server with KEYS.
        await BoundedAsync(async ct =>
        {
            var database = _redis.GetDatabase();
            var pattern = $"{prefix}*";
            foreach (var server in _redis.GetServers())
            {
                if (!server.IsConnected || server.IsReplica) continue; // keys live on masters

                foreach (var redisKey in server.Keys(pattern: pattern, pageSize: 500))
                {
                    ct.ThrowIfCancellationRequested();
                    await database.KeyDeleteAsync(redisKey).ConfigureAwait(false);
                    Fallback.TryRemove(redisKey.ToString(), out _);
                }
            }
            return true;
        }, false).ConfigureAwait(false);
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
