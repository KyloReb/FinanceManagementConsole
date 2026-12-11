using FMC.Application.Interfaces;
using FMC.Application.Organizations.Events;
using FMC.Application.Transactions;
using FMC.Domain.Entities;
using FMC.Infrastructure.Services;
using FMC.Shared.DTOs.User;
using MediatR;
using Microsoft.Extensions.Logging;
using Moq;

namespace FMC.Tests.Unit;

public class OrganizationServiceApprovalTests
{
    [Fact]
    public async Task ApproveTransaction_WithoutApproverRole_ThrowsAccessDeniedBeforeLoadingTransaction()
    {
        var h = new Harness();
        h.CurrentUser.SetupGet(u => u.IsApprover).Returns(false);
        var sut = h.CreateSut();

        var ex = await Assert.ThrowsAsync<ApplicationException>(
            () => sut.ApproveTransactionAsync(Guid.NewGuid(), h.ApproverId));

        Assert.Contains("Access Denied", ex.Message, StringComparison.Ordinal);
        h.Repo.Verify(r => r.GetTransactionByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
        h.Ledger.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ApproveTransaction_MakerTryingToApproveOwnRequest_IsBlockedAndAudited()
    {
        var h = new Harness();
        var tx = h.PendingTransaction(250m, h.ApproverId);
        h.TransactionFound(tx);
        h.AccountFound(h.UserAccountId, h.UserAccount);
        var sut = h.CreateSut();

        var ex = await Assert.ThrowsAsync<ApplicationException>(
            () => sut.ApproveTransactionAsync(tx.Id, h.ApproverId));

        Assert.Contains("Four-Eyes Policy", ex.Message, StringComparison.Ordinal);
        h.Audit.Verify(a => a.RecordFinancialEventAsync(
            "APPROVAL_BLOCKED",
            h.OrgId,
            h.UserAccount.Name,
            tx.Amount,
            "4-Eyes Violation: Maker tried to approve own request.",
            h.ApproverId,
            null,
            tx.TenantId), Times.Once);
        h.Ledger.Verify(
            l => l.TransferAsync(
                It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<decimal>(),
                It.IsAny<string?>(), It.IsAny<Guid?>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()),
            Times.Never);
        Assert.Equal("Pending", tx.Status);
    }

    [Fact]
    public async Task ApproveTransaction_ValidRequest_TransfersUpdatesAuditsAndPublishes()
    {
        var h = new Harness();
        var tx = h.PendingTransaction(250m, "maker-7");
        h.TransactionFound(tx);
        h.AccountFound(h.UserAccountId, h.UserAccount);
        h.WalletFound(h.OrgId.ToString(), h.OrgWallet);
        var sut = h.CreateSut();

        var approved = await sut.ApproveTransactionAsync(tx.Id, h.ApproverId);

        Assert.True(approved);
        Assert.Equal("Approved", tx.Status);
        Assert.Equal(h.ApproverId, tx.ApproverId);
        Assert.NotNull(tx.ActionDate);

        h.Ledger.Verify(l => l.TransferAsync(
            h.OrgWallet.Id,
            h.UserAccount.Id,
            250m,
            It.IsAny<string?>(),
            It.IsAny<Guid?>(),
            It.IsAny<bool>(),
            It.IsAny<CancellationToken>()), Times.Once);
        h.Repo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        h.Audit.Verify(a => a.RecordFinancialEventAsync(
            "TRANSACTION_APPROVED",
            h.OrgId,
            h.UserAccount.Name,
            250m,
            It.Is<string>(label => label.Contains("Mother Account (", StringComparison.Ordinal)),
            h.ApproverId,
            It.IsAny<string?>(),
            h.OrgId.ToString()), Times.Once);
        h.Publisher.Verify(p => p.Publish(
            It.Is<TransactionApprovedEvent>(e => e.OrganizationId == h.OrgId && e.TransactionId == tx.Id),
            It.IsAny<CancellationToken>()), Times.Once);
        h.Cache.Verify(c => c.RemoveByPrefixAsync(RecentTransactionCache.KeyPrefix), Times.Once);
    }

    [Fact]
    public async Task ApproveTransaction_WhenLedgerReportsInsufficientBalance_PropagatesWithoutSaving()
    {
        var h = new Harness();
        var tx = h.PendingTransaction(900m, "maker-7");
        h.TransactionFound(tx);
        h.AccountFound(h.UserAccountId, h.UserAccount);
        h.WalletFound(h.OrgId.ToString(), h.OrgWallet);
        h.Ledger
            .Setup(l => l.TransferAsync(
                It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<decimal>(),
                It.IsAny<string?>(), It.IsAny<Guid?>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Insufficient wallet balance."));
        var sut = h.CreateSut();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => sut.ApproveTransactionAsync(tx.Id, h.ApproverId));

        Assert.Equal("Insufficient wallet balance.", ex.Message);
        Assert.Equal("Pending", tx.Status);
        h.Repo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        h.Publisher.Verify(
            p => p.Publish(It.IsAny<TransactionApprovedEvent>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task ApproveBatch_TotalExceedsWalletBalance_ThrowsWithoutApprovingAnything()
    {
        var h = new Harness();
        h.OrgWallet.Balance = 500m;
        var first = h.PendingTransaction(300m, "maker-1");
        var second = h.PendingTransaction(250m, "maker-2");
        h.Repo
            .Setup(r => r.GetTransactionsByBatchIdAsync(h.BatchId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { first, second });
        h.WalletFound(first.TenantId, h.OrgWallet);
        var sut = h.CreateSut();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => sut.ApproveBatchAsync(h.BatchId, h.ApproverId));

        Assert.Contains("Insufficient liquidity for full batch", ex.Message, StringComparison.Ordinal);
        Assert.Equal("Pending", first.Status);
        Assert.Equal("Pending", second.Status);
        h.Ledger.Verify(
            l => l.TransferAsync(
                It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<decimal>(),
                It.IsAny<string?>(), It.IsAny<Guid?>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()),
            Times.Never);
        h.Publisher.Verify(
            p => p.Publish(It.IsAny<BatchApprovedEvent>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task ApproveBatch_SufficientBalance_ApprovesOnlyPendingItemsAndPublishesOneBatchEvent()
    {
        var h = new Harness();
        h.OrgWallet.Balance = 1_000m;
        var first = h.PendingTransaction(150m, "maker-1");
        var second = h.PendingTransaction(250m, "maker-2");
        var alreadyApproved = h.PendingTransaction(999m, "maker-3");
        alreadyApproved.Status = "Approved";

        h.Repo
            .Setup(r => r.GetTransactionsByBatchIdAsync(h.BatchId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { first, second, alreadyApproved });
        h.WalletFound(first.TenantId, h.OrgWallet);
        h.WalletFound(h.OrgId.ToString(), h.OrgWallet);
        h.TransactionFound(first);
        h.TransactionFound(second);
        h.AccountFound(h.UserAccountId, h.UserAccount);
        var sut = h.CreateSut();

        var result = await sut.ApproveBatchAsync(h.BatchId, h.ApproverId);

        Assert.True(result);
        Assert.Equal("Approved", first.Status);
        Assert.Equal("Approved", second.Status);
        Assert.Equal(999m, alreadyApproved.Amount);
        Assert.Equal("Approved", alreadyApproved.Status);

        h.Ledger.Verify(l => l.TransferAsync(
            h.OrgWallet.Id,
            h.UserAccount.Id,
            It.Is<decimal>(amount => amount == 150m || amount == 250m),
            It.IsAny<string?>(),
            It.IsAny<Guid?>(),
            It.IsAny<bool>(),
            It.IsAny<CancellationToken>()), Times.Exactly(2));
        h.Publisher.Verify(p => p.Publish(
            It.Is<BatchApprovedEvent>(e =>
                e.BatchId == h.BatchId && e.OrganizationId == h.OrgId && e.ApproverId == h.ApproverId),
            It.IsAny<CancellationToken>()), Times.Once);
        h.Publisher.Verify(
            p => p.Publish(It.IsAny<TransactionApprovedEvent>(), It.IsAny<CancellationToken>()),
            Times.Never);
        h.Audit.Verify(a => a.RecordFinancialEventAsync(
            "BATCH_APPROVED",
            h.OrgId,
            "2 Cardholders (Bulk)",
            400m,
            It.IsAny<string>(),
            h.ApproverId,
            It.IsAny<string?>(),
            h.OrgId.ToString()), Times.Once);
    }

    [Fact]
    public async Task RejectTransaction_ValidPendingTransaction_SetsRejectionMetadataAndAudits()
    {
        var h = new Harness();
        var tx = h.PendingTransaction(125m, "maker-7");
        h.TransactionFound(tx);
        h.AccountFound(h.UserAccountId, h.UserAccount);
        var sut = h.CreateSut();

        var rejected = await sut.RejectTransactionAsync(tx.Id, h.ApproverId, "Duplicate request");

        Assert.True(rejected);
        Assert.Equal("Rejected", tx.Status);
        Assert.Equal("Duplicate request", tx.RejectionReason);
        Assert.Equal(h.ApproverId, tx.ApproverId);
        h.Audit.Verify(a => a.RecordFinancialEventAsync(
            "REJECTED",
            h.OrgId,
            "Acme Corp",
            125m,
            "Transaction Rejected: Duplicate request",
            h.ApproverId,
            It.Is<string>(s => s.Contains("Rejected by Approver", StringComparison.Ordinal)),
            h.OrgId.ToString()), Times.Once);
        h.Repo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task RejectBatch_RejectsPendingTransactionsAndPublishesSingleBatchEvent()
    {
        var h = new Harness();
        var first = h.PendingTransaction(100m, "maker-1");
        var second = h.PendingTransaction(200m, "maker-2");
        h.Repo
            .Setup(r => r.GetTransactionsByBatchIdAsync(h.BatchId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { first, second });
        h.TransactionFound(first);
        h.TransactionFound(second);
        h.AccountFound(h.UserAccountId, h.UserAccount);
        var sut = h.CreateSut();

        var result = await sut.RejectBatchAsync(h.BatchId, h.ApproverId, "Batch cancelled by maker");

        Assert.True(result);
        Assert.Equal("Rejected", first.Status);
        Assert.Equal("Rejected", second.Status);
        h.Audit.Verify(a => a.RecordFinancialEventAsync(
            "BATCH_REJECTED",
            h.OrgId,
            "2 Cardholders (Bulk)",
            300m,
            "Batch Rejected: Batch cancelled by maker",
            h.ApproverId,
            null,
            h.OrgId.ToString()), Times.Once);
        h.Publisher.Verify(p => p.Publish(
            It.Is<BatchRejectedEvent>(e =>
                e.BatchId == h.BatchId && e.Reason == "Batch cancelled by maker"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task RejectTransaction_RemovesTheCachedPendingQueryKey()
    {
        var h = new Harness();
        var cache = new InMemoryCache();
        var tx = h.PendingTransaction(125m, "maker-7");
        h.TransactionFound(tx);
        h.AccountFound(h.UserAccountId, h.UserAccount);
        h.Repo
            .Setup(r => r.GetOrganizationTransactionsAsync(
                h.OrgId, "Pending", 200, null, null, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { tx });
        var sut = h.CreateSut(cache);

        // Matches the 6-part key produced by GetOrganizationTransactionsAsync.
        var cacheKey = $"org-txns:{h.OrgId}:Pending:200:0:0:all";
        var pending = await sut.GetOrganizationTransactionsAsync(h.OrgId, "Pending", 200);
        Assert.Single(pending);
        Assert.True(cache.Contains(cacheKey));

        var rejected = await sut.RejectTransactionAsync(tx.Id, h.ApproverId, "Duplicate request");

        Assert.True(rejected);
        Assert.False(cache.Contains(cacheKey));
    }

    [Fact]
    public async Task RejectTransaction_PendingQueryNoLongerReturnsTheRejectedTransaction()
    {
        var h = new Harness();
        var cache = new InMemoryCache();
        var tx = h.PendingTransaction(175m, "maker-7");
        h.TransactionFound(tx);
        h.AccountFound(h.UserAccountId, h.UserAccount);
        // The repository honours the status filter, just like the real SQL query does.
        h.Repo
            .Setup(r => r.GetOrganizationTransactionsAsync(
                It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<int>(),
                It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => tx.Status == "Pending" ? new[] { tx } : Array.Empty<Transaction>());
        var sut = h.CreateSut(cache);

        var before = (await sut.GetOrganizationTransactionsAsync(h.OrgId, "Pending", 200)).ToList();
        Assert.Contains(before, d => d.Id == tx.Id);

        Assert.True(await sut.RejectTransactionAsync(tx.Id, h.ApproverId, "Duplicate request"));

        // Without prefix eviction this second read is served from the stale Pending cache.
        var after = (await sut.GetOrganizationTransactionsAsync(h.OrgId, "Pending", 200)).ToList();
        Assert.DoesNotContain(after, d => d.Id == tx.Id);
    }

    [Fact]
    public async Task RejectTransaction_SecondRejectOfNonPendingTransaction_IsAClearFailure()
    {
        var h = new Harness();
        var tx = h.PendingTransaction(125m, "maker-7");
        h.TransactionFound(tx);
        h.AccountFound(h.UserAccountId, h.UserAccount);
        var sut = h.CreateSut();

        Assert.True(await sut.RejectTransactionAsync(tx.Id, h.ApproverId, "Duplicate request"));
        Assert.False(await sut.RejectTransactionAsync(tx.Id, h.ApproverId, "Duplicate request"));

        Assert.Equal("Rejected", tx.Status);
        h.Audit.Verify(a => a.RecordFinancialEventAsync(
            It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<decimal>(),
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>()), Times.Once);
    }

    /// <summary>Real in-memory cache double so prefix eviction itself is under test.</summary>
    private sealed class InMemoryCache : ICacheService
    {
        private readonly Dictionary<string, object?> _store = new();

        public bool Contains(string key) => _store.ContainsKey(key);

        public Task<T?> GetAsync<T>(string key)
            => Task.FromResult(_store.TryGetValue(key, out var value) && value is T typed ? typed : default);

        public Task SetAsync<T>(string key, T value, TimeSpan? expiration = null)
        {
            _store[key] = value;
            return Task.CompletedTask;
        }

        public Task RemoveAsync(string key)
        {
            _store.Remove(key);
            return Task.CompletedTask;
        }

        public Task RemoveByPrefixAsync(string prefix)
        {
            foreach (var key in _store.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToList())
                _store.Remove(key);
            return Task.CompletedTask;
        }
    }

    private sealed class Harness
    {
        public Guid OrgId { get; } = Guid.NewGuid();
        public Guid BatchId { get; } = Guid.NewGuid();
        public Guid UserAccountId { get; } = Guid.NewGuid();
        public string ApproverId { get; } = "approver-1";
        public string TenantId { get; } = "holder-1";

        public Mock<IOrganizationRepository> Repo { get; } = new();
        public Mock<IAuditService> Audit { get; } = new();
        public Mock<IPublisher> Publisher { get; } = new();
        public Mock<ILedgerService> Ledger { get; } = new();
        public Mock<IIdentityService> Identity { get; } = new();
        public Mock<ICurrentUserService> CurrentUser { get; } = new();
        public Mock<ISystemAlertService> Alerts { get; } = new();
        public Mock<ILogger<OrganizationService>> Logger { get; } = new();
        public Mock<ICacheService> Cache { get; } = new();

        public Account UserAccount { get; }
        public Account OrgWallet { get; }

        public Harness()
        {
            UserAccount = new Account
            {
                Id = UserAccountId,
                Name = "Jane Holder",
                Balance = 100m,
                TenantId = TenantId
            };
            OrgWallet = new Account
            {
                Id = Guid.NewGuid(),
                Name = "Core Operations Wallet",
                Balance = 10_000m,
                TenantId = OrgId.ToString()
            };

            CurrentUser.SetupGet(u => u.IsApprover).Returns(true);
            CurrentUser.SetupGet(u => u.IsMaker).Returns(true);
            CurrentUser.SetupGet(u => u.UserId).Returns(ApproverId);
            CurrentUser.SetupGet(u => u.TenantId).Returns(OrgId.ToString());
            CurrentUser.SetupGet(u => u.OrganizationId).Returns(OrgId);

            Repo.Setup(r => r.ExecuteInTransactionAsync(It.IsAny<Func<Task<bool>>>(), It.IsAny<CancellationToken>()))
                .Returns<Func<Task<bool>>, CancellationToken>((action, _) => action());
            Repo.Setup(r => r.SaveChangesAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            Repo.Setup(r => r.GetByIdAsync(OrgId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Organization
                {
                    Id = OrgId,
                    Name = "Acme Corp",
                    AccountNumber = "6364112345678901"
                });

            Audit.Setup(a => a.RecordFinancialEventAsync(
                    It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<decimal>(),
                    It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>()))
                .Returns(Task.CompletedTask);

            Publisher.Setup(p => p.Publish(It.IsAny<TransactionApprovedEvent>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            Publisher.Setup(p => p.Publish(It.IsAny<BatchApprovedEvent>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            Publisher.Setup(p => p.Publish(It.IsAny<BatchRejectedEvent>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            Publisher.Setup(p => p.Publish(It.IsAny<object>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            Ledger.Setup(l => l.TransferAsync(
                    It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<decimal>(),
                    It.IsAny<string?>(), It.IsAny<Guid?>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            Identity.Setup(i => i.GetUserByIdAsync(It.IsAny<string>()))
                .ReturnsAsync((string id) => id switch
                {
                    _ when id == ApproverId => new UserDto
                    {
                        Id = ApproverId,
                        FirstName = "Alex",
                        LastName = "Approver",
                        Email = "approver@example.test",
                        OrganizationId = OrgId
                    },
                    _ when id == TenantId => new UserDto
                    {
                        Id = TenantId,
                        FirstName = "Jane",
                        LastName = "Holder",
                        Email = "holder@example.test",
                        AccountNumber = "6364198765432109",
                        OrganizationId = OrgId
                    },
                    _ => null
                });

            Cache.Setup(c => c.RemoveAsync(It.IsAny<string>())).Returns(Task.CompletedTask);
            Cache.Setup(c => c.RemoveByPrefixAsync(It.IsAny<string>())).Returns(Task.CompletedTask);

            Identity.Setup(i => i.GetUsersByIdsAsync(It.IsAny<IReadOnlyCollection<string>>()))
                .ReturnsAsync((IReadOnlyDictionary<string, UserDto>)new Dictionary<string, UserDto>());
            Repo.Setup(r => r.GetCardholdersByIdsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((IReadOnlyDictionary<Guid, Cardholder>)new Dictionary<Guid, Cardholder>());
            Repo.Setup(r => r.GetOrganizationsByIdsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((IReadOnlyDictionary<Guid, Organization>)new Dictionary<Guid, Organization>());
        }

        public OrganizationService CreateSut() => CreateSut(Cache.Object);

        public OrganizationService CreateSut(ICacheService cache) => new(
            Repo.Object,
            Audit.Object,
            Publisher.Object,
            Ledger.Object,
            Identity.Object,
            CurrentUser.Object,
            Alerts.Object,
            Logger.Object,
            cache);

        public Transaction PendingTransaction(decimal amount, string? makerId) => new()
        {
            Id = Guid.NewGuid(),
            Amount = amount,
            Date = DateTime.UtcNow,
            Label = "Allotment request",
            Category = "Subscriber Allotment",
            Status = "Pending",
            TenantId = TenantId,
            AccountId = UserAccountId,
            MakerId = makerId,
            OrganizationId = OrgId,
            BatchId = BatchId
        };

        public void TransactionFound(Transaction tx) =>
            Repo.Setup(r => r.GetTransactionByIdAsync(tx.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(tx);

        public void AccountFound(Guid accountId, Account account) =>
            Repo.Setup(r => r.GetAccountByIdAsync(accountId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(account);

        public void WalletFound(string tenantId, Account wallet) =>
            Repo.Setup(r => r.GetAccountByTenantIdAsync(tenantId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(wallet);
    }
}
