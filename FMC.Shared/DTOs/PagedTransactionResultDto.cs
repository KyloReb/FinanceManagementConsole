namespace FMC.Shared.DTOs;

/// <summary>A page of transaction rows plus the server-side total for the active filter.</summary>
public sealed class PagedTransactionResultDto
{
    public List<TransactionDto> Items { get; set; } = new();
    public int TotalCount { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 50;
}
