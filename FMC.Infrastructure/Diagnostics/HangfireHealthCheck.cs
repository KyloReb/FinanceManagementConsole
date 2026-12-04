using Hangfire;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace FMC.Infrastructure.Diagnostics;

/// <summary>
/// Readiness probe for the Hangfire storage and monitoring API. A large failed-job
/// backlog is reported as degraded so operators can act before it becomes critical.
/// </summary>
public sealed class HangfireHealthCheck : IHealthCheck
{
    private const int FailedJobDegradedThreshold = 100;
    private readonly IConfiguration _configuration;

    public HangfireHealthCheck(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_configuration.GetConnectionString("DefaultConnection")))
        {
            return Task.FromResult(HealthCheckResult.Healthy("Hangfire storage is not configured in this environment."));
        }

        try
        {
            var storage = JobStorage.Current
                ?? throw new InvalidOperationException("Hangfire JobStorage is not initialised.");
            var stats = storage.GetMonitoringApi().GetStatistics();

            return Task.FromResult(stats.Failed > FailedJobDegradedThreshold
                ? HealthCheckResult.Degraded(
                    $"Hangfire storage is reachable but {stats.Failed} jobs have failed.")
                : HealthCheckResult.Healthy("Hangfire storage is reachable."));
        }
        catch (Exception ex)
        {
            return Task.FromResult(HealthCheckResult.Unhealthy("Hangfire storage is unreachable.", ex));
        }
    }
}
