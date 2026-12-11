using FMC.Application.Interfaces;
using FMC.Shared.DTOs;
using MediatR;
using Microsoft.EntityFrameworkCore;
using FMC.Domain.Entities;

namespace FMC.Application.Transactions.Queries;

public class GetRecentTransactionsQueryHandler : IRequestHandler<GetRecentTransactionsQuery, PagedTransactionResultDto>
{
    private readonly IApplicationDbContext _context;
    private readonly ICacheService _cache;
    private readonly ICurrentUserService _currentUser;

    public GetRecentTransactionsQueryHandler(IApplicationDbContext context, ICacheService cache, ICurrentUserService currentUser)
    {
        _context = context;
        _cache = cache;
        _currentUser = currentUser;
    }

    public async Task<PagedTransactionResultDto> Handle(GetRecentTransactionsQuery request, CancellationToken cancellationToken)
    {
        var isDefault = !request.FromDate.HasValue && !request.ToDate.HasValue
            && string.IsNullOrWhiteSpace(request.Search)
            && request.Page <= 1 && request.PageSize == request.Count;

        var isGlobal = _currentUser.IsSuperAdmin || _currentUser.IsSuperAdminApprover;
        var scope = isGlobal
            ? "all"
            : $"t:{_currentUser.TenantId ?? "anon"}|o:{_currentUser.OrganizationId?.ToString() ?? "none"}";

        if (isDefault)
        {
            var cacheKey = RecentTransactionCache.BuildKey(request.Count, scope);
            var cached = await _cache.GetAsync<PagedTransactionResultDto>(cacheKey);
            // Defence in depth: never serve a cached list containing rows outside this caller's scope.
            if (cached != null && cached.Items.All(t => IsVisible(t, isGlobal))) return cached;
        }

        IQueryable<Transaction> query = _context.Transactions.AsNoTracking();

        if (request.FromDate.HasValue)
            query = query.Where(t => (t.ActionDate ?? t.Date) >= request.FromDate.Value);
        if (request.ToDate.HasValue)
            query = query.Where(t => (t.ActionDate ?? t.Date) <= request.ToDate.Value);

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim();
            var orgIds = await _context.Organizations.IgnoreQueryFilters()
                .Where(o => o.Name.Contains(term)).Select(o => o.Id.ToString()).ToListAsync(cancellationToken);
            var userIds = await _context.Users.IgnoreQueryFilters()
                .Where(u => (u.FirstName + " " + u.LastName).Contains(term) ||
                            (u.UserName != null && u.UserName.Contains(term)) ||
                            (u.Email != null && u.Email.Contains(term)))
                .Select(u => u.Id).ToListAsync(cancellationToken);
            var cardIds = await _context.Cardholders.IgnoreQueryFilters()
                .Where(c => (c.FirstName + " " + c.LastName).Contains(term) || c.AccountNumber.Contains(term))
                .Select(c => c.Id.ToString()).ToListAsync(cancellationToken);

            query = query.Where(t =>
                t.Label.Contains(term) || t.Category.Contains(term) || t.Status.Contains(term) ||
                (t.IdempotencyKey != null && t.IdempotencyKey.Contains(term)) ||
                orgIds.Contains(t.TenantId) || cardIds.Contains(t.TenantId) || userIds.Contains(t.TenantId) ||
                (t.MakerId != null && userIds.Contains(t.MakerId)) ||
                (t.ApproverId != null && userIds.Contains(t.ApproverId)));
        }

        // One seed per displayed row: a whole batch, or a single transaction.
        var batchSeeds = query
            .Where(t => (t.BatchId.HasValue && t.BatchId != Guid.Empty) || t.Category == "Bulk Allotment")
            .GroupBy(t => new { BatchKey = t.BatchId ?? Guid.Empty, t.Date })
            .Select(g => new SummarySeed
            {
                BatchKey = g.Key.BatchKey,
                Date = g.Key.Date,
                EffectiveDate = g.Max(t => t.ActionDate ?? t.Date),
                RepresentativeId = g.OrderByDescending(t => t.ActionDate ?? t.Date).Select(t => t.Id).FirstOrDefault(),
                SingleId = null
            });

        var singleSeeds = query
            .Where(t => !(t.BatchId.HasValue && t.BatchId != Guid.Empty) && t.Category != "Bulk Allotment")
            .Select(t => new SummarySeed
            {
                BatchKey = Guid.Empty,
                Date = t.Date,
                EffectiveDate = t.ActionDate ?? t.Date,
                RepresentativeId = t.Id,
                SingleId = t.Id
            });

        var seeds = batchSeeds.Concat(singleSeeds).OrderByDescending(s => s.EffectiveDate);
        var total = await seeds.CountAsync(cancellationToken);

        var page = Math.Max(1, request.Page);
        var pageSize = Math.Max(1, request.PageSize);
        var pageSeeds = await seeds.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);

        var batchIds = pageSeeds.Where(s => s.BatchKey != Guid.Empty).Select(s => s.BatchKey).Distinct().ToList();
        var emptyBatchDates = pageSeeds.Where(s => s.BatchKey == Guid.Empty && (s.SingleId ?? s.RepresentativeId) == Guid.Empty)
            .Select(s => s.Date).Distinct().ToList();
        var singleIds = pageSeeds.Select(s => s.SingleId ?? s.RepresentativeId).Distinct().ToList();

        var rows = await query
            .Where(t => (t.BatchId.HasValue && batchIds.Contains(t.BatchId.Value))
                     || singleIds.Contains(t.Id)
                     || (emptyBatchDates.Contains(t.Date) && t.Category == "Bulk Allotment"))
            .ToListAsync(cancellationToken);

        var wanted = new HashSet<string>(pageSeeds.Select(SeedKey));
        rows = rows.Where(t => wanted.Contains(SeedKey(new SummarySeed
        {
            BatchKey = t.BatchId ?? Guid.Empty,
            Date = t.Date,
            SingleId = (t.BatchId.HasValue && t.BatchId.Value != Guid.Empty) || t.Category == "Bulk Allotment" ? null : t.Id
        }))).ToList();

        // Pre-load reference data once for every row on this page (no N+1 lookups).
        var allTenantIds = rows.Select(t => t.TenantId).Where(id => !string.IsNullOrEmpty(id)).Distinct().ToList();
        var allMakerIds = rows.Select(t => t.MakerId).Where(id => !string.IsNullOrEmpty(id)).Distinct().ToList();
        var allApproverIds = rows.Select(t => t.ApproverId).Where(id => !string.IsNullOrEmpty(id)).Distinct().ToList();
        var allUserIds = allTenantIds.Concat(allMakerIds).Concat(allApproverIds).Distinct().ToList();

        var orgs = await _context.Organizations.IgnoreQueryFilters()
            .Where(o => allTenantIds.Contains(o.Id.ToString())).ToListAsync(cancellationToken);
        var orgMap = orgs.ToDictionary(o => o.Id.ToString(), o => o, StringComparer.OrdinalIgnoreCase);

        var users = await _context.Users.IgnoreQueryFilters()
            .Where(u => allUserIds.Contains(u.Id)).ToListAsync(cancellationToken);
        var userMap = users.ToDictionary(u => u.Id, u => u, StringComparer.OrdinalIgnoreCase);

        var cardholders = await _context.Cardholders.IgnoreQueryFilters()
            .Where(c => allTenantIds.Contains(c.Id.ToString())).ToListAsync(cancellationToken);
        var cardholderMap = cardholders.ToDictionary(c => c.Id.ToString(), c => c, StringComparer.OrdinalIgnoreCase);

        var rowsByKey = rows.GroupBy(SeedKeyFromTransaction).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);

        var items = new List<TransactionDto>(pageSeeds.Count);
        foreach (var seed in pageSeeds)
        {
            if (!rowsByKey.TryGetValue(SeedKey(seed), out var groupRows) || groupRows.Count == 0) continue;

            var isBatch = seed.BatchKey != Guid.Empty || (seed.SingleId ?? seed.RepresentativeId) == Guid.Empty;
            if (isBatch)
            {
                var rep = groupRows.OrderByDescending(t => t.ActionDate ?? t.Date).First();
                var statuses = groupRows.Select(t => t.Status).Distinct().ToList();
                var batchStatus = statuses.Count == 1
                    ? statuses[0]
                    : groupRows.All(t => t.Status == "Approved") ? "Approved"
                    : groupRows.All(t => t.Status == "Rejected") ? "Rejected"
                    : groupRows.Any(t => t.Status == "Pending") ? "Pending"
                    : "Mixed";

                items.Add(new TransactionDto
                {
                    Id = rep.Id,
                    Date = seed.Date,
                    Amount = groupRows.Sum(t => t.Amount),
                    Label = rep.Label,
                    AccountId = rep.AccountId,
                    Category = "Bulk Allotment",
                    Subscriber = groupRows.Count == 1 && !string.IsNullOrEmpty(rep.TenantId)
                        ? ResolveSubscriber(rep, orgMap, userMap, cardholderMap) + " (Bulk)"
                        : $"{groupRows.Count} Cardholders (Bulk)",
                    AccountNumber = "BATCH_SUMMARY",
                    Status = batchStatus,
                    MakerName = rep.MakerId != null && userMap.TryGetValue(rep.MakerId, out var maker)
                        ? $"{maker.FirstName} {maker.LastName}" : "System",
                    MakerId = rep.MakerId,
                    OrganizationId = rep.OrganizationId,
                    ActionDate = rep.ActionDate,
                    RejectionReason = rep.RejectionReason,
                    ApproverName = rep.ApproverId != null && userMap.TryGetValue(rep.ApproverId, out var approver)
                        ? $"{approver.FirstName} {approver.LastName}" : null,
                    BatchId = seed.BatchKey == Guid.Empty ? null : seed.BatchKey,
                    SubTransactions = groupRows.Select(t => ToDto(t, orgMap, userMap, cardholderMap)).ToList()
                });
            }
            else
            {
                items.Add(ToDto(groupRows.First(), orgMap, userMap, cardholderMap));
            }
        }

        var result = new PagedTransactionResultDto
        {
            Items = items,
            TotalCount = total,
            Page = page,
            PageSize = pageSize
        };

        if (isDefault)
        {
            await _cache.SetAsync(RecentTransactionCache.BuildKey(request.Count, scope), result, TimeSpan.FromMinutes(2));
        }

        return result;
    }

    private bool IsVisible(TransactionDto t, bool isGlobal)
    {
        if (isGlobal) return true;
        var tenant = _currentUser.TenantId;
        return (!string.IsNullOrEmpty(tenant) && (t.TenantId == tenant || t.OrganizationId?.ToString() == tenant))
            || (_currentUser.OrganizationId.HasValue && t.OrganizationId == _currentUser.OrganizationId);
    }

    private static string SeedKey(SummarySeed seed) => seed.BatchKey != Guid.Empty
        ? $"b:{seed.BatchKey}:{seed.Date.Ticks}"
        : (seed.SingleId ?? seed.RepresentativeId) != Guid.Empty
            ? $"s:{seed.SingleId ?? seed.RepresentativeId}"
            : $"e:{seed.Date.Ticks}";

    private static string SeedKeyFromTransaction(Transaction t) => SeedKey(new SummarySeed
    {
        BatchKey = t.BatchId ?? Guid.Empty,
        Date = t.Date,
        SingleId = (t.BatchId.HasValue && t.BatchId.Value != Guid.Empty) || t.Category == "Bulk Allotment" ? null : t.Id
    });

    private static string ResolveSubscriber(Transaction t,
        Dictionary<string, Organization> orgMap,
        Dictionary<string, ApplicationUser> userMap,
        Dictionary<string, Cardholder> cardholderMap)
    {
        if (string.IsNullOrEmpty(t.TenantId)) return "System Node";
        if (orgMap.TryGetValue(t.TenantId, out var org)) return org.Name;
        if (userMap.TryGetValue(t.TenantId, out var user)) return $"{user.FirstName} {user.LastName}";
        if (cardholderMap.TryGetValue(t.TenantId, out var cardholder)) return $"{cardholder.FirstName} {cardholder.LastName}";
        return "System Node";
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

    private sealed class SummarySeed
    {
        public Guid BatchKey { get; set; }
        public DateTime Date { get; set; }
        public DateTime EffectiveDate { get; set; }
        public Guid RepresentativeId { get; set; }
        public Guid? SingleId { get; set; }
    }
}
