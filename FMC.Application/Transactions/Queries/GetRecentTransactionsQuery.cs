using FMC.Shared.DTOs;
using MediatR;

namespace FMC.Application.Transactions.Queries;

public record GetRecentTransactionsQuery(
    int Count,
    DateTime? FromDate = null,
    DateTime? ToDate = null,
    string? Search = null,
    int Page = 1,
    int PageSize = 50) : IRequest<PagedTransactionResultDto>;
