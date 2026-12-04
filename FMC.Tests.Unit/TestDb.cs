using FMC.Application.Interfaces;
using FMC.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace FMC.Tests.Unit;

/// <summary>
/// Shared helpers for building isolated in-memory <see cref="ApplicationDbContext"/> instances.
/// </summary>
internal static class TestDb
{
    /// <summary>
    /// Creates a context whose tenancy filters are effectively disabled (super-admin context),
    /// so tests can seed multiple tenants in the same database.
    /// </summary>
    public static ApplicationDbContext CreateContext()
    {
        var currentUser = new Mock<ICurrentUserService>();
        currentUser.SetupGet(u => u.IsSuperAdmin).Returns(true);
        currentUser.SetupGet(u => u.IsSuperAdminApprover).Returns(true);
        currentUser.SetupGet(u => u.TenantId).Returns("test-tenant");
        currentUser.SetupGet(u => u.UserId).Returns("test-user");

        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"fmc-unit-{Guid.NewGuid():N}")
            .EnableServiceProviderCaching(false)
            .Options;

        return new ApplicationDbContext(options, currentUser.Object);
    }
}
