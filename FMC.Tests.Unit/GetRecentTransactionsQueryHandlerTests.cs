using FMC.Application.Interfaces;
using FMC.Application.Transactions;
using FMC.Application.Transactions.Queries;
using FMC.Domain.Entities;
using FMC.Infrastructure.Data;
using FMC.Shared.DTOs;
using Moq;

namespace FMC.Tests.Unit;

public class GetRecentTransactionsQueryHandlerTests
{
    private const string Scope = "t:test-tenant|o:none";

    private static ICurrentUserService CurrentUser() => MockCurrentUser("test-tenant", null, false);

    private static ICurrentUserService MockCurrentUser(string? tenant, Guid? org, bool superAdmin)
    {
        var current = new Mock<ICurrentUserService>();
        current.SetupGet(u => u.TenantId).Returns(tenant);
        current.SetupGet(u => u.OrganizationId).Returns(org);
        current.SetupGet(u => u.IsSuperAdmin).Returns(superAdmin);
        current.SetupGet(u => u.IsSuperAdminApprover).Returns(false);
        return current.Object;
    }

    [Fact]
    public async Task CacheKey_IncludesTenantScope()
    {
        using var db = TestDb.CreateContext();
        var cache = new Mock<ICacheService>(MockBehavior.Loose);
        cache.Setup(c => c.GetAsync<PagedTransactionResultDto>(It.IsAny<string>()))
            .ReturnsAsync((PagedTransactionResultDto?)null);
        cache.Setup(c => c.SetAsync(It.IsAny<string>(), It.IsAny<PagedTransactionResultDto>(), It.IsAny<TimeSpan?>()))
            .Returns(Task.CompletedTask);

        await new GetRecentTransactionsQueryHandler(db, cache.Object, MockCurrentUser("tenant-a", null, false))
            .Handle(new GetRecentTransactionsQuery(50), CancellationToken.None);
        await new GetRecentTransactionsQueryHandler(db, cache.Object, MockCurrentUser("tenant-b", null, false))
            .Handle(new GetRecentTransactionsQuery(50), CancellationToken.None);

        cache.Verify(c => c.GetAsync<PagedTransactionResultDto>(RecentTransactionCache.BuildKey(50, "t:tenant-a|o:none")), Times.Once);
        cache.Verify(c => c.GetAsync<PagedTransactionResultDto>(RecentTransactionCache.BuildKey(50, "t:tenant-b|o:none")), Times.Once);
    }

    [Fact]
    public async Task Handle_CacheHit_ReturnsCachedListWithoutQueryingDatabase()
    {
        var cached = new List<TransactionDto>
        {
            new() { Id = Guid.NewGuid(), Amount = 123.45m, Status = "Successful" }
        };

        var paged = new PagedTransactionResultDto { Items = cached, TotalCount = cached.Count, Page = 1, PageSize = 50 };
        var cache = new Mock<ICacheService>(MockBehavior.Strict);
        cache.Setup(c => c.GetAsync<PagedTransactionResultDto>(RecentTransactionCache.BuildKey(50, "all"))).ReturnsAsync(paged);

        var db = new Mock<IApplicationDbContext>(MockBehavior.Strict);

        var handler = new GetRecentTransactionsQueryHandler(db.Object, cache.Object, MockCurrentUser("test-tenant", null, true));

        var result = await handler.Handle(new GetRecentTransactionsQuery(50), CancellationToken.None);

        Assert.Same(cached, result.Items);
        db.VerifyGet(c => c.Transactions, Times.Never);
        db.VerifyGet(c => c.Organizations, Times.Never);
        db.VerifyGet(c => c.Users, Times.Never);
        db.VerifyGet(c => c.Cardholders, Times.Never);
        db.VerifyNoOtherCalls();
        cache.Verify(
            c => c.SetAsync(It.IsAny<string>(), It.IsAny<PagedTransactionResultDto>(), It.IsAny<TimeSpan?>()),
            Times.Never);
    }

    [Fact]
    public async Task Handle_CacheMiss_TakesFiftyMostRecentAndResolvesDisplayNames()
    {
        using var db = TestDb.CreateContext();

        var org = new Organization { Name = "Acme Corp", AccountNumber = "6364112345678901" };
        var maker = new ApplicationUser
        {
            Id = "user-maker-1",
            UserName = "maker",
            Email = "maker@example.test",
            FirstName = "Jane",
            LastName = "Maker"
        };
        var approver = new ApplicationUser
        {
            Id = "user-approver-1",
            UserName = "approver",
            Email = "approver@example.test",
            FirstName = "Alex",
            LastName = "Approver"
        };
        var cardholder = new Cardholder
        {
            Id = Guid.NewGuid(),
            AccountNumber = "6364198765432109",
            FirstName = "Card",
            LastName = "Holder",
            Email = "cardholder@example.test"
        };

        db.Organizations.Add(org);
        db.Users.AddRange(maker, approver);
        db.Cardholders.Add(cardholder);

        var tenantIds = new[] { org.Id.ToString(), maker.Id, cardholder.Id.ToString(), "unknown-tenant" };
        var baseline = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var seeded = new List<Transaction>(60);

        for (var i = 0; i < 60; i++)
        {
            var effectiveDate = baseline.AddMinutes(i);
            var transaction = new Transaction
            {
                Id = Guid.NewGuid(),
                TenantId = tenantIds[i % tenantIds.Length],
                AccountId = Guid.NewGuid(),
                Amount = 100m + i,
                Label = $"Txn {i}",
                Category = "Test",
                IdempotencyKey = $"recent-txn-{i}",
                Status = i % 5 == 0 ? "   " : "Pending",
                MakerId = maker.Id,
                ApproverId = i % 2 == 0 ? approver.Id : null,
                // Half the rows rely on Date, half on ActionDate, to exercise "ActionDate ?? Date".
                Date = i % 2 == 0 ? baseline.AddDays(-30) : effectiveDate,
                ActionDate = i % 2 == 0 ? effectiveDate : null
            };
            seeded.Add(transaction);
            db.Transactions.Add(transaction);
        }

        await db.SaveChangesAsync();

        var expected = seeded
            .OrderByDescending(t => t.ActionDate ?? t.Date)
            .Take(50)
            .Select(t => t.Id)
            .ToList();
        var excluded = seeded.Select(t => t.Id).Except(expected).ToHashSet();

        var cache = new Mock<ICacheService>(MockBehavior.Strict);
        cache.Setup(c => c.GetAsync<PagedTransactionResultDto>(RecentTransactionCache.BuildKey(50, Scope)))
            .ReturnsAsync((PagedTransactionResultDto?)null);
        cache.Setup(c => c.SetAsync(RecentTransactionCache.BuildKey(50, Scope), It.IsAny<PagedTransactionResultDto>(), It.IsAny<TimeSpan?>()))
            .Returns(Task.CompletedTask);

        var handler = new GetRecentTransactionsQueryHandler(db, cache.Object, CurrentUser());

        var result = await handler.Handle(new GetRecentTransactionsQuery(50), CancellationToken.None);
        var items = result.Items;

        Assert.Equal(60, result.TotalCount);
        Assert.Equal(50, items.Count);
        Assert.Equal(expected, items.Select(d => d.Id));
        Assert.DoesNotContain(items, d => excluded.Contains(d.Id));

        foreach (var dto in items)
        {
            var source = seeded.Single(t => t.Id == dto.Id);
            switch (source.TenantId)
            {
                case var id when id == org.Id.ToString():
                    Assert.Equal("Acme Corp", dto.Subscriber);
                    Assert.Equal(org.AccountNumber, dto.AccountNumber);
                    break;
                case var id when id == maker.Id:
                    Assert.Equal("Jane Maker", dto.Subscriber);
                    break;
                case var id when id == cardholder.Id.ToString():
                    Assert.Equal("Card Holder", dto.Subscriber);
                    Assert.Equal(cardholder.AccountNumber, dto.AccountNumber);
                    break;
                default:
                    Assert.Equal("System Node", dto.Subscriber);
                    Assert.Null(dto.AccountNumber);
                    break;
            }

            Assert.Equal("Jane Maker", dto.MakerName);
            Assert.Equal(source.ApproverId == null ? null : "Alex Approver", dto.ApproverName);
            Assert.Equal(string.IsNullOrWhiteSpace(source.Status) ? "Successful" : source.Status, dto.Status);
        }

        Assert.Contains(items, d => d.Subscriber == "Acme Corp");
        Assert.Contains(items, d => d.Subscriber == "Card Holder");
        Assert.Contains(items, d => d.Subscriber == "System Node");

        cache.Verify(c => c.GetAsync<PagedTransactionResultDto>(RecentTransactionCache.BuildKey(50, Scope)), Times.Once);
        cache.Verify(
            c => c.SetAsync(
                RecentTransactionCache.BuildKey(50, Scope),
                It.IsAny<PagedTransactionResultDto>(),
                It.Is<TimeSpan?>(ttl => ttl == TimeSpan.FromMinutes(2))),
            Times.Once);
        cache.VerifyNoOtherCalls();
    }
}
