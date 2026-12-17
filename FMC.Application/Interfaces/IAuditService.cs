using System.Collections.Generic;
using System.Threading.Tasks;

namespace FMC.Application.Interfaces;

public interface IAuditService
{
    Task RecordAuthEventAsync(string action, string? userId, string ipAddress, string device, string details, Guid? sessionId = null);
    
    Task RecordFinancialEventAsync(string action, Guid entityId, string entityName, decimal amount, string label, string performedBy, string? details = null, string? tenantId = null, string? userId = null);

    /// <summary>Appends a bulk-upload forensic event with server-derived actor and telemetry.</summary>
    Task RecordBulkUploadEventAsync(FMC.Shared.DTOs.BulkUploadAuditEventDto bulkEvent);

    /// <summary>Returns auth events for a single user, used by non-admin profile views.</summary>
    Task<List<FMC.Shared.DTOs.Admin.AuditLogDto>> GetAuthLogsForUserAsync(string userId);
    
    Task<List<FMC.Shared.DTOs.Admin.AuditLogDto>> GetAuthLogsAsync();
    
    Task<List<FMC.Shared.DTOs.Admin.AuditLogDto>> GetRecentLogsAsync(int count = 20, string? category = null, string? tenantId = null);
    
    Task<FMC.Shared.DTOs.Admin.AuditLogSearchResultDto> SearchLogsAsync(FMC.Shared.DTOs.Admin.AuditLogQueryDto query);

    /// <summary>Returns paged login sessions with the changes recorded inside each.</summary>
    Task<FMC.Shared.DTOs.Admin.SessionLogResultDto> GetSessionsAsync(FMC.Shared.DTOs.Admin.AuditLogQueryDto query);
}
