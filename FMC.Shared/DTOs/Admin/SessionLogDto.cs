namespace FMC.Shared.DTOs.Admin;

/// <summary>
/// One login session, paired from its audit login/logout events. Changes are
/// the audit-logged actions performed by the same user inside the session
/// window; amounts are signed so credits and debits net against each other.
/// </summary>
public sealed class SessionLogDto
{
    public Guid? SessionId { get; set; }
    public string UserId { get; set; } = "";
    public string UserName { get; set; } = "";
    public string? Organization { get; set; }
    public string? OrganizationId { get; set; }
    public DateTime LoginAt { get; set; }
    public DateTime? LogoutAt { get; set; }
    public string Status { get; set; } = "Active";
    public int DurationMinutes { get; set; }
    public decimal TotalAmount { get; set; }
    public string? IpAddress { get; set; }
    public string? Device { get; set; }
    public List<AuditLogDto> Changes { get; set; } = new();
}

/// <summary>Paged sessions plus the server-side total for the active filter.</summary>
public sealed class SessionLogResultDto
{
    public List<SessionLogDto> Items { get; set; } = new();
    public int TotalCount { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 50;
}
