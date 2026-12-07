using FMC.Application.Interfaces;
using FMC.Shared.DTOs;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace FMC.Application.Transactions.Queries;

public record GetUserTransactionsQuery(string TenantId, int Count) : IRequest<List<TransactionDto>>;

public class GetUserTransactionsQueryHandler : IRequestHandler<GetUserTransactionsQuery, List<TransactionDto>>
{
    private readonly IApplicationDbContext _context;

    public GetUserTransactionsQueryHandler(IApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<List<TransactionDto>> Handle(GetUserTransactionsQuery request, CancellationToken cancellationToken)
    {
        // Transactions are read only inside the requested tenant's economic sphere.
        var transactions = await _context.Transactions
            .IgnoreQueryFilters()
            .Where(t => t.TenantId == request.TenantId)
            .OrderByDescending(t => t.Date)
            .Take(request.Count)
            .Select(t => new
            {
                t.Id,
                t.Date,
                t.Amount,
                t.Label,
                t.AccountId,
                t.Category,
                t.Status,
                t.MakerId,
                t.OrganizationId,
                t.BatchId,
                t.TenantId
            })
            .ToListAsync(cancellationToken);

        // Resolve subscriber names and account numbers in two batched queries
        // instead of per-row lookups. These values also feed the activity exports.
        var tenantIds = transactions
            .Where(t => Guid.TryParse(t.TenantId, out _))
            .Select(t => Guid.Parse(t.TenantId))
            .Distinct()
            .ToList();
        var cardholders = await _context.Cardholders.IgnoreQueryFilters()
            .Where(c => tenantIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, cancellationToken);
        var organizations = await _context.Organizations
            .Where(o => tenantIds.Contains(o.Id))
            .ToDictionaryAsync(o => o.Id, cancellationToken);

        return transactions.Select(t =>
        {
            string subscriber = "N/A";
            string? accountNumber = null;
            if (Guid.TryParse(t.TenantId, out var tenantId))
            {
                if (cardholders.TryGetValue(tenantId, out var cardholder))
                {
                    subscriber = $"{cardholder.FirstName} {cardholder.LastName}".Trim();
                    accountNumber = cardholder.AccountNumber;
                }
                else if (organizations.TryGetValue(tenantId, out var organization))
                {
                    subscriber = organization.Name;
                    accountNumber = organization.AccountNumber;
                }
            }

            return new TransactionDto
            {
                Id = t.Id,
                Date = t.Date,
                Amount = t.Amount,
                Label = t.Label,
                AccountId = t.AccountId,
                Category = t.Category,
                Status = t.Status,
                MakerId = t.MakerId,
                OrganizationId = t.OrganizationId,
                BatchId = t.BatchId,
                Subscriber = subscriber,
                AccountNumber = accountNumber
            };
        }).ToList();
    }
}
