namespace FMC.Shared.DTOs;

/// <summary>
/// Parsed rows plus the metadata needed to correlate every later audit event with this upload.
/// The workbook itself is never returned or stored.
/// </summary>
public sealed class BulkUploadParseResultDto
{
    public List<BulkTransactionRowDto> Rows { get; set; } = new();
    public Guid UploadCorrelationId { get; set; }
    public string FileName { get; set; } = string.Empty;
    public string Sha256 { get; set; } = string.Empty;
    public long FileSizeBytes { get; set; }
}
