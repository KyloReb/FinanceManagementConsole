using FMC.Domain.Common;

namespace FMC.Domain.Entities;

/// <summary>
/// A centralized logging schema representing all application lifecycle and security events.
/// </summary>
public class AuditLog : ITenantEntity
{
    /// <summary>
    /// Auto-incrementing primary key for tracking log sequence chronologically.
    /// </summary>
    public long Id { get; set; }

    /// <summary>
    /// Tenant identifier for data isolation.
    /// </summary>
    public string TenantId { get; set; } = string.Empty;

    /// <summary>
    /// User performing the secure action, strictly null if anonymous boundary.
    /// </summary>
    public string? UserId { get; set; }

    /// <summary>
    /// Correlates a login with its logout. Generated at login, carried in the
    /// access token and refresh-token record, and null for legacy events.
    /// </summary>
    public Guid? SessionId { get; set; }

    /// <summary>
    /// Categorical intent label describing the action (e.g., Login, OtpSent, OtpFailed).
    /// </summary>
    public string Action { get; set; } = string.Empty;

    /// <summary>
    /// The physical table or context classification altered by the action.
    /// </summary>
    public string? EntityType { get; set; }

    /// <summary>
    /// The physical database ID of the altered entity context.
    /// </summary>
    public string? EntityId { get; set; }

    /// <summary>
    /// Snapshot of the entity name at the time of the action (e.g., Organization Name).
    /// </summary>
    public string? EntityName { get; set; }

    /// <summary>
    /// Financial adjustment amount, if applicable.
    /// </summary>
    public decimal? Amount { get; set; }

    /// <summary>
    /// User-provided note or label for the action.
    /// </summary>
    public string? Label { get; set; }

    /// <summary>
    /// Friendly name or identifier of the user who performed the action (for human-readable audit trails).
    /// </summary>
    public string? PerformedBy { get; set; }

    /// <summary>
    /// Serialized JSON string preserving dynamic metadata context.
    /// </summary>
    public string? Details { get; set; }

    /// <summary>
    /// Parsed device or user-agent label identifying the hardware/software boundary.
    /// </summary>
    public string? Device { get; set; }

    /// <summary>
    /// Telemetry IP Address for geographic security bounding.
    /// </summary>
    public string? IpAddress { get; set; }

    /// <summary>
    /// Timestamp declaring immediately when the log action was committed to the datastore.
    /// </summary>
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
