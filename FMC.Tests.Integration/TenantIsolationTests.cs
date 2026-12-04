using FMC.Application.Interfaces;
using FMC.Domain.Entities;
using FMC.Infrastructure.Data;
using FMC.Infrastructure.Services;
using FMC.Shared.DTOs.Admin;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;

namespace FMC.Tests.Integration;

/// <summary>
/// Phase 2 security tests: tenant isolation on reads (EF global query filters),
/// on AuditService search, and on writes (TenantId stamping in SaveChangesAsync).
/// All values are synthetic and live only in the Testcontainers SQL Server instance.
/// </summary>
[Collection("SharedDatabase")]
public class TenantIsolationTests : IAsyncLifetime
{
    private readonly TestDatabaseFixture _fixture;
    private ApplicationDbContext? _db;

    public TenantIsolationTests(TestDatabaseFixture fixture)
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
    public async Task TenantA_CannotReadTenantB_AccountsOrTransactions_UnlessFiltersIgnored()
    {
        var tenantA = TestDatabaseFixture.TestTenantId;
        var tenantB = TestDatabaseFixture.OtherTenantId;
        var baseTime = new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc);

        // Write both tenants' data through a context that has explicit tenant ids,
        // then read it back as Tenant A.
        await using var writer = _fixture.CreateDbContext(tenantB);
        var accountA = NewAccount("Tenant A wallet", tenantA);
        var accountB = NewAccount("Tenant B wallet", tenantB);
        writer.Accounts.AddRange(accountA, accountB);

        var transactionA = NewTransaction("Tenant A payment", tenantA, accountA.Id, 25m,
            "isolation-a-1", baseTime);
        var transactionB = NewTransaction("Tenant B payment", tenantB, accountB.Id, 75m,
            "isolation-b-1", baseTime);
        writer.Transactions.AddRange(transactionA, transactionB);
        await writer.SaveChangesAsync();

        await using var readerA = _fixture.CreateDbContext(tenantA);

        var visibleAccounts = await readerA.Accounts.ToListAsync();
        Assert.Equal(new[] { accountA.Id }, visibleAccounts.Select(a => a.Id));
        Assert.DoesNotContain(accountB.Id, visibleAccounts.Select(a => a.Id));

        var allAccounts = await readerA.Accounts.IgnoreQueryFilters().ToListAsync();
        Assert.Contains(accountA.Id, allAccounts.Select(a => a.Id));
        Assert.Contains(accountB.Id, allAccounts.Select(a => a.Id));

        var visibleTransactions = await readerA.Transactions.ToListAsync();
        Assert.Equal(new[] { transactionA.Id }, visibleTransactions.Select(t => t.Id));
        Assert.DoesNotContain(transactionB.Id, visibleTransactions.Select(t => t.Id));

        var allTransactions = await readerA.Transactions.IgnoreQueryFilters().ToListAsync();
        Assert.Contains(transactionA.Id, allTransactions.Select(t => t.Id));
        Assert.Contains(transactionB.Id, allTransactions.Select(t => t.Id));
    }

    [IntegrationFact]
    public async Task SearchLogsAsync_WithTenantId_DoesNotLeakOtherTenants_ForCategoriesAndPaging()
    {
        var db = RequireDb();
        var tenantA = TestDatabaseFixture.TestTenantId;
        var tenantB = TestDatabaseFixture.OtherTenantId;
        var baseTime = new DateTime(2026, 4, 1, 0, 0, 0, DateTimeKind.Utc);

        var authA = Enumerable.Range(0, 4)
            .Select(i => NewLog(tenantA, "Login Success", null, baseTime.AddMinutes(i)))
            .ToList();
        var authB = Enumerable.Range(0, 3)
            .Select(i => NewLog(tenantB, "Login Success", null, baseTime.AddMinutes(10 + i)))
            .ToList();
        var financialA = Enumerable.Range(0, 3)
            .Select(i => NewLog(tenantA, "Wallet Adjusted", 10m + i, baseTime.AddMinutes(20 + i)))
            .ToList();
        var financialB = NewLog(tenantB, "Wallet Adjusted", 99m, baseTime.AddMinutes(30));
        var errorA = NewLog(tenantA, "CLIENT_CRASH", null, baseTime.AddMinutes(31));
        var errorB = NewLog(tenantB, "CLIENT_CRASH", null, baseTime.AddMinutes(32));
        var crossTenantFinancial = NewLog("FINANCIAL", "Wallet Adjusted", 5m, baseTime.AddMinutes(33));

        db.AuditLogs.AddRange(authA);
        db.AuditLogs.AddRange(authB);
        db.AuditLogs.AddRange(financialA);
        db.AuditLogs.AddRange(financialB, errorA, errorB, crossTenantFinancial);
        await db.SaveChangesAsync();

        var service = CreateAuditService(db);

        // auth: page 2 skips the two newest Tenant A logs; Tenant B logs must never count.
        var authPage = await service.SearchLogsAsync(new AuditLogQueryDto
        {
            TenantId = tenantA,
            Category = "auth",
            Page = 2,
            PageSize = 2
        });

        Assert.Equal(authA.Count, authPage.TotalCount);
        Assert.Equal(2, authPage.Items.Count);
        Assert.Equal(
            authA.OrderByDescending(l => l.CreatedAt).Select(l => l.Id).Skip(2).Take(2),
            authPage.Items.Select(i => i.Id));
        Assert.DoesNotContain(authPage.Items, item => authB.Any(l => l.Id == item.Id));

        // financial: both the tenant filter and the category filter apply before paging.
        var financialPage = await service.SearchLogsAsync(new AuditLogQueryDto
        {
            TenantId = tenantA,
            Category = "financial",
            Page = 2,
            PageSize = 2
        });

        Assert.Equal(financialA.Count, financialPage.TotalCount);
        Assert.Equal(
            financialA.OrderByDescending(l => l.CreatedAt).Select(l => l.Id).Skip(2),
            financialPage.Items.Select(i => i.Id));
        Assert.DoesNotContain(financialPage.Items, item => item.Id == financialB.Id);
        Assert.DoesNotContain(financialPage.Items, item => item.Id == crossTenantFinancial.Id);

        // error: Tenant B's crash log must not appear either.
        var errorPage = await service.SearchLogsAsync(new AuditLogQueryDto
        {
            TenantId = tenantA,
            Category = "error",
            Page = 1,
            PageSize = 10
        });

        Assert.Equal(1, errorPage.TotalCount);
        Assert.Equal(errorA.Id, Assert.Single(errorPage.Items).Id);
        Assert.DoesNotContain(errorPage.Items, item => item.Id == errorB.Id);

        // Control: without TenantId the same category sees both tenants, so the
        // assertions above genuinely detect a leak rather than an empty data set.
        var unscoped = await service.SearchLogsAsync(new AuditLogQueryDto
        {
            Category = "auth",
            Page = 1,
            PageSize = 100
        });
        Assert.Equal(authA.Count + authB.Count, unscoped.TotalCount);
        Assert.Contains(authB[0].Id, unscoped.Items.Select(i => i.Id));
    }

    [IntegrationFact]
    public async Task SaveChangesAsync_StampsCurrentTenant_AndRejectsWritesWithoutTenant()
    {
        var tenantA = TestDatabaseFixture.TestTenantId;
        var baseTime = new DateTime(2026, 5, 1, 0, 0, 0, DateTimeKind.Utc);

        var account = NewAccount("Account with no explicit tenant", tenantA);
        account.TenantId = string.Empty; // deliberately left unset by the caller
        var transaction = NewTransaction("Transaction with no explicit tenant", tenantA, account.Id, 10m,
            "stamp-a-1", baseTime);
        transaction.TenantId = string.Empty;

        await using (var writer = _fixture.CreateDbContext(tenantA))
        {
            writer.AddRange(account, transaction);
            await writer.SaveChangesAsync();
        }

        // ApplicationDbContext stamps Added ITenantEntity rows with ICurrentUserService.TenantId.
        Assert.Equal(tenantA, account.TenantId);
        Assert.Equal(tenantA, transaction.TenantId);

        await using var readerA = _fixture.CreateDbContext(tenantA);
        Assert.Equal(tenantA, (await readerA.Accounts.SingleAsync(a => a.Id == account.Id)).TenantId);
        Assert.Equal(tenantA, (await readerA.Transactions.SingleAsync(t => t.Id == transaction.Id)).TenantId);

        await using var readerB = _fixture.CreateDbContext(TestDatabaseFixture.OtherTenantId);
        Assert.DoesNotContain(await readerB.Accounts.ToListAsync(), a => a.Id == account.Id);
        Assert.Contains(await readerB.Accounts.IgnoreQueryFilters().ToListAsync(), a => a.Id == account.Id);
        Assert.DoesNotContain(await readerB.Transactions.ToListAsync(), t => t.Id == transaction.Id);
        Assert.Contains(await readerB.Transactions.IgnoreQueryFilters().ToListAsync(), t => t.Id == transaction.Id);

        // A write with no current tenant cannot silently land in another tenant:
        // ordinary tenant entities are rejected, while anonymous audit logs use SYSTEM.
        await using var anonymous = _fixture.CreateDbContext(string.Empty);
        anonymous.Accounts.Add(NewAccount("Rejected untyped write", string.Empty));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => anonymous.SaveChangesAsync());

        await using var anonymousAudit = _fixture.CreateDbContext(string.Empty);
        var systemLog = NewLog(string.Empty, "Login Failed", null, baseTime);
        anonymousAudit.AuditLogs.Add(systemLog);
        await anonymousAudit.SaveChangesAsync();
        Assert.Equal("SYSTEM", systemLog.TenantId);
    }

    private ApplicationDbContext RequireDb() =>
        _db ?? throw new InvalidOperationException("Integration test database is only created when RUN_INTEGRATION_TESTS=1.");

    private static Account NewAccount(string name, string tenantId) => new()
    {
        Id = Guid.NewGuid(),
        Name = name,
        Balance = 0m,
        TenantId = tenantId
    };

    private static Transaction NewTransaction(string label, string tenantId, Guid accountId, decimal amount,
        string idempotencyKey, DateTime date) => new()
    {
        Id = Guid.NewGuid(),
        Label = label,
        Category = "Synthetic",
        Amount = amount,
        Date = date,
        Status = "Approved",
        AccountId = accountId,
        TenantId = tenantId,
        IdempotencyKey = idempotencyKey
    };

    private static AuditLog NewLog(string tenantId, string action, decimal? amount, DateTime createdAt) => new()
    {
        TenantId = tenantId,
        Action = action,
        Amount = amount,
        CreatedAt = createdAt,
        PerformedBy = "synthetic-user",
        Label = "synthetic label",
        Details = "synthetic test data"
    };

    private static AuditService CreateAuditService(ApplicationDbContext db)
    {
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
