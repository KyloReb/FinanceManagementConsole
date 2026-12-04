using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using StackExchange.Redis;

namespace FMC.Infrastructure.Diagnostics;

/// <summary>
/// Readiness probe for the Redis cache. Uses a short connection timeout so a
/// stalled cache cannot hold the readiness endpoint open.
/// </summary>
public sealed class RedisHealthCheck : IHealthCheck
{
    private readonly IConfiguration _configuration;

    public RedisHealthCheck(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var connectionString = _configuration.GetConnectionString("RedisConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            // Local development and contract-test environments deliberately use memory cache.
            return HealthCheckResult.Healthy("Redis is not configured; memory cache is in use.");
        }

        ConnectionMultiplexer? multiplexer = null;
        try
        {
            var options = ConfigurationOptions.Parse(connectionString);
            options.AbortOnConnectFail = false;
            options.ConnectTimeout = 2_000;
            options.SyncTimeout = 2_000;

            multiplexer = await ConnectionMultiplexer.ConnectAsync(options).WaitAsync(
                TimeSpan.FromSeconds(3), cancellationToken);

            var latency = await multiplexer.GetDatabase().PingAsync();
            return latency.TotalMilliseconds <= 500
                ? HealthCheckResult.Healthy($"Redis reachable (ping {latency.TotalMilliseconds:F0} ms).")
                : HealthCheckResult.Degraded($"Redis ping latency is high ({latency.TotalMilliseconds:F0} ms).");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("Redis is unreachable.", ex);
        }
        finally
        {
            if (multiplexer is not null)
            {
                await multiplexer.CloseAsync();
                multiplexer.Dispose();
            }
        }
    }
}
