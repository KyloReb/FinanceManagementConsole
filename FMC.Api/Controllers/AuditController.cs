using FMC.Application.Interfaces;
using FMC.Shared.Auth;
using FMC.Shared.DTOs.Admin;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FMC.Api.Controllers;

[Authorize]
[ApiController]
[Route("api/[controller]")]
public class AuditController : ControllerBase
{
    private readonly IAuditService _auditService;

    public AuditController(IAuditService auditService)
    {
        _auditService = auditService;
    }

    [HttpGet("auth-logs")]
    public async Task<ActionResult<List<AuditLogDto>>> GetAuthLogs()
    {
        // Profile activity is personal for organization users; admin roles keep global history.
        var isAdmin = User.IsInRole(Roles.SuperAdmin) || User.IsInRole(Roles.SuperAdminApprover);
        if (isAdmin) return Ok(await _auditService.GetAuthLogsAsync());

        var userId = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrEmpty(userId)) return Forbid();
        return Ok(await _auditService.GetAuthLogsForUserAsync(userId));
    }

    [HttpGet("logs")]
    public async Task<ActionResult<List<AuditLogDto>>> GetRecentLogs([FromQuery] int count = 20, [FromQuery] string? category = null, [FromQuery] string? tenantId = null)
    {
        // Organization users can only read their own organization's audit history.
        // SuperAdmin and SuperAdminApprover keep cross-tenant visibility.
        if (!User.IsInRole(Roles.SuperAdmin) && !User.IsInRole(Roles.SuperAdminApprover))
        {
            var userOrgClaim = User.FindFirst("OrganizationId")?.Value;
            if (!string.IsNullOrEmpty(userOrgClaim)) tenantId = userOrgClaim;
            else return Forbid();
        }
        return Ok(await _auditService.GetRecentLogsAsync(count, category, tenantId));
    }

    [HttpPost("search")]
    public async Task<ActionResult<AuditLogSearchResultDto>> SearchLogs([FromBody] AuditLogQueryDto query)
    {
        if (!User.IsInRole(Roles.SuperAdmin) && !User.IsInRole(Roles.SuperAdminApprover))
        {
            var userOrgClaim = User.FindFirst("OrganizationId")?.Value;
            if (!string.IsNullOrEmpty(userOrgClaim)) query.TenantId = userOrgClaim;
            else return Forbid();
        }
        return Ok(await _auditService.SearchLogsAsync(query));
    }
}
