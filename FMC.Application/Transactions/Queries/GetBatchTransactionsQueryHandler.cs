using FMC.Application.Interfaces;
using FMC.Domain.Entities;
using FMC.Shared.DTOs;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace FMC.Application.Transactions.Queries;

public class GetBatchTransactionsQueryHandler : IRequestHandler<GetBatchTransactionsQuery, BatchDetailsResultDto>
{
    private readonly IApplicationDbContext _context;

    public GetBatchTransactionsQueryHandler(IApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<BatchDetailsResultDto> Handle(GetBatchTransactionsQuery request, CancellationToken cancellationToken)
    {
        // Deliberately no IgnoreQueryFilters here: the global tenant filters scope
        // every batch row to the caller, just as they do for the ledger.
        var query = _context.Transactions.AsNoTracking().Where(t => t.BatchId == request.BatchId);

        var summary = await query
            .GroupBy(t => 1)
            .Select(g => new { Count = g.Count(), TotalAmount = g.Sum(t => t.Amount) })
            .FirstOrDefaultAsync(cancellationToken);
        var statuses = await query
            .Select(t => t.Status)
            .Distinct()
            .OrderBy(s => s)
            .ToListAsync(cancellationToken);

        var page = Math.Max(1, request.Page);
        var pageSize = Math.Max(1, request.PageSize);
        var total = summary?.Count ?? 0;

        var rows = await query
            .OrderByDescending(t => t.ActionDate ?? t.Date)
            .ThenByDescending(t => t.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        // Resolve display names once for the page (no per-row lookups). Reference
        // lookups stay filter-free so a tenant's own counterparties still resolve.
        var tenantIds = rows.Select(t => t.TenantId).Where(id => !string.IsNullOrEmpty(id)).Distinct().ToList();
        var makerIds = rows.Select(t => t.MakerId).Where(id => !string.IsNullOrEmpty(id)).Distinct().ToList();
        var approverIds = rows.Select(t => t.ApproverId).Where(id => !string.IsNullOrEmpty(id)).Distinct().ToList();
        var userIds = tenantIds.Concat(makerIds).Concat(approverIds).Distinct().ToList();

        var orgs = await _context.Organizations.IgnoreQueryFilters()
            .Where(o => tenantIds.Contains(o.Id.ToString())).ToListAsync(cancellationToken);
        var users = await _context.Users.IgnoreQueryFilters()
            .Where(u => userIds.Contains(u.Id)).ToListAsync(cancellationToken);
        var cardholders = await _context.Cardholders.IgnoreQueryFilters()
            .Where(c => tenantIds.Contains(c.Id.ToString())).ToListAsync(cancellationToken);

        var orgMap = orgs.ToDictionary(o => o.Id.ToString(), o => o, StringComparer.OrdinalIgnoreCase);
        var userMap = users.ToDictionary(u => u.Id, u => u, StringComparer.OrdinalIgnoreCase);
        var cardholderMap = cardholders.ToDictionary(c => c.Id.ToString(), c => c, StringComparer.OrdinalIgnoreCase);

        return new BatchDetailsResultDto
        {
            BatchId = request.BatchId,
            Count = total,
            TotalAmount = summary?.TotalAmount ?? 0m,
            Statuses = statuses.Select(s => string.IsNullOrWhiteSpace(s) ? "Successful" : s).ToList(),
            Items = rows.Select(t => ToDto(t, orgMap, userMap, cardholderMap)).ToList(),
            TotalCount = total,
            Page = page,
            PageSize = pageSize
        };
    }

    private static TransactionDto ToDto(Transaction t,
        Dictionary<string, Organization> orgMap,
        Dictionary<string, ApplicationUser> userMap,
        Dictionary<string, Cardholder> cardholderMap)
    {
        string subscriber = "System Node";
        string? accountNumber = null;
        if (!string.IsNullOrEmpty(t.TenantId))
        {
            if (orgMap.TryGetValue(t.TenantId, out var org))
            {
                subscriber = org.Name;
                accountNumber = org.AccountNumber;
            }
            else if (userMap.TryGetValue(t.TenantId, out var user))
            {
                subscriber = $"{user.FirstName} {user.LastName}";
            }
            else if (cardholderMap.TryGetValue(t.TenantId, out var cardholder))
            {
                subscriber = $"{cardholder.FirstName} {cardholder.LastName}";
                accountNumber = cardholder.AccountNumber;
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
            Subscriber = subscriber,
            AccountNumber = accountNumber,
            Status = string.IsNullOrWhiteSpace(t.Status) ? "Successful" : t.Status,
            MakerName = !string.IsNullOrEmpty(t.MakerId) && userMap.TryGetValue(t.MakerId, out var maker)
                ? $"{maker.FirstName} {maker.LastName}" : "System",
            MakerId = t.MakerId,
            OrganizationId = t.OrganizationId,
            ActionDate = t.ActionDate,
            RejectionReason = t.RejectionReason,
            ApproverName = !string.IsNullOrEmpty(t.ApproverId) && userMap.TryGetValue(t.ApproverId, out var approver)
                ? $"{approver.FirstName} {approver.LastName}" : null,
            TenantId = t.TenantId,
            BatchId = t.BatchId
        };
    }
}
