using System.Collections.Concurrent;
using System.Linq;
using FMC.Application.Interfaces;
using FMC.Infrastructure.Data;
using Hangfire;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Moq;

namespace FMC.Tests.Api;

/// <summary>
/// Boots the real FMC API in-process with external infrastructure replaced by
/// deterministic test doubles. The "Testing" environment makes Program skip
/// database seeding, maintenance recovery and Hangfire recurring-job registration.
/// </summary>
internal sealed class FmcApiFactory : WebApplicationFactory<Program>
{
    static FmcApiFactory()
    {
        // WebApplication.CreateBuilder reads environment variables immediately,
        // before WebApplicationFactory's configuration callbacks are applied.
        // Program resolves JwtSettings during service registration, so the
        // synthetic test key/issuer/audience must be present this early.
        Environment.SetEnvironmentVariable("JwtSettings__Key", TestJwt.Key);
        Environment.SetEnvironmentVariable("JwtSettings__Secret", TestJwt.Key);
        Environment.SetEnvironmentVariable("JwtSettings__Issuer", TestJwt.Issuer);
        Environment.SetEnvironmentVariable("JwtSettings__Audience", TestJwt.Audience);
        Environment.SetEnvironmentVariable("ConnectionStrings__DefaultConnection", string.Empty);
        Environment.SetEnvironmentVariable("ConnectionStrings__RedisConnection", string.Empty);
    }

    public Mock<IOrganizationRepository> Organizations { get; } = new();

    public Mock<IAuditService> Audit { get; } = new();

    public InMemoryCacheService Cache { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                // Synthetic values only — these never leave the test process.
                ["JwtSettings:Key"] = TestJwt.Key,
                ["JwtSettings:Issuer"] = TestJwt.Issuer,
                ["JwtSettings:Audience"] = TestJwt.Audience,
                // Remove real connection strings from the host configuration so no
                // test can accidentally reach SQL Server or Redis.
                ["ConnectionStrings:DefaultConnection"] = string.Empty,
                ["ConnectionStrings:RedisConnection"] = string.Empty
            });
        });

        builder.ConfigureServices(services =>
        {
            ReplaceDbContext(services);
            NeutralizeHangfire(services);

            services.RemoveAll<ICacheService>();
            services.AddSingleton<ICacheService>(Cache);

            services.RemoveAll<IBackgroundJobService>();
            services.AddSingleton<IBackgroundJobService>(new Mock<IBackgroundJobService>().Object);

            services.RemoveAll<IOrganizationRepository>();
            services.AddSingleton(Organizations.Object);

            services.RemoveAll<IAuditService>();
            services.AddSingleton(Audit.Object);

            // Readiness probes are part of the HTTP contract. Replace the real
            // SQL/Redis/Hangfire checks with one synthetic healthy check so the
            // probes never depend on external infrastructure.
            services.Configure<HealthCheckServiceOptions>(options =>
            {
                options.Registrations.Clear();
                options.Registrations.Add(new HealthCheckRegistration(
                    "self",
                    new SyntheticHealthCheck(),
                    HealthStatus.Unhealthy,
                    new[] { "live", "ready" },
                    TimeSpan.FromSeconds(5)));
            });
        });
    }

    private static void ReplaceDbContext(IServiceCollection services)
    {
        var dbDescriptors = services
            .Where(d =>
                d.ServiceType == typeof(ApplicationDbContext) ||
                d.ServiceType == typeof(DbContextOptions) ||
                (d.ServiceType.IsGenericType &&
                 d.ServiceType.GetGenericTypeDefinition() == typeof(DbContextOptions<>)) ||
                (d.ServiceType.FullName?.StartsWith(
                    "Microsoft.EntityFrameworkCore.IDbContextOptionsConfiguration",
                    StringComparison.Ordinal) == true))
            .ToList();

        foreach (var descriptor in dbDescriptors)
        {
            services.Remove(descriptor);
        }

        services.AddDbContext<ApplicationDbContext>(options =>
            options.UseInMemoryDatabase("FMC.ContractTests"));
    }

    private static void NeutralizeHangfire(IServiceCollection services)
    {
        // Program registers Hangfire with SqlServerStorage unconditionally. Its
        // global-configuration callback opens a SQL connection while the request
        // pipeline is built, so replace the marker and storage with inert doubles.
        services.RemoveAll<IGlobalConfiguration>();
        services.AddSingleton<IGlobalConfiguration>(new Mock<IGlobalConfiguration>().Object);

        services.RemoveAll<JobStorage>();
        services.AddSingleton<JobStorage>(new Mock<JobStorage>().Object);

        // The background processing server would also try to poll the storage.
        var hangfireHostedServices = services
            .Where(descriptor =>
                descriptor.ServiceType == typeof(IHostedService) &&
                (descriptor.ImplementationFactory is not null ||
                 descriptor.ImplementationType?.FullName?.Contains(
                     "Hangfire", StringComparison.Ordinal) == true))
            .ToList();

        foreach (var descriptor in hangfireHostedServices)
        {
            services.Remove(descriptor);
        }
    }

    private sealed class SyntheticHealthCheck : IHealthCheck
    {
        public Task<HealthCheckResult> CheckHealthAsync(
            HealthCheckContext context,
            CancellationToken cancellationToken = default)
            => Task.FromResult(HealthCheckResult.Healthy("Synthetic dependency check for contract tests."));
    }
}

/// <summary>
/// In-memory ICacheService double. The maintenance middleware and controllers
/// read/write through this abstraction on every request.
/// </summary>
internal sealed class InMemoryCacheService : ICacheService
{
    private readonly ConcurrentDictionary<string, object?> _values = new();

    public Task<T?> GetAsync<T>(string key)
        => Task.FromResult(_values.TryGetValue(key, out var value) && value is T typed ? typed : default);

    public Task SetAsync<T>(string key, T value, TimeSpan? expiration = null)
    {
        _values[key] = value;
        return Task.CompletedTask;
    }

    public Task RemoveAsync(string key)
    {
        _values.TryRemove(key, out _);
        return Task.CompletedTask;
    }

    public Task RemoveByPrefixAsync(string prefix)
    {
        foreach (var key in _values.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToList())
            _values.TryRemove(key, out _);
        return Task.CompletedTask;
    }
}
