using FMC.Application.Audit;
using FMC.Application.Interfaces;
using FMC.Domain.Entities;
using FMC.Shared.DTOs;
using FMC.Shared.DTOs.Admin;
using System.Security.Claims;
using System.Text.Json;
using FMC.Shared.Time;
using Microsoft.EntityFrameworkCore;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;

namespace FMC.Infrastructure.Services;

public class AuditService : IAuditService
{
    private readonly IApplicationDbContext _context;
    private readonly Microsoft.AspNetCore.Identity.UserManager<ApplicationUser> _userManager;
    private readonly ISystemAlertService _alertService;
    private readonly Microsoft.AspNetCore.Http.IHttpContextAccessor _httpContextAccessor;
    private readonly ICacheService _cacheService;

    public AuditService(IApplicationDbContext context, Microsoft.AspNetCore.Identity.UserManager<ApplicationUser> userManager, ISystemAlertService alertService, Microsoft.AspNetCore.Http.IHttpContextAccessor httpContextAccessor, ICacheService cacheService)
    {
        _context = context;
        _userManager = userManager;
        _alertService = alertService;
        _httpContextAccessor = httpContextAccessor;
        _cacheService = cacheService;
    }

    private string GetDeviceName(string? ua)
    {
        if (string.IsNullOrEmpty(ua)) return "System/Internal";
        
        // If it was resolved as a Machine Name (started by our loopback logic in AuditService)
        if (!ua.Contains("Mozilla/") && !ua.Contains("Postman")) return ua;

        string os = "Other OS";
        if (ua.Contains("Windows NT 10.0", StringComparison.OrdinalIgnoreCase)) os = "Windows 10/11";
        else if (ua.Contains("Windows NT 6.3", StringComparison.OrdinalIgnoreCase)) os = "Windows 8.1";
        else if (ua.Contains("Windows NT 6.2", StringComparison.OrdinalIgnoreCase)) os = "Windows 8";
        else if (ua.Contains("Windows NT 6.1", StringComparison.OrdinalIgnoreCase)) os = "Windows 7";
        else if (ua.Contains("Android", StringComparison.OrdinalIgnoreCase)) os = "Android";
        else if (ua.Contains("iPhone", StringComparison.OrdinalIgnoreCase)) os = "iOS (iPhone)";
        else if (ua.Contains("iPad", StringComparison.OrdinalIgnoreCase)) os = "iOS (iPad)";
        else if (ua.Contains("Macintosh", StringComparison.OrdinalIgnoreCase)) os = "macOS";
        else if (ua.Contains("Linux", StringComparison.OrdinalIgnoreCase)) os = "Linux";

        string browser = "Unknown Browser";
        if (ua.Contains("Edg/", StringComparison.OrdinalIgnoreCase)) browser = "MS Edge";
        else if (ua.Contains("Chrome/", StringComparison.OrdinalIgnoreCase)) browser = "Chrome";
        else if (ua.Contains("Firefox/", StringComparison.OrdinalIgnoreCase)) browser = "Firefox";
        else if (ua.Contains("Safari/", StringComparison.OrdinalIgnoreCase) && !ua.Contains("Chrome", StringComparison.OrdinalIgnoreCase)) browser = "Safari";
        else if (ua.Contains("Postman", StringComparison.OrdinalIgnoreCase)) browser = "Postman";

        return $"{browser} on {os}";
    }

    public async Task RecordAuthEventAsync(string action, string? userId, string ipAddress, string device, string details, Guid? sessionId = null)
    {
        // Intelligent Device Resolution: For loopback addresses (localhost/dev), resolve the actual machine name.
        // For remote traffic, fall back to the provided user-agent for forensic parsing.
        string resolvedDevice = device;
        if (ipAddress == "::1" || ipAddress == "127.0.0.1" || ipAddress == "localhost")
        {
            try { resolvedDevice = $"{Environment.MachineName} (Local)"; } catch { }
        }
        else
        {
            resolvedDevice = GetDeviceName(device);
        }

        if (action.Contains("Failed", StringComparison.OrdinalIgnoreCase))
        {
            var cutoff = DateTime.UtcNow.AddMinutes(-15);
            var recentFailures = await _context.AuditLogs
                .CountAsync(a => a.IpAddress == ipAddress && a.Action.Contains("Failed") && a.CreatedAt >= cutoff);

            if (recentFailures >= 2)
            {
                await _alertService.RaiseAlertAsync(
                    "Identity Security Incident", 
                    $"Brute-force vector: Multiple authentication failures ({recentFailures + 1} attempts) detected from {ipAddress}. Target Account: {userId ?? "Anonymous"}. Boundary: {resolvedDevice}", 
                    AlertSeverity.Security, 
                    ipAddress, 
                    "Auth"
                );
            }
        }

        string tenantId = "SYSTEM";
        string? performedBy = null;
        string? entityName = null;

        if (!string.IsNullOrEmpty(userId))
        {
            var user = await _userManager.Users.Include(u => u.OrganizationInfo)
                .FirstOrDefaultAsync(u => u.Id == userId || u.UserName == userId);
            
            if (user != null)
            {
                performedBy = user.UserName;
                if (user.OrganizationInfo != null)
                {
                    tenantId = user.OrganizationInfo.Id.ToString();
                    entityName = user.OrganizationInfo.Name;
                }
                else
                {
                    entityName = user.Organization ?? "System";
                }
            }
            else 
            {
                 performedBy = userId;
                 tenantId = userId;
            }
        }

        var log = new AuditLog
        {
            UserId = userId,
            SessionId = sessionId,
            TenantId = tenantId,
            Action = action,
            IpAddress = ipAddress,
            Device = resolvedDevice,
            Details = details,
            CreatedAt = DateTime.UtcNow,
            PerformedBy = performedBy,
            EntityName = entityName
        };

        _context.AuditLogs.Add(log);
        await _context.SaveChangesAsync();
        await InvalidateRecentCacheAsync();
    }

    /// <summary>Appends a bulk-upload forensic event. Actor and telemetry come from the request context.</summary>
    public async Task RecordBulkUploadEventAsync(BulkUploadAuditEventDto bulkEvent)
    {
        var (rawIp, resolvedDevice) = ResolveTelemetry();
        var httpUser = _httpContextAccessor.HttpContext?.User;
        var userId = httpUser?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        var performedBy = httpUser?.FindFirst(ClaimTypes.Name)?.Value
                          ?? httpUser?.Identity?.Name
                          ?? userId
                          ?? "System";

        var details = JsonSerializer.Serialize(new
        {
            bulkEvent.UploadCorrelationId,
            bulkEvent.FileName,
            bulkEvent.Sha256,
            bulkEvent.FileSizeBytes,
            bulkEvent.RowCount,
            bulkEvent.ValidCount,
            bulkEvent.InvalidCount,
            bulkEvent.PasswordProtected,
            bulkEvent.Status,
            bulkEvent.RowBefore,
            bulkEvent.RowAfter,
            recordedAt = FmcDateTime.UtcNow
        });

        var log = new AuditLog
        {
            Action = bulkEvent.EventType,
            EntityType = "BulkUpload",
            EntityId = bulkEvent.UploadCorrelationId.ToString(),
            EntityName = string.IsNullOrWhiteSpace(bulkEvent.FileName) ? "Bulk Upload" : bulkEvent.FileName,
            Amount = bulkEvent.Amount,
            Label = bulkEvent.Status ?? bulkEvent.EventType,
            PerformedBy = performedBy,
            UserId = userId,
            Details = details,
            CreatedAt = FmcDateTime.UtcNow,
            TenantId = bulkEvent.OrganizationId == Guid.Empty ? "FINANCIAL" : bulkEvent.OrganizationId.ToString(),
            IpAddress = rawIp,
            Device = resolvedDevice
        };

        _context.AuditLogs.Add(log);
        await _context.SaveChangesAsync();
        await InvalidateRecentCacheAsync();
    }

    /// <summary>Auth events scoped to one user, for non-admin profile views.</summary>
    public async Task<List<AuditLogDto>> GetAuthLogsForUserAsync(string userId)
    {
        var authActions = new[] { "Login Success", "Login Failed", "Logout", "Password Reset", "Password Changed", "Registration" };
        var logs = await _context.AuditLogs.IgnoreQueryFilters()
            .Where(a => a.UserId == userId && (a.Action == "Login" || authActions.Contains(a.Action)))
            .OrderByDescending(a => a.CreatedAt)
            .Take(200)
            .ToListAsync();

        return logs.Select(log => new AuditLogDto
        {
            Id = log.Id,
            UserId = log.UserId,
            SessionId = log.SessionId,
            UserName = log.PerformedBy ?? userId,
            Action = log.Action,
            IpAddress = log.IpAddress,
            Device = log.Device,
            Details = log.Details,
            CreatedAt = NormalizeCreatedAt(log.CreatedAt),
            Organization = log.EntityName
        }).ToList();
    }

    private (string Ip, string Device) ResolveTelemetry()
    {
        var rawIp = _httpContextAccessor.HttpContext?.Connection?.RemoteIpAddress?.ToString() ?? "System";
        // Blazor Server calls the API from the UI host. Honour the forwarded browser IP only
        // from a loopback caller; any other caller would otherwise be able to spoof telemetry.
        if (rawIp is "::1" or "127.0.0.1" or "0.0.0.1"
            && _httpContextAccessor.HttpContext?.Request.Headers.TryGetValue("X-FMC-Client-IP", out var forwarded) == true
            && System.Net.IPAddress.TryParse(forwarded.ToString(), out var parsedIp))
        {
            rawIp = parsedIp.ToString();
        }
        if (rawIp == "::1" || rawIp == "127.0.0.1") rawIp = "127.0.0.1 (Localhost)";
        var rawUserAgent = _httpContextAccessor.HttpContext?.Request?.Headers["User-Agent"].ToString();
        var device = string.IsNullOrEmpty(rawUserAgent) ? "System Initiated" : GetDeviceName(rawUserAgent);
        return (rawIp, device);
    }

    private async Task InvalidateRecentCacheAsync()
    {
        await _cacheService.RemoveByPrefixAsync("RecentAuditLogs_");
    }

    public async Task<List<AuditLogDto>> GetAuthLogsAsync()
    {
        // Now filtering for the new Action strings we might use, or all auth-related actions.
        var authActions = new[] { "Login Success", "Login Failed", "Logout", "Password Reset", "Password Changed", "Registration" };

        var logs = await _context.AuditLogs
            .IgnoreQueryFilters() // SuperAdmin needs to see global history
            .Where(a => a.Action == "Login" || authActions.Contains(a.Action)) // Keep "Login" for backward compatibility
            .OrderByDescending(a => a.CreatedAt)
            .Take(500)
            .ToListAsync();

        var dtos = new List<AuditLogDto>();
        foreach (var log in logs)
        {
            var user = log.UserId != null && log.UserId != "current" 
                ? await _userManager.Users.Include(u => u.OrganizationInfo)
                    .FirstOrDefaultAsync(u => u.Id == log.UserId || u.UserName == log.UserId) 
                : null;
                
            dtos.Add(new AuditLogDto
            {
                Id = log.Id,
                UserId = log.UserId,
                SessionId = log.SessionId,
                UserName = user?.UserName ?? "Unknown",
                Action = log.Action,
                IpAddress = log.IpAddress,
                Device = log.Device,
                Organization = !string.IsNullOrWhiteSpace(user?.OrganizationInfo?.Name) 
                    ? user.OrganizationInfo.Name 
                    : (!string.IsNullOrWhiteSpace(user?.Organization) ? user.Organization : (user != null ? "N/A" : "Guest/System")),
                Details = log.Details,
                CreatedAt = NormalizeCreatedAt(log.CreatedAt)
            });
        }
        return dtos;
    }

    public async Task RecordFinancialEventAsync(string action, Guid entityId, string entityName, decimal amount, string label, string performedBy, string? details = null, string? tenantId = null, string? userId = null)
    {
        var (rawIp, resolvedDevice) = ResolveTelemetry();

        // Controllers pass the authenticated user's id separately: `performedBy`
        // is a friendly display name (often "First Last"), which cannot be used
        // to tie the event to the user's login session.
        var actorId = !string.IsNullOrWhiteSpace(userId) && Guid.TryParse(userId, out _)
            ? userId
            : Guid.TryParse(performedBy, out _) ? performedBy : null;

        var recordedAt = FmcDateTime.UtcNow;
        var enrichedDetails = string.IsNullOrWhiteSpace(details)
            ? FinancialAuditFormatter.WithRecordedAt(label)
            : details.Contains("Recorded:", StringComparison.OrdinalIgnoreCase)
                ? details
                : FinancialAuditFormatter.WithRecordedAt(details, recordedAt);

        var log = new AuditLog
        {
            Action = action,
            EntityType = "Organization",
            EntityId = entityId.ToString(),
            EntityName = entityName,
            Amount = amount,
            Label = label,
            PerformedBy = performedBy,
            UserId = actorId,
            Details = enrichedDetails,
            CreatedAt = recordedAt,
            TenantId = tenantId ?? "FINANCIAL",
            IpAddress = rawIp,
            Device = resolvedDevice
        };

        _context.AuditLogs.Add(log);
        await _context.SaveChangesAsync();
        await InvalidateRecentCacheAsync();
    }

    private static DateTime NormalizeCreatedAt(DateTime createdAt) => FmcDateTime.EnsureUtc(createdAt);

    public async Task<List<AuditLogDto>> GetRecentLogsAsync(int count = 20, string? category = null, string? tenantId = null)
    {
        string cacheKey = $"RecentAuditLogs_{count}_{category ?? "all"}_{tenantId ?? "all"}";
        var cached = await _cacheService.GetAsync<List<AuditLogDto>>(cacheKey);
        if (cached != null) return cached;

        IQueryable<AuditLog> query = _context.AuditLogs.IgnoreQueryFilters().OrderByDescending(a => a.CreatedAt);

        if (!string.IsNullOrEmpty(tenantId))
        {
            query = query.Where(a => a.TenantId == tenantId);
        }
        
        if (category == "financial")
        {
            query = query.Where(a => a.Amount != null || a.TenantId == "FINANCIAL");
        }
        else if (category == "error")
        {
            query = query.Where(a => a.Action == "CLIENT_CRASH");
        }

        var logs = await query.Take(count).ToListAsync();
        var orgs = await _context.Organizations.IgnoreQueryFilters().ToListAsync();
        var orgMap = orgs.ToDictionary(o => o.Id.ToString(), o => o.Name, StringComparer.OrdinalIgnoreCase);

        // Resolve Guid/UserNames in PerformedBy to actual DisplayNames
        var performerIds = logs.Select(l => l.PerformedBy).Where(p => !string.IsNullOrEmpty(p)).Distinct().ToList();
        var userMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (performerIds.Any())
        {
            var matchedUsers = await _userManager.Users
                .Where(u => performerIds.Contains(u.Id) || performerIds.Contains(u.UserName))
                .Select(u => new { u.Id, u.UserName, u.FirstName, u.LastName })
                .ToListAsync();
            foreach (var u in matchedUsers)
            {
                var name = $"{u.FirstName} {u.LastName}".Trim();
                if (string.IsNullOrEmpty(name)) name = u.UserName ?? u.Id;
                userMap[u.Id] = name;
                if (u.UserName != null) userMap[u.UserName] = name;
            }
        }

        var result = logs.Select(log => {
            string? perf = log.PerformedBy;
            if (!string.IsNullOrEmpty(perf) && userMap.TryGetValue(perf, out var resolvedName))
            {
                perf = resolvedName;
            }
            return new AuditLogDto
            {
                Id = log.Id,
                Action = log.Action,
                EntityId = log.EntityId,
                EntityName = log.EntityName,
                Amount = log.Amount,
                Label = log.Label,
                PerformedBy = perf,
                CreatedAt = NormalizeCreatedAt(log.CreatedAt),
                Details = log.Details,
                IpAddress = log.IpAddress,
                Device = log.Device,
                UserId = log.UserId,
                SessionId = log.SessionId,
                Organization = orgMap.TryGetValue(log.TenantId, out var orgName) ? orgName : "Corporate Liquidity"
            };
        }).ToList();

        await _cacheService.SetAsync(cacheKey, result, TimeSpan.FromMinutes(2));

        return result;
    }

    public async Task<AuditLogSearchResultDto> SearchLogsAsync(AuditLogQueryDto queryDto)
    {
        var dbQuery = _context.AuditLogs.IgnoreQueryFilters().AsQueryable();

        if (!string.IsNullOrEmpty(queryDto.TenantId))
            dbQuery = dbQuery.Where(a => a.TenantId == queryDto.TenantId);

        if (!string.IsNullOrEmpty(queryDto.UserId))
            dbQuery = dbQuery.Where(a => a.UserId == queryDto.UserId);

        if (queryDto.Category == "financial")
            dbQuery = dbQuery.Where(a => a.Amount != null || a.TenantId == "FINANCIAL");
        else if (queryDto.Category == "auth")
            dbQuery = dbQuery.Where(a => a.Amount == null && a.TenantId != "FINANCIAL" && a.Action != "CLIENT_CRASH");
        else if (queryDto.Category == "error")
            dbQuery = dbQuery.Where(a => a.Action == "CLIENT_CRASH");

        if (!string.IsNullOrEmpty(queryDto.Action))
            dbQuery = dbQuery.Where(a => a.Action.Contains(queryDto.Action));

        if (!string.IsNullOrWhiteSpace(queryDto.Search))
        {
            var term = queryDto.Search.Trim();
            dbQuery = dbQuery.Where(a =>
                (a.Action != null && a.Action.Contains(term)) ||
                (a.EntityName != null && a.EntityName.Contains(term)) ||
                (a.Label != null && a.Label.Contains(term)) ||
                (a.Details != null && a.Details.Contains(term)) ||
                (a.IpAddress != null && a.IpAddress.Contains(term)) ||
                (a.Device != null && a.Device.Contains(term)) ||
                (a.PerformedBy != null && a.PerformedBy.Contains(term)));
        }

        if (!string.IsNullOrEmpty(queryDto.PerformedBy))
            dbQuery = dbQuery.Where(a => a.PerformedBy != null && a.PerformedBy.Contains(queryDto.PerformedBy));

        if (!string.IsNullOrEmpty(queryDto.EntityName))
            dbQuery = dbQuery.Where(a => a.EntityName != null && a.EntityName.Contains(queryDto.EntityName));

        if (queryDto.FromDate.HasValue)
            dbQuery = dbQuery.Where(a => a.CreatedAt >= queryDto.FromDate.Value);

        if (queryDto.ToDate.HasValue)
            dbQuery = dbQuery.Where(a => a.CreatedAt <= queryDto.ToDate.Value);

        var total = await dbQuery.CountAsync();
        
        var logs = await dbQuery
            .OrderByDescending(a => a.CreatedAt)
            .Skip((queryDto.Page - 1) * queryDto.PageSize)
            .Take(queryDto.PageSize)
            .ToListAsync();

        var orgs = await _context.Organizations.IgnoreQueryFilters().ToListAsync();
        var orgMap = orgs.ToDictionary(o => o.Id.ToString(), o => o.Name, StringComparer.OrdinalIgnoreCase);

        // Resolve performer display names
        var performerIds = logs.Select(l => l.PerformedBy).Where(p => !string.IsNullOrEmpty(p)).Distinct().ToList();
        var userMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (performerIds.Any())
        {
            var matchedUsers = await _userManager.Users
                .Where(u => performerIds.Contains(u.Id) || performerIds.Contains(u.UserName))
                .Select(u => new { u.Id, u.UserName, u.FirstName, u.LastName })
                .ToListAsync();
            foreach (var u in matchedUsers)
            {
                var name = $"{u.FirstName} {u.LastName}".Trim();
                if (string.IsNullOrEmpty(name)) name = u.UserName ?? u.Id;
                userMap[u.Id] = name;
                if (u.UserName != null) userMap[u.UserName] = name;
            }
        }

        var result = new AuditLogSearchResultDto
        {
            TotalCount = total,
            Items = logs.Select(log => {
                string? perf = log.PerformedBy;
                if (!string.IsNullOrEmpty(perf) && userMap.TryGetValue(perf, out var resolvedName))
                {
                    perf = resolvedName;
                }
                return new AuditLogDto
                {
                    Id = log.Id,
                    Action = log.Action,
                    EntityName = log.EntityName,
                    Amount = log.Amount,
                    Label = log.Label,
                    PerformedBy = perf,
                    CreatedAt = NormalizeCreatedAt(log.CreatedAt),
                    Details = log.Details,
                    IpAddress = log.IpAddress,
                    Device = log.Device,
                    UserId = log.UserId,
                    SessionId = log.SessionId,
                    Organization = orgMap.TryGetValue(log.TenantId, out var orgName) ? orgName : "Corporate Liquidity"
                };
            }).ToList()
        };

        return result;
    }

    /// <inheritdoc />
    public async Task<SessionLogResultDto> GetSessionsAsync(AuditLogQueryDto query)
    {
        // Explicit tenant/user filters mirror SearchLogsAsync; callers are scoped
        // server-side, so no session or change can leak across tenants.
        var dbQuery = _context.AuditLogs.IgnoreQueryFilters().AsQueryable();
        if (!string.IsNullOrEmpty(query.TenantId))
            dbQuery = dbQuery.Where(a => a.TenantId == query.TenantId);
        if (!string.IsNullOrEmpty(query.UserId))
            dbQuery = dbQuery.Where(a => a.UserId == query.UserId);
        if (query.FromDate.HasValue)
            dbQuery = dbQuery.Where(a => a.CreatedAt >= query.FromDate.Value);
        if (query.ToDate.HasValue)
            dbQuery = dbQuery.Where(a => a.CreatedAt <= query.ToDate.Value);

        var loginActions = new[] { "Login Success", "Login", "Step-Up Verification Success" };
        var authLogs = await dbQuery
            .Where(a => loginActions.Contains(a.Action) || a.Action == "Logout")
            .OrderByDescending(a => a.CreatedAt)
            .Take(1000)
            .ToListAsync();

        var authDtos = authLogs.Select(log => new AuditLogDto
        {
            UserId = log.UserId,
            SessionId = log.SessionId,
            UserName = log.PerformedBy ?? log.UserId ?? "Unknown",
            PerformedBy = log.PerformedBy,
            Action = log.Action,
            IpAddress = log.IpAddress,
            Device = log.Device,
            CreatedAt = NormalizeCreatedAt(log.CreatedAt)
        }).ToList();

        var windows = AuditSessionGrouper.Group(authDtos, FmcDateTime.UtcNow, TimeSpan.FromHours(12));

        // The pairing login event carries the organization snapshot: EntityName is
        // the org name and TenantId is the org id. Resolve it per window as its own
        // field so the org never has to be folded into SessionId or UserId.
        var loginOrgs = authLogs
            .Where(a => loginActions.Contains(a.Action))
            .Select(a => new
            {
                a.SessionId,
                UserId = a.UserId ?? "",
                LoginAt = NormalizeCreatedAt(a.CreatedAt),
                Organization = a.EntityName,
                OrganizationId = a.TenantId
            })
            .ToList();

        (string? Organization, string? OrganizationId) OrganizationFor(SessionWindow window)
        {
            var pairingLogin = window.SessionId.HasValue
                ? loginOrgs.FirstOrDefault(o => o.SessionId == window.SessionId)
                : loginOrgs.FirstOrDefault(o => string.Equals(o.UserId, window.UserId, StringComparison.OrdinalIgnoreCase)
                                                && o.LoginAt == window.LoginAt);
            return (pairingLogin?.Organization, pairingLogin?.OrganizationId);
        }

        var userIds = windows.Select(w => w.UserId).Where(id => !string.IsNullOrEmpty(id)).Distinct().ToList();
        // Some financial events were written with a friendly name instead of an
        // id, so also collect the login names to avoid filtering them out early.
        var userNames = windows.Select(w => w.UserName).Where(n => !string.IsNullOrEmpty(n)).Distinct().ToList();
        var changeLogs = userIds.Count == 0 && userNames.Count == 0
            ? new List<AuditLog>()
            : await dbQuery
                .Where(a => !loginActions.Contains(a.Action) && a.Action != "Logout"
                            && ((a.UserId != null && userIds.Contains(a.UserId))
                                || (a.PerformedBy != null && (userIds.Contains(a.PerformedBy) || userNames.Contains(a.PerformedBy)))))
                .OrderByDescending(a => a.CreatedAt)
                .Take(2000)
                .ToListAsync();

        var changeDtos = changeLogs.Select(log => new AuditLogDto
        {
            Id = log.Id,
            UserId = log.UserId,
            SessionId = log.SessionId,
            UserName = log.PerformedBy ?? log.UserId ?? "Unknown",
            Action = log.Action,
            EntityName = log.EntityName,
            Amount = log.Amount,
            Label = log.Label,
            PerformedBy = log.PerformedBy,
            IpAddress = log.IpAddress,
            Device = log.Device,
            Details = log.Details,
            CreatedAt = NormalizeCreatedAt(log.CreatedAt)
        }).ToList();

        var items = new List<SessionLogDto>(windows.Count);
        foreach (var window in windows)
        {
            var end = window.LogoutAt
                      ?? (window.Status == "Expired" ? window.LoginAt.AddHours(12) : FmcDateTime.UtcNow);
            var (organization, organizationId) = OrganizationFor(window);
            var changes = changeDtos
                .Where(c => (string.Equals(c.UserId, window.UserId, StringComparison.OrdinalIgnoreCase)
                             || string.Equals(c.PerformedBy, window.UserId, StringComparison.OrdinalIgnoreCase)
                             || (!string.IsNullOrEmpty(window.UserName)
                                 && string.Equals(c.PerformedBy, window.UserName, StringComparison.OrdinalIgnoreCase)))
                            && c.CreatedAt >= window.LoginAt && c.CreatedAt <= end)
                .Take(50)
                .ToList();

            items.Add(new SessionLogDto
            {
                SessionId = window.SessionId,
                UserId = window.UserId,
                UserName = window.UserName,
                Organization = organization,
                OrganizationId = organizationId,
                LoginAt = window.LoginAt,
                LogoutAt = window.LogoutAt,
                Status = window.Status,
                DurationMinutes = window.DurationMinutes,
                TotalAmount = changes.Sum(c => c.Amount ?? 0m),
                IpAddress = window.IpAddress,
                Device = window.Device,
                Changes = changes
            });
        }

        // Sort the full set before paging so headers order across every session,
        // not just the rows on the current page. LoginAt is the stable tie-break.
        var ordered = (query.SortBy?.ToLowerInvariant()) switch
        {
            "user" => query.SortDescending
                ? items.OrderByDescending(s => s.UserName)
                : items.OrderBy(s => s.UserName),
            "login" => query.SortDescending
                ? items.OrderByDescending(s => s.LoginAt)
                : items.OrderBy(s => s.LoginAt),
            "logout" => query.SortDescending
                ? items.OrderByDescending(s => s.LogoutAt ?? DateTime.MinValue)
                : items.OrderBy(s => s.LogoutAt ?? DateTime.MinValue),
            "status" => query.SortDescending
                ? items.OrderByDescending(s => s.Status)
                : items.OrderBy(s => s.Status),
            "changes" => query.SortDescending
                ? items.OrderByDescending(s => s.Changes.Count)
                : items.OrderBy(s => s.Changes.Count),
            _ => items.OrderByDescending(s => s.LoginAt)
        };
        var orderedItems = ordered.ThenByDescending(s => s.LoginAt).ToList();

        var page = Math.Max(1, query.Page);
        var pageSize = Math.Max(1, query.PageSize);
        return new SessionLogResultDto
        {
            Items = orderedItems.Skip((page - 1) * pageSize).Take(pageSize).ToList(),
            TotalCount = orderedItems.Count,
            Page = page,
            PageSize = pageSize
        };
    }
}
