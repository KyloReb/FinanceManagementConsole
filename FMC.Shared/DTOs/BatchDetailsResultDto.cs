namespace FMC.Shared.DTOs;

/// <summary>
/// One server-filtered page of the persisted rows of a single batch, together
/// with a whole-batch summary. Workbook bytes are never stored, so the rows and
/// totals are read from the Transactions table rather than an uploaded file.
/// </summary>
public sealed class BatchDetailsResultDto
{
    public Guid BatchId { get; set; }
    public int Count { get; set; }
    public decimal TotalAmount { get; set; }
    public List<string> Statuses { get; set; } = new();
    public List<TransactionDto> Items { get; set; } = new();
    public int TotalCount { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 50;
}
