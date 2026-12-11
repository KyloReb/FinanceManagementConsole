using FMC.Application.Interfaces;
using FMC.Application.Transactions;
using FMC.Application.Transactions.Commands;
using FMC.Shared.DTOs;
using Microsoft.Extensions.Logging;
using Moq;

namespace FMC.Tests.Unit;

public class AddTransactionCommandHandlerTests
{
    private static AddTransactionCommand Command() => new(new TransactionDto
    {
        Label = "Manual credit",
        Amount = 100m,
        Category = "Manual",
        Status = "Pending"
    });

    [Fact]
    public async Task Handle_SuccessfulAdd_InvalidatesRecentTransactionsCache()
    {
        using var db = TestDb.CreateContext();
        var cache = new Mock<ICacheService>(MockBehavior.Strict);
        cache.Setup(c => c.RemoveByPrefixAsync(RecentTransactionCache.KeyPrefix))
            .Returns(Task.CompletedTask);
        var handler = new AddTransactionCommandHandler(
            db, cache.Object, new Mock<ILogger<AddTransactionCommandHandler>>(MockBehavior.Loose).Object);

        var id = await handler.Handle(Command(), CancellationToken.None);

        Assert.NotEqual(Guid.Empty, id);
        Assert.Single(db.Transactions);
        cache.Verify(c => c.RemoveByPrefixAsync(RecentTransactionCache.KeyPrefix), Times.Once);
        cache.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Handle_CacheInvalidationFailure_DoesNotFailCommittedTransaction()
    {
        using var db = TestDb.CreateContext();
        var cache = new Mock<ICacheService>(MockBehavior.Strict);
        cache.Setup(c => c.RemoveByPrefixAsync(It.IsAny<string>()))
            .ThrowsAsync(new InvalidOperationException("cache unavailable"));
        var handler = new AddTransactionCommandHandler(
            db, cache.Object, new Mock<ILogger<AddTransactionCommandHandler>>(MockBehavior.Loose).Object);

        var id = await handler.Handle(Command(), CancellationToken.None);

        Assert.NotEqual(Guid.Empty, id);
        Assert.Single(db.Transactions);
    }
}
