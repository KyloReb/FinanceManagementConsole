using FMC.Application.Interfaces;
using FMC.Application.Transactions.Queries;
using FMC.Domain.Entities;
using FMC.Infrastructure.Data;
using FMC.Shared.DTOs;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace FMC.Tests.Unit;

public sealed class GetBatchTransactionsQueryHandlerTests
{
    [Fact]
    public async Task Handle_ReturnsOnlyTheRequestedBatchWithSummaryAndPaging()
    {
        using var db = TestDb.CreateContext();
        var batchId = Guid.NewGuid();
        var baseline = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        for (var i = 0; i < 60; i++)
        {
            db.Transactions.Add(new Transaction
            {
                Id = Guid.NewGuid(),
                BatchId = batchId,
                TenantId = "batch-tenant",
                Amount = 100m + i,
                Label = $"Row {i}",
                Category = "Bulk Allotment",
                Status = i % 2 == 0 ? "Approved" : "Pending",
                Date = baseline.AddMinutes(i)
            });
        }
        db.Transactions.Add(new Transaction
        {
            Id = Guid.NewGuid(),
            BatchId = Guid.NewGuid(),
            TenantId = "other-tenant",
            Amount = 9999m,
            Label = "Other batch",
            Status = "Approved",
            Date = baseline
        });
        await db.SaveChangesAsync();

        var result = await new GetBatchTransactionsQueryHandler(db)
            .Handle(new GetBatchTransactionsQuery(batchId, 2, 50), CancellationToken.None);

        Assert.Equal(60, result.Count);
        Assert.Equal(60, result.TotalCount);
        Assert.Equal(7770m, result.TotalAmount); // sum of 100..159
        Assert.Equal(new[] { "Approved", "Pending" }, result.Statuses);
        Assert.Equal(2, result.Page);
        Assert.Equal(50, result.PageSize);
        Assert.Equal(10, result.Items.Count); // second page of 60 rows at 50/page
        Assert.All(result.Items, item => Assert.Equal(batchId, item.BatchId));
        Assert.DoesNotContain(result.Items, item => item.Label == "Other batch");
        Assert.Equal("Row 9", result.Items[0].Label); // newest first; page 2 holds the oldest 10
        Assert.Equal("Row 0", result.Items[^1].Label);
    }

    [Fact]
    public async Task Handle_TenantFiltersHideOtherTenantsRowsInTheSameBatch()
    {
        using var db = CreateTenantContext("tenant-a");
        var batchId = Guid.NewGuid();
        var date = new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc);

        db.Transactions.AddRange(
            new Transaction { Id = Guid.NewGuid(), BatchId = batchId, TenantId = "tenant-a", Amount = 10m, Label = "Mine 1", Date = date },
            new Transaction { Id = Guid.NewGuid(), BatchId = batchId, TenantId = "tenant-a", Amount = 20m, Label = "Mine 2", Date = date.AddMinutes(1) },
            new Transaction { Id = Guid.NewGuid(), BatchId = batchId, TenantId = "tenant-b", Amount = 30m, Label = "Not mine", Date = date.AddMinutes(2) });
        await db.SaveChangesAsync();

        var result = await new GetBatchTransactionsQueryHandler(db)
            .Handle(new GetBatchTransactionsQuery(batchId), CancellationToken.None);

        Assert.Equal(2, result.Count);
        Assert.Equal(2, result.Items.Count);
        Assert.All(result.Items, item => Assert.Equal("tenant-a", item.TenantId));
        Assert.DoesNotContain(result.Items, item => item.Label == "Not mine");
        Assert.Equal(30m, result.TotalAmount);
    }

    [Fact]
    public async Task Handle_UnknownBatch_ReturnsEmptyPagedResult()
    {
        using var db = TestDb.CreateContext();
        var result = await new GetBatchTransactionsQueryHandler(db)
            .Handle(new GetBatchTransactionsQuery(Guid.NewGuid()), CancellationToken.None);

        Assert.Equal(0, result.Count);
        Assert.Equal(0, result.TotalCount);
        Assert.Empty(result.Items);
        Assert.Empty(result.Statuses);
        Assert.Equal(1, result.Page);
        Assert.Equal(50, result.PageSize);
    }

    private static ApplicationDbContext CreateTenantContext(string tenant)
    {
        var current = new Mock<ICurrentUserService>();
        current.SetupGet(u => u.TenantId).Returns(tenant);
        current.SetupGet(u => u.UserId).Returns("test-user");
        current.SetupGet(u => u.IsSuperAdmin).Returns(false);
        current.SetupGet(u => u.IsSuperAdminApprover).Returns(false);

        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"fmc-batch-tenant-{Guid.NewGuid():N}")
            .EnableServiceProviderCaching(false)
            .Options;
        return new ApplicationDbContext(options, current.Object);
    }
}
