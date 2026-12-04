using BenchmarkDotNet.Attributes;
using FMC.Application.Interfaces;
using FMC.Domain.Entities;
using FMC.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace FMC.Benchmarks;

/// <summary>
/// Baseline measurements for the finance read path. Uses the real
/// <see cref="ApplicationDbContext"/> with an in-memory provider so the numbers are
/// reproducible in CI without SQL Server or Docker.
/// </summary>
[MemoryDiagnoser]
public class FinanceBenchmarks
{
    private ApplicationDbContext _dbContext = default!;

    [GlobalSetup]
    public void Setup()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(databaseName: $"BenchmarkDb-{Guid.NewGuid()}")
            .Options;

        _dbContext = new ApplicationDbContext(options, new BenchmarkCurrentUserService());

        _dbContext.Accounts.Add(new Account
        {
            Id = Guid.NewGuid(),
            Name = "Benchmark Wallet",
            Balance = 1000m,
            TenantId = BenchmarkCurrentUserService.Tenant
        });

        for (var i = 0; i < 100; i++)
        {
            _dbContext.Transactions.Add(new Transaction
            {
                Id = Guid.NewGuid(),
                Label = $"Transaction {i}",
                Amount = -10m,
                Date = DateTime.UtcNow.AddMinutes(-i),
                TenantId = BenchmarkCurrentUserService.Tenant
            });
        }

        _dbContext.SaveChanges();
    }

    [GlobalCleanup]
    public void Cleanup() => _dbContext.Dispose();

    [Benchmark]
    public Task<decimal> GetTotalBalance() => _dbContext.Accounts.SumAsync(a => a.Balance);

    [Benchmark]
    public Task<decimal> GetMonthlyExpenses()
    {
        var start = new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        return _dbContext.Transactions
            .Where(t => t.Amount < 0 && t.Date >= start)
            .SumAsync(t => Math.Abs(t.Amount));
    }

    [Benchmark]
    public Task<List<Transaction>> GetRecentTransactions() =>
        _dbContext.Transactions.AsNoTracking()
            .OrderByDescending(t => t.Date)
            .Take(10)
            .ToListAsync();

    private sealed class BenchmarkCurrentUserService : ICurrentUserService
    {
        public const string Tenant = "benchmark-tenant";
        public string? UserId => "benchmark-user";
        public string? TenantId => Tenant;
        public Guid? OrganizationId => null;
        public bool IsAuthenticated => true;
        public bool IsSuperAdmin => false;
        public bool IsCeo => false;
        public bool IsMaker => false;
        public bool IsApprover => false;
        public bool IsSuperAdminApprover => false;
    }
}
