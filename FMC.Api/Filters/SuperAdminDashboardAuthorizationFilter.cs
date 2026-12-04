using FMC.Shared.Auth;
using Hangfire.Dashboard;

namespace FMC.Api.Filters;

/// <summary>
/// Restricts the Hangfire dashboard to authenticated SuperAdmin users, with an
/// optional IP allowlist (<c>Hangfire:AllowedIpAddresses</c>). Replaces
/// <see cref="Hangfire.Dashboard.LocalRequestsOnlyAuthorizationFilter"/> so the
/// dashboard can be exposed behind the application's normal auth path in
/// production rather than being tied to the loopback interface.
/// </summary>
public sealed class SuperAdminDashboardAuthorizationFilter : IDashboardAuthorizationFilter
{
    public bool Authorize(DashboardContext context)
    {
        var httpContext = context.GetHttpContext();
        if (httpContext is null)
        {
            return false;
        }

        var configuration = httpContext.RequestServices
            .GetRequiredService<IConfiguration>();

        var allowedIps = configuration
            .GetSection("Hangfire:AllowedIpAddresses")
            .Get<string[]>();

        if (allowedIps is { Length: > 0 })
        {
            var remoteIp = httpContext.Connection.RemoteIpAddress?.ToString();
            if (remoteIp is null ||
                !allowedIps.Any(ip => string.Equals(ip.Trim(), remoteIp, StringComparison.Ordinal)))
            {
                return false;
            }
        }

        var user = httpContext.User;
        return user?.Identity?.IsAuthenticated == true && user.IsInRole(Roles.SuperAdmin);
    }
}
