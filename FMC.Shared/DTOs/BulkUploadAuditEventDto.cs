namespace FMC.Shared.DTOs;

/// <summary>
/// A forensic event emitted by the bulk upload workflow. The API derives the actor,
/// IP address and device from the authenticated request; callers never supply them.
/// </summary>
public sealed class BulkUploadAuditEventDto
{
    /// <summary>Correlation id shared by the upload, all row changes and the final commit.</summary>
    public Guid UploadCorrelationId { get; set; }

    /// <summary>Organization whose wallet the batch targets.</summary>
    public Guid OrganizationId { get; set; }

    /// <summary>Event name, e.g. BULK_FILE_UPLOADED or BULK_ROW_EDITED.</summary>
    public string EventType { get; set; } = string.Empty;

    /// <summary>Original workbook name (metadata only; the file itself is never stored).</summary>
    public string? FileName { get; set; }

    /// <summary>SHA-256 fingerprint of the uploaded bytes, used to identify repeat uploads.</summary>
    public string? Sha256 { get; set; }

    public long FileSizeBytes { get; set; }
    public int RowCount { get; set; }
    public int ValidCount { get; set; }
    public int InvalidCount { get; set; }
    public bool PasswordProtected { get; set; }

    /// <summary>Human-readable outcome or failure reason, never the workbook password.</summary>
    public string? Status { get; set; }

    /// <summary>Row snapshot before the change; card numbers are masked by the writer.</summary>
    public string? RowBefore { get; set; }

    /// <summary>Row snapshot after the change; card numbers are masked by the writer.</summary>
    public string? RowAfter { get; set; }

    /// <summary>Batch total when applicable, so audit events appear in the financial category.</summary>
    public decimal? Amount { get; set; }
}
