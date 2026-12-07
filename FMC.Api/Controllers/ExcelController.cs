using FMC.Application.Exceptions;
using FMC.Application.Interfaces;
using FMC.Shared.Auth;
using FMC.Shared.DTOs;
using FMC.Shared.DTOs.Admin;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace FMC.Api.Controllers;

[ApiController]
[Route("api/excel")]
[Authorize]
public class ExcelController : ControllerBase
{
    private const long MaxUploadBytes = 5 * 1024 * 1024;
    private readonly IExcelParserService _parser;
    private readonly IApplicationDbContext _context;
    private readonly IAuditService _auditService;

    public ExcelController(IExcelParserService parser, IApplicationDbContext context, IAuditService auditService)
    {
        _parser = parser;
        _context = context;
        _auditService = auditService;
    }

    [HttpPost("parse-cardholders/{organizationId:guid}")]
    [Authorize(Roles = Roles.Maker + "," + Roles.SuperAdmin + "," + Roles.SuperAdminApprover)]
    public async Task<IActionResult> ParseCardholders(
        Guid organizationId,
        IFormFile file,
        [FromForm] string? password,
        [FromForm] string? uploadCorrelationId,
        CancellationToken ct)
    {
        var resolvedOrg = await ResolveOrganizationAsync(organizationId);
        if (resolvedOrg == null || resolvedOrg == Guid.Empty)
            return BadRequest(new { error = "Organization context missing for this user." });
        organizationId = resolvedOrg.Value;
        if (file == null || file.Length == 0)
            return BadRequest("No file provided.");
        if (file.Length > MaxUploadBytes)
            return BadRequest("The file exceeds the 5 MB limit.");
        if (!file.FileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
            return BadRequest("Only .xlsx files are supported.");

        Guid correlationId = Guid.TryParse(uploadCorrelationId, out var parsedCorrelation) ? parsedCorrelation : Guid.NewGuid();
        byte[] bytes;
        using (var source = file.OpenReadStream())
        using (var buffer = new MemoryStream())
        {
            await source.CopyToAsync(buffer, ct);
            bytes = buffer.ToArray();
        }

        var sha256 = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
        string? failureStatus = null;

        try
        {
            using var stream = new MemoryStream(bytes);
            var rows = await _parser.ParseCardholdersAsync(stream, organizationId, password, ct);
            if (rows.Count > 10_000) return BadRequest("A batch cannot exceed 10,000 rows.");

            await RecordUploadEvent(organizationId, correlationId, file.FileName, bytes.Length, sha256,
                rows.Count, rows.Count(r => r.ValidationError == null), rows.Count(r => r.ValidationError != null),
                !string.IsNullOrEmpty(password), "Parsed", rows.Where(r => r.ValidationError == null).Sum(r => r.Amount));

            return Ok(new BulkUploadParseResultDto
            {
                Rows = rows,
                UploadCorrelationId = correlationId,
                FileName = file.FileName,
                Sha256 = sha256,
                FileSizeBytes = bytes.Length
            });
        }
        catch (WorkbookPasswordRequiredException ex)
        {
            failureStatus = "PasswordRequired";
            await RecordUploadEvent(organizationId, correlationId, file.FileName, bytes.Length, sha256, 0, 0, 0, true, failureStatus, null);
            return UnprocessableEntity(new { errorCode = "PASSWORD_REQUIRED", message = ex.Message, uploadCorrelationId = correlationId.ToString() });
        }
        catch (InvalidWorkbookPasswordException ex)
        {
            failureStatus = "InvalidPassword";
            await _auditService.RecordBulkUploadEventAsync(new BulkUploadAuditEventDto
            {
                UploadCorrelationId = correlationId, OrganizationId = organizationId,
                EventType = "BULK_FILE_UNLOCK_FAILED", FileName = file.FileName, Sha256 = sha256,
                FileSizeBytes = bytes.Length, PasswordProtected = true, Status = failureStatus
            });
            return UnprocessableEntity(new { errorCode = "INVALID_PASSWORD", message = ex.Message, uploadCorrelationId = correlationId.ToString() });
        }
    }

    [HttpPost("audit-event")]
    [Authorize(Roles = Roles.Maker + "," + Roles.SuperAdmin + "," + Roles.SuperAdminApprover)]
    public async Task<IActionResult> RecordAuditEvent([FromBody] BulkUploadAuditEventDto bulkEvent, CancellationToken ct)
    {
        var resolvedEventOrg = await ResolveOrganizationAsync(bulkEvent.OrganizationId);
        if (resolvedEventOrg == null || resolvedEventOrg == Guid.Empty)
            return BadRequest(new { error = "Organization context missing for this user." });
        bulkEvent.OrganizationId = resolvedEventOrg.Value;
        var allowed = new[] { "BULK_ROW_ADDED", "BULK_ROW_EDITED", "BULK_ROW_REMOVED", "BULK_ROW_REVALIDATED" };
        if (!allowed.Contains(bulkEvent.EventType)) return BadRequest("Unsupported bulk upload event type.");
        await _auditService.RecordBulkUploadEventAsync(bulkEvent);
        return Ok();
    }

    [HttpGet("upload-history")]
    [Authorize]
    public async Task<IActionResult> UploadHistory([FromQuery] int count = 50, [FromQuery] Guid? organizationId = null)
    {
        var resolvedOrg = await ResolveOrganizationAsync(organizationId ?? Guid.Empty);
        if (resolvedOrg == null || resolvedOrg == Guid.Empty)
            return BadRequest(new { error = "Organization context missing for this user." });
        var query = new AuditLogQueryDto { Action = "BULK_", PageSize = Math.Clamp(count, 1, 200), TenantId = resolvedOrg.Value.ToString() };
        var result = await _auditService.SearchLogsAsync(query);
        return Ok(result.Items);
    }

    /// <summary>
    /// Resolves the organization from the authenticated user record rather than trusting the
    /// route value or the inbound claim type. SuperAdmin may target any organization.
    /// </summary>
    private async Task<Guid?> ResolveOrganizationAsync(Guid requested)
    {
        if (User.IsInRole(Roles.SuperAdmin))
            return requested != Guid.Empty ? requested : ParseOrganizationClaim();

        var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrEmpty(userId)) return null;
        var user = await _context.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
        return user?.OrganizationId;
    }

    private Guid? ParseOrganizationClaim()
    {
        var value = User.FindFirst("OrganizationId")?.Value;
        return Guid.TryParse(value, out var id) ? id : null;
    }

    private Task RecordUploadEvent(Guid organizationId, Guid correlationId, string fileName, long size, string sha256,
        int rowCount, int validCount, int invalidCount, bool passwordProtected, string status, decimal? amount)
    {
        return _auditService.RecordBulkUploadEventAsync(new BulkUploadAuditEventDto
        {
            UploadCorrelationId = correlationId,
            OrganizationId = organizationId,
            EventType = "BULK_FILE_UPLOADED",
            FileName = fileName,
            Sha256 = sha256,
            FileSizeBytes = size,
            RowCount = rowCount,
            ValidCount = validCount,
            InvalidCount = invalidCount,
            PasswordProtected = passwordProtected,
            Status = status,
            Amount = amount
        });
    }

    [HttpPost("validate-rows/{organizationId:guid}")]
    [Authorize(Roles = Roles.Maker + "," + Roles.SuperAdmin + "," + Roles.SuperAdminApprover)]
    public async Task<IActionResult> ValidateRows(Guid organizationId, [FromBody] List<BulkTransactionRowDto> rows, CancellationToken ct)
    {
        if (rows == null) return BadRequest("No rows provided.");
        var resolvedOrg = await ResolveOrganizationAsync(organizationId);
        if (resolvedOrg == null || resolvedOrg == Guid.Empty)
            return BadRequest(new { error = "Organization context missing for this user." });
        var updatedRows = await _parser.ValidateRowsAsync(rows, resolvedOrg.Value, ct);
        return Ok(updatedRows);
    }

    [HttpGet("download-template")]
    [AllowAnonymous] // Allow downloading template without full auth for convenience
    public IActionResult DownloadTemplate()
    {
        using var workbook = new ClosedXML.Excel.XLWorkbook();
        var worksheet = workbook.Worksheets.Add("Template");
        
        // Headers
        worksheet.Cell(1, 1).Value = "Subscriber";
        worksheet.Cell(1, 2).Value = "CardNumber";
        worksheet.Cell(1, 3).Value = "Amount";
        
        // Style Headers
        var headerRow = worksheet.Row(1);
        headerRow.Style.Font.Bold = true;
        headerRow.Style.Fill.BackgroundColor = ClosedXML.Excel.XLColor.FromHtml("#4F46E5");
        headerRow.Style.Font.FontColor = ClosedXML.Excel.XLColor.White;

        // Force CardNumber column to be Text format
        worksheet.Column(2).Style.NumberFormat.Format = "@";

        // Sample Row
        worksheet.Cell(2, 1).Value = "John Doe";
        worksheet.Cell(2, 2).Value = "6364100000000001";
        worksheet.Cell(2, 3).Value = 1500.00;

        worksheet.Columns().AdjustToContents();

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        var content = stream.ToArray();

        return File(content, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "FMC_Bulk_Upload_Template.xlsx");
    }

    [HttpPost("fix-ids")]
    [Authorize(Roles = Roles.SuperAdmin)]
    public async Task<IActionResult> FixIds(CancellationToken ct)
    {
        var cardholders = await _context.Cardholders.IgnoreQueryFilters().ToListAsync(ct);
        int updated = 0;
        
        foreach (var c in cardholders)
        {
            if (string.IsNullOrEmpty(c.IdentityUserId)) continue;

            // Find account that is still linked to the old IdentityUserId
            var legacyAccount = await _context.Accounts.IgnoreQueryFilters()
                .FirstOrDefaultAsync(a => a.TenantId == c.IdentityUserId, ct);

            if (legacyAccount != null)
            {
                // Update Account to use the new Cardholder ID
                legacyAccount.TenantId = c.Id.ToString();
                
                // Update all associated transactions too
                var transactions = await _context.Transactions.IgnoreQueryFilters()
                    .Where(t => t.TenantId == c.IdentityUserId)
                    .ToListAsync(ct);
                
                foreach(var t in transactions)
                {
                    t.TenantId = c.Id.ToString();
                }
                
                updated++;
            }
        }

        if (updated > 0)
        {
            await _context.SaveChangesAsync(ct);
        }

        return Ok(new { Message = $"Aligned {updated} legacy accounts with new Cardholder IDs.", TotalCardholders = cardholders.Count });
    }
}
