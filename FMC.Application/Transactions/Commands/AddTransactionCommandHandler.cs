using FMC.Application.Interfaces;
using FMC.Domain.Entities;
using MediatR;
using Microsoft.Extensions.Logging;

namespace FMC.Application.Transactions.Commands;

public class AddTransactionCommandHandler : IRequestHandler<AddTransactionCommand, Guid>
{
    private readonly IApplicationDbContext _context;
    private readonly ICacheService _cache;
    private readonly ILogger<AddTransactionCommandHandler> _logger;

    public AddTransactionCommandHandler(
        IApplicationDbContext context,
        ICacheService cache,
        ILogger<AddTransactionCommandHandler> logger)
    {
        _context = context;
        _cache = cache;
        _logger = logger;
    }

    public async Task<Guid> Handle(AddTransactionCommand request, CancellationToken cancellationToken)
    {
        var entity = new Transaction
        {
            Id = Guid.NewGuid(),
            Date = request.Transaction.Date,
            Amount = request.Transaction.Amount,
            Label = request.Transaction.Label,
            AccountId = request.Transaction.AccountId,
            Category = request.Transaction.Category,
            Status = request.Transaction.Status
        };

        _context.Transactions.Add(entity);
        await _context.SaveChangesAsync(cancellationToken);

        // Keep the cached /transactions list in step with the write. Cache is best-effort:
        // a failure here must not turn a committed transaction into a reported failure.
        try
        {
            await _cache.InvalidateAsync();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to invalidate recent transactions cache after adding transaction {Id}", entity.Id);
        }

        return entity.Id;
    }
}
