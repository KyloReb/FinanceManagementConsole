using FMC.Application.Interfaces;
using FMC.Application.Organizations.Events;
using FMC.Application.Transactions;
using FMC.Application.Transactions.Commands;
using FMC.Domain.Entities;
using FMC.Shared.DTOs;
using MediatR;
using Microsoft.Extensions.Logging;
using Moq;

namespace FMC.Tests.Unit;

public class SubmitBulkTransactionCommandHandlerTests
{
    [Fact]
    public async Task Handle_SuccessfulBulkSubmit_InvalidatesRecentTransactionsCache()
    {
        var h = new Harness();

        var result = await h.CreateSut().Handle(h.ValidCommand(), CancellationToken.None);

        Assert.Equal(1, result.Submitted);
        h.Cache.Verify(c => c.RemoveByPrefixAsync(RecentTransactionCache.KeyPrefix), Times.Once);
    }

    [Fact]
    public async Task Handle_SuccessfulBulkSubmit_WritesCorrelationIdIntoBatchAuditDetails()
    {
        var h = new Harness();
        var correlationId = Guid.NewGuid();

        await h.CreateSut().Handle(h.ValidCommand(correlationId: correlationId), CancellationToken.None);

        h.Audit.Verify(a => a.RecordFinancialEventAsync(
            "BATCH_SUBMITTED",
            It.IsAny<Guid>(),
            It.IsAny<string>(),
            It.IsAny<decimal>(),
            It.IsAny<string>(),
            It.IsAny<string>(),
            It.Is<string>(details => details.Contains(correlationId.ToString(), StringComparison.Ordinal)),
            It.IsAny<string?>()), Times.Once);
    }

    [Fact]
    public async Task Handle_CacheInvalidationFailure_DoesNotFailCommittedBatch()
    {
        var h = new Harness();
        h.Cache
            .Setup(c => c.RemoveByPrefixAsync(It.IsAny<string>()))
            .ThrowsAsync(new InvalidOperationException("cache unavailable"));

        var result = await h.CreateSut().Handle(h.ValidCommand(), CancellationToken.None);

        Assert.Equal(1, result.Submitted);
        h.Repo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_BlockedBatch_DoesNotInvalidateCache()
    {
        var h = new Harness();
        var command = new SubmitBulkTransactionCommand(
            Harness.OrgId, "maker-1", "Maker One", true,
            new List<BulkTransactionRowDto>
            {
                new() { RowNumber = 1, CardNumber = "6364112345678901", Amount = 100m, ValidationError = "bad row" }
            });

        var result = await h.CreateSut().Handle(command, CancellationToken.None);

        Assert.Equal(0, result.Submitted);
        h.Audit.Verify(a => a.RecordBulkUploadEventAsync(
            It.Is<BulkUploadAuditEventDto>(e => e.EventType == "BATCH_SUBMIT_BLOCKED")), Times.Once);
        h.Repo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        h.Cache.Verify(c => c.RemoveByPrefixAsync(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task Handle_DuplicateBatch_DoesNotInvalidateCache()
    {
        var h = new Harness();
        h.Repo
            .Setup(r => r.ExistsTransactionWithIdempotencyKeyAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var result = await h.CreateSut().Handle(h.ValidCommand(idempotencyKey: "dup-key"), CancellationToken.None);

        Assert.Equal(0, result.Submitted);
        h.Repo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        h.Cache.Verify(c => c.RemoveByPrefixAsync(It.IsAny<string>()), Times.Never);
    }

    private sealed class Harness
    {
        public static readonly Guid OrgId = Guid.NewGuid();
        private static readonly Guid CardholderId = Guid.NewGuid();

        public Mock<IOrganizationRepository> Repo { get; } = new(MockBehavior.Loose);
        public Mock<IPublisher> Publisher { get; } = new(MockBehavior.Loose);
        public Mock<IAuditService> Audit { get; } = new(MockBehavior.Loose);
        public Mock<ICacheService> Cache { get; } = new(MockBehavior.Loose);
        private Mock<ILogger<SubmitBulkTransactionCommandHandler>> Logger { get; } = new(MockBehavior.Loose);

        public Harness()
        {
            Repo.Setup(r => r.GetAccountByCardNumberAsync(
                    It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Account
                {
                    Id = Guid.NewGuid(),
                    TenantId = CardholderId.ToString(),
                    Name = "Jane Holder"
                });
            Repo.Setup(r => r.AddTransactionAsync(It.IsAny<Transaction>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            Repo.Setup(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            Publisher.Setup(p => p.Publish(It.IsAny<BulkUploadSubmittedEvent>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            Audit.Setup(a => a.RecordFinancialEventAsync(
                    It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<decimal>(),
                    It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>()))
                .Returns(Task.CompletedTask);
            Audit.Setup(a => a.RecordBulkUploadEventAsync(It.IsAny<BulkUploadAuditEventDto>()))
                .Returns(Task.CompletedTask);
            Cache.Setup(c => c.RemoveByPrefixAsync(It.IsAny<string>()))
                .Returns(Task.CompletedTask);
        }

        public SubmitBulkTransactionCommandHandler CreateSut() =>
            new(Repo.Object, Publisher.Object, Audit.Object, Cache.Object, Logger.Object);

        public SubmitBulkTransactionCommand ValidCommand(string? idempotencyKey = null, Guid? correlationId = null) => new(
            OrgId, "maker-1", "Maker One", true,
            new List<BulkTransactionRowDto>
            {
                new() { RowNumber = 1, Subscriber = "Jane Holder", CardNumber = "6364112345678901", Amount = 100m }
            },
            idempotencyKey,
            correlationId ?? Guid.Empty);
    }
}
