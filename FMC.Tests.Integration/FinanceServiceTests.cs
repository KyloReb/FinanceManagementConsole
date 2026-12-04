using FMC.Application.Interfaces;
using FMC.Domain.Entities;
using FMC.Infrastructure.Data;
using FMC.Infrastructure.Services;
using FMC.Shared.DTOs.Admin;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace FMC.Tests.Integration;

/// <summary>
/// Container-backed tests for the real finance/audit services. All data is synthetic
/// and isolated to the Testcontainers SQL Server instance.
/// </summary>
[Collection("SharedDatabase")]
public class FinanceServiceTests : IAsyncLifetime
{
    private readonly TestDatabaseFixture _fixture;
    private ApplicationDbContext? _db;

    public FinanceServiceTests(TestDatabaseFixture fixture)
    {
        _fixture = fixture;
    }

    public Task InitializeAsync()
    {
        if (IntegrationTestEnvironment.IsEnabled)
        {
            _db = _fixture.CreateDbContext();
        }

        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        if (_db is not null)
        {
            await _db.DisposeAsync();
        }

        await _fixture.ResetDatabaseAsync();
    }

    [IntegrationFact]
    public async Task SearchLogsAsync_PagesByCreatedAt_AndReportsTotalCount()
    {
        var db = RequireDb();
        var baseTime = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var logs = Enumerable.Range(0, 7)
            .Select(i => CreateLog(TestDatabaseFixture.TestTenantId, $"Action-{i}", "synthetic-maker", null,
                baseTime.AddMinutes(i)))
            .ToList();

        db.AuditLogs.AddRange(logs);
        await db.SaveChangesAsync();

        var service = CreateAuditService(db);
        var expectedIds = logs.OrderByDescending(l => l.CreatedAt).Select(l => l.Id).ToList();

        var page1 = await service.SearchLogsAsync(new AuditLogQueryDto { Page = 1, PageSize = 3 });
        var page2 = await service.SearchLogsAsync(new AuditLogQueryDto { Page = 2, PageSize = 3 });
        var page3 = await service.SearchLogsAsync(new AuditLogQueryDto { Page = 3, PageSize = 3 });

        Assert.Equal(7, page1.TotalCount);
        Assert.Equal(expectedIds.Take(3), page1.Items.Select(i => i.Id));
        Assert.Equal(expectedIds.Skip(3).Take(3), page2.Items.Select(i => i.Id));
        Assert.Equal(expectedIds.Skip(6), page3.Items.Select(i => i.Id));
    }

    [IntegrationFact]
    public async Task SearchLogsAsync_AppliesFilterBeforePaging()
    {
        var db = RequireDb();
        var baseTime = new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc);

        // Six matching rows, plus three that must be excluded by tenant/action.
        var matching = Enumerable.Range(0, 6)
            .Select(i => CreateLog(TestDatabaseFixture.TestTenantId, "Login Success", "synthetic-user", null,
                baseTime.AddMinutes(i)))
            .ToList();

        db.AuditLogs.AddRange(matching);
        db.AuditLogs.Add(CreateLog("other-tenant", "Login Success", "synthetic-user", null, baseTime.AddMinutes(10)));
        db.AuditLogs.Add(CreateLog(TestDatabaseFixture.TestTenantId, "Password Changed", "synthetic-user", null, baseTime.AddMinutes(11)));
        db.AuditLogs.Add(CreateLog("other-tenant", "Login Success", "other-user", null, baseTime.AddMinutes(12)));
        await db.SaveChangesAsync();

        var service = CreateAuditService(db);
        var expectedIds = matching.OrderByDescending(l => l.CreatedAt).Select(l => l.Id).ToList();

        var result = await service.SearchLogsAsync(new AuditLogQueryDto
        {
            TenantId = TestDatabaseFixture.TestTenantId,
            Action = "Login",
            Page = 2,
            PageSize = 2
        });

        Assert.Equal(6, result.TotalCount);
        Assert.Equal(expectedIds.Skip(2).Take(2), result.Items.Select(i => i.Id));
        Assert.All(result.Items, item => Assert.Equal("synthetic-user", item.PerformedBy));
    }

    [IntegrationFact]
    public async Task TenantQueryFilter_OnlyReturnsCurrentTenant_UnlessIgnored()
    {
        var db = RequireDb();
        var own = new Account
        {
            Id = Guid.NewGuid(),
            Name = "Own synthetic account",
            Balance = 100m,
            TenantId = TestDatabaseFixture.TestTenantId
        };
        var other = new Account
        {
            Id = Guid.NewGuid(),
            Name = "Other tenant account",
            Balance = 200m,
            TenantId = "other-tenant"
        };

        db.Accounts.AddRange(own, other);
        await db.SaveChangesAsync();

        var filtered = await db.Accounts.ToListAsync();
        Assert.Contains(filtered, a => a.Id == own.Id);
        Assert.DoesNotContain(filtered, a => a.Id == other.Id);

        var unfiltered = await db.Accounts.IgnoreQueryFilters().ToListAsync();
        Assert.Contains(unfiltered, a => a.Id == own.Id);
        Assert.Contains(unfiltered, a => a.Id == other.Id);
    }

    [IntegrationFact]
    public async Task LedgerService_CreditAndDebit_PersistUpdatedBalance()
    {
        var db = RequireDb();
        var account = new Account
        {
            Id = Guid.NewGuid(),
            Name = "Synthetic operations wallet",
            Balance = 100m,
            TenantId = TestDatabaseFixture.TestTenantId
        };

        db.Accounts.Add(account);
        await db.SaveChangesAsync();

        var ledger = new LedgerService(db, Mock.Of<ILogger<LedgerService>>());
        await ledger.CreditAsync(account.Id, 50m);
        await ledger.DebitAsync(account.Id, 30m);

        Assert.Equal(120m, await ledger.GetBalanceAsync(account.Id));

        using var verification = _fixture.CreateDbContext();
        Assert.Equal(120m, await verification.Accounts.IgnoreQueryFilters()
            .Where(a => a.Id == account.Id)
            .Select(a => a.Balance)
            .SingleAsync());
    }

    private ApplicationDbContext RequireDb() =>
        _db ?? throw new InvalidOperationException("Integration test database is only created when RUN_INTEGRATION_TESTS=1.");

    private static AuditLog CreateLog(string tenantId, string action, string performedBy, decimal? amount,
        DateTime createdAt) => new()
        {
            TenantId = tenantId,
            Action = action,
            PerformedBy = performedBy,
            Amount = amount,
            CreatedAt = createdAt,
            Label = "synthetic label",
            Details = "synthetic test data"
        };

    private static AuditService CreateAuditService(ApplicationDbContext db)
    {
        // Real Identity store/manager over the same DbContext: SearchLogsAsync resolves
        // performer display names through UserManager.Users.
        var store = new UserStore<ApplicationUser, IdentityRole, ApplicationDbContext, string>(db);
        var userManager = new UserManager<ApplicationUser>(
            store, null!, null!, null!, null!, null!, null!, null!, null!);

        return new AuditService(
            db,
            userManager,
            Mock.Of<ISystemAlertService>(),
            Mock.Of<IHttpContextAccessor>(),
            Mock.Of<ICacheService>());
    }
}
