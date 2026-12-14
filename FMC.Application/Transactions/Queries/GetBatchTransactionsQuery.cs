using FMC.Shared.DTOs;
using MediatR;

namespace FMC.Application.Transactions.Queries;

/// <summary>
/// Requests a page of the transactions persisted for one batch plus the
/// summary of the whole batch. Tenant scoping is applied by EF query filters.
/// </summary>
public record GetBatchTransactionsQuery(Guid BatchId, int Page = 1, int PageSize = 50) : IRequest<BatchDetailsResultDto>;
