using FMC.Application.Interfaces;

namespace FMC.Application.Transactions;

/// <summary>
/// Single source of truth for the recent-transactions cache keys written by
/// <see cref="Queries.GetRecentTransactionsQueryHandler"/> (used by /transactions).
/// Any command that adds or changes a transaction must call
/// <see cref="InvalidateAsync"/> after committing, otherwise the 2-minute cached
/// list keeps showing stale data even though Audit Trail and Pending Requests update.
/// </summary>
public static class RecentTransactionCache
{
    /// <summary>Prefix shared by every recent-transactions key (e.g. <c>RecentTransactions_50</c>).</summary>
    public const string KeyPrefix = "RecentTransactions_";

    /// <summary>
    /// Builds a tenant-scoped cache key. The query itself is tenant-filtered, so the
    /// scope MUST be part of the key or one tenant can read another tenant's cached list.
    /// Superadmins use the explicit "all" scope.
    /// </summary>
    public static string BuildKey(int count, string scope) => $"{KeyPrefix}{scope}_{count}";

    /// <summary>
    /// Evicts every recent-transactions list regardless of the requested count, so
    /// callers do not have to track which counts have been cached.
    /// </summary>
    public static Task InvalidateAsync(this ICacheService cache) => cache.RemoveByPrefixAsync(KeyPrefix);
}
