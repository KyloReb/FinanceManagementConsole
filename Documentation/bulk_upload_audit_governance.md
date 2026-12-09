# Bulk Upload Governance, Password Handling and Audit Trail

Companion to `maker_bulk_upload_feature.md`. This document describes the current behaviour after the password, audit and all-or-nothing changes.

## 1. Upload roles and organization scope

| Role | Opens Bulk Upload | Targets |
|---|---|---|
| Maker | Yes | Own organization |
| SuperAdmin | Yes | Any organization |
| SuperAdminApprover | Yes | Own organization only (no org picker) |

The UI opener lives in `PendingRequests.razor` and is hidden when the organization context is unresolved. The API resolves the organization from the **authenticated user record** (`IApplicationDbContext.Users` keyed by `ClaimTypes.NameIdentifier`) for Maker and SuperAdminApprover, and only trusts the route organization for SuperAdmin. A missing organization returns a clear `400` rather than a bare `403`. The same resolution is used for validate, audit-event, upload-history and bulk submit. `GET api/audit/logs` and `POST api/audit/search` remain available to organization roles with server-side tenant forcing (own org only); only the Audit Explorer page is admin-only. Four-eyes enforcement is unchanged: `OrganizationService` still blocks approval when `transaction.MakerId == approverId`.

## 2. Password-protected workbooks

- Encrypted `.xlsx` files are OLE compound documents (signature `D0 CF 11 E0 A1 B1 1A E1`); normal workbooks are ZIP files. `ExcelParserService.OpenWorkbook` uses this signature to decide whether a password is needed.
- Without a password, the API returns `422 { errorCode: "PASSWORD_REQUIRED" }`. `BulkUploadDialog` keeps the selected `IBrowserFile` in memory, shows a password field and an "Unlock & analyze" button in step 1, and retries the upload with the password.
- A wrong password returns `422 { errorCode: "INVALID_PASSWORD" }`; the dialog shows an inline error and allows up to 3 attempts before requiring the file to be selected again.
- The password is never persisted in `BulkUploadStateService`, logs or audit details. Audit records store only `passwordProtected: true/false`.
- Decryption is performed by NPOI (`POIFSFileSystem` + `Decryptor`); ClosedXML still parses the rows. Only file-level encryption is handled — worksheet protection is out of scope.

**Known limitation:** a password-protected fixture generated locally with EPPlus 5.2 produced a workbook that neither EPPlus nor NPOI could decrypt, so the success-unlock branch could not be verified end-to-end in this environment. The prompt and wrong-password branches were verified. Re-test with a workbook encrypted by Excel itself before relying on the success path in production.

## 3. Metadata-only upload records

No workbook bytes are stored. On every upload the API records an `AuditLog` row with:

- `Action`: `BULK_FILE_UPLOAD_ATTEMPT`, `BULK_FILE_UNLOCK_FAILED`, or `BULK_FILE_UPLOADED`
- `EntityType`: `BulkUpload`; `EntityId`: upload correlation id; `EntityName`: original file name
- `TenantId`: target organization id; `Amount`: total valid amount (so the event appears in the financial audit category)
- `Details` JSON: file name, SHA-256 fingerprint, size, row/valid/invalid counts, password-protected flag, status, correlation id
- `PerformedBy` / `UserId`: from the authenticated token
- `IpAddress` / `Device`: from the API request context; the Blazor Server host forwards the browser IP in `X-FMC-Client-IP`, accepted only from a loopback caller, otherwise the socket address is used.

Uploads are capped at 5 MB and 10,000 rows server-side.

## 4. Per-change audit events

`BulkUploadManager` records a separate event before applying each change:

| Action | When | Payload |
|---|---|---|
| `BULK_ROW_EDITED` | Inline edit saved in the manager | before/after snapshots, amount delta |
| `BULK_ROW_REMOVED` | Row marked for removal in edit mode and saved | before snapshot |
| `BULK_ROW_REVALIDATED` | Validation states changed | number of changed rows |

Adding cardholders to a batch is no longer supported; only the rows from the uploaded file can be edited. Snapshots mask card numbers with `FinanceUtils.MaskCard`. The audit API calls happen **before** the in-memory mutation; if any fails, the change is discarded and the manager stays in edit mode. **Cancel** drops the whole working copy without writing any audit, so recorded "before" snapshots always match the stored upload.

All events share the `UploadCorrelationId`, which is also used as `Transaction.BatchId`, so a commit can be traced back to its upload and every change in between.

## 5. All-or-nothing commit

Any row with `ValidationError` disables **Commit Batch** in the manager and **Submit Batch** in the dialog; the dialog keeps an adjacent explanation wired through `aria-describedby`. The API rejects such payloads with 422 and `SubmitBulkTransactionCommandHandler` writes no transactions; it emits `BATCH_SUBMIT_BLOCKED`. Partial success was removed. The full row set is sent (not just valid rows) so the server can see the errors.

## 6. Where the history is visible

- **Audit Explorer** (`/admin/audit`, SuperAdmin and SuperAdminApprover only): new `UPLOADS` filter shows all `BULK_*` events across tenants.
- **`AuditDetailDialog`**: a `Bulk Upload File` section shows file name, SHA-256 in Roboto Mono, size, row counts, password-protected flag, uploader and correlation id; "View related changes" lists every event sharing that correlation id.
- **Bulk Upload Manager**: an organization-scoped "Upload History" panel for the current org.
- **Transactions page**: a read-only "Source upload" link on bulk rows opens the related upload audit detail.
- **Organization users** (Maker / Approver / CEO) can only see their own organization's upload history; full audit search is restricted to the two admin roles. `api/audit/auth-logs` is now filtered per user for non-admin roles so Profile activity keeps working without exposing other tenants.
- `AuditService` invalidates `RecentAuditLogs_*` cache entries after every audit write so new events appear immediately.

## 7. Verification and open items

Build: `dotnet build FMC.slnx -c Release -v minimal -m:1` (0 warnings, 0 errors). Tests: `dotnet test FMC.slnx --no-build -c Release --filter "Category!=Integration"` (57 passed). `git diff --check` clean. Snapshots under `artifacts/bulk-governance/`.

Open item: verify successful unlock with a real Excel-encrypted workbook; the locally generated fixture was unusable.
