using FMC.Shared.DTOs;

namespace FMC.Services.Api;

/// <summary>
/// Scoped service to maintain state during navigation between the Bulk Upload Dialog and the Full-Page Manager.
/// </summary>
public class BulkUploadStateService
{
    public List<BulkTransactionRowDto> PendingRows { get; set; } = new();
    public bool IsCredit { get; set; } = true;
    public Guid OrgId { get; set; }
    public string? OrganizationName { get; set; }

    /// <summary>Links every row change and the final commit to the source workbook upload.</summary>
    public Guid UploadCorrelationId { get; set; }
    public string? SourceFileName { get; set; }
    public string? Sha256 { get; set; }
}
