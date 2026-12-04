using FMC.Application.Accounts.Queries;
using FMC.Application.Interfaces;
using FMC.Application.Transactions.Queries;
using FMC.Domain.Entities;
using Moq;

namespace FMC.Tests.Unit;

public class BalanceQueryHandlerTests
{
    [Fact]
    public async Task GetTotalBalance_SumsAllAccountsIncludingNegativeBalances()
    {
        using var db = TestDb.CreateContext();

        db.Accounts.AddRange(
            new Account { Name = "Operations", Balance = 100.50m, TenantId = "tenant-a" },
            new Account { Name = "Cardholder A", Balance = 250.25m, TenantId = "tenant-b" },
            new Account { Name = "Overdrawn", Balance = -30.75m, TenantId = "tenant-c" });
        await db.SaveChangesAsync();

        var handler = new GetTotalBalanceQueryHandler(db);

        var total = await handler.Handle(new GetTotalBalanceQuery(), CancellationToken.None);

        Assert.Equal(320.00m, total);
    }

    [Fact]
    public async Task GetTotalBalance_EmptyDatabase_ReturnsZero()
    {
        using var db = TestDb.CreateContext();

        var handler = new GetTotalBalanceQueryHandler(db);

        Assert.Equal(0m, await handler.Handle(new GetTotalBalanceQuery(), CancellationToken.None));
    }

    [Fact]
    public async Task GetMonthlyExpenses_CacheMiss_SumsOnlyCurrentMonthDebitsAndCachesForTenMinutes()
    {
        using var db = TestDb.CreateContext();

        var now = DateTime.Now;
        var startOfMonth = new DateTime(now.Year, now.Month, 1);
        var tenantId = "tenant-42";

        db.Transactions.AddRange(
            NewTransaction(-100.25m, startOfMonth.AddDays(1), "recent-debit-1"),
            NewTransaction(-49.75m, startOfMonth.AddDays(2), "recent-debit-2"),
            NewTransaction(500m, startOfMonth.AddDays(3), "recent-credit"),
            NewTransaction(-999m, startOfMonth.AddMonths(-1).AddDays(1), "old-debit"));
        await db.SaveChangesAsync();

        var cache = new Mock<ICacheService>(MockBehavior.Strict);
        cache.Setup(c => c.GetAsync<decimal?>($"expenses:{tenantId}:{now.Month}:{now.Year}"))
            .ReturnsAsync((decimal?)null);
        cache.Setup(c => c.SetAsync(
                $"expenses:{tenantId}:{now.Month}:{now.Year}",
                It.IsAny<decimal>(),
                It.IsAny<TimeSpan?>()))
            .Returns(Task.CompletedTask);
        var currentUser = new Mock<ICurrentUserService>();
        currentUser.SetupGet(u => u.TenantId).Returns(tenantId);
        currentUser.SetupGet(u => u.IsSuperAdmin).Returns(true);

        var handler = new GetMonthlyExpensesQueryHandler(db, cache.Object, currentUser.Object);

        var expenses = await handler.Handle(new GetMonthlyExpensesQuery(), CancellationToken.None);

        Assert.Equal(150.00m, expenses);
        cache.Verify(c => c.GetAsync<decimal?>($"expenses:{tenantId}:{now.Month}:{now.Year}"), Times.Once);
        cache.Verify(
            c => c.SetAsync(
                $"expenses:{tenantId}:{now.Month}:{now.Year}",
                150.00m,
                It.Is<TimeSpan?>(ttl => ttl == TimeSpan.FromMinutes(10))),
            Times.Once);
        cache.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task GetMonthlyExpenses_CacheHit_ReturnsCachedValueWithoutQueryingDatabase()
    {
        using var db = TestDb.CreateContext();
        db.Transactions.Add(NewTransaction(-75m, DateTime.Now, "should-not-be-read"));
        await db.SaveChangesAsync();

        var now = DateTime.Now;
        var tenantId = "tenant-42";
        var key = $"expenses:{tenantId}:{now.Month}:{now.Year}";

        var cache = new Mock<ICacheService>(MockBehavior.Strict);
        cache.Setup(c => c.GetAsync<decimal?>(key)).ReturnsAsync(1234.56m);
        var currentUser = new Mock<ICurrentUserService>();
        currentUser.SetupGet(u => u.TenantId).Returns(tenantId);

        var handler = new GetMonthlyExpensesQueryHandler(db, cache.Object, currentUser.Object);

        var expenses = await handler.Handle(new GetMonthlyExpensesQuery(), CancellationToken.None);

        Assert.Equal(1234.56m, expenses);
        cache.Verify(c => c.GetAsync<decimal?>(key), Times.Once);
        cache.Verify(c => c.SetAsync(It.IsAny<string>(), It.IsAny<decimal>(), It.IsAny<TimeSpan?>()), Times.Never);
        cache.VerifyNoOtherCalls();
    }

    private static Transaction NewTransaction(decimal amount, DateTime date, string idempotencyKey) => new()
    {
        Id = Guid.NewGuid(),
        Amount = amount,
        Date = date,
        Label = idempotencyKey,
        Category = "Test",
        TenantId = "tenant-42",
        IdempotencyKey = idempotencyKey,
        Status = "Successful"
    };
}
