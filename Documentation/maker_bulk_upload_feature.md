# Maker Bulk Upload Feature Documentation

## Overview
The **Maker Bulk Upload** feature allows users with the `Maker` role to perform high-volume cardholder transactions using Excel (.xlsx) files. This feature is designed to reduce manual entry errors and improve operational efficiency for organization administrators.

## Logic Flow
The following diagram illustrates the lifecycle of a bulk upload request from file selection to final notification.

```mermaid
sequenceDiagram
    participant Maker as Maker (Blazor UI)
    participant API as FMC API (ExcelController)
    participant Parser as ExcelParserService
    participant Handler as SubmitBulkTransactionHandler
    participant DB as SQL Server (DBContext)
    participant Notification as Hangfire (Notification Service)

    Maker->>API: Upload .xlsx File
    API->>Parser: ParseCardholdersAsync()
    Parser-->>API: List<BulkTransactionRowDto>
    API-->>Maker: Preview Data (Step 2)

    Note over Maker: Maker reviews valid/failed rows<br/>and selects Credit/Debit type.

    Maker->>API: Confirm Batch Submission
    API->>Handler: Handle(SubmitBulkTransactionCommand)
    
    loop Each Row
        Handler->>DB: Resolve Account by CardNumber
        alt Valid CardNumber
            Handler->>DB: Create Pending Transaction
            Handler->>Notification: Queue TransactionPendingEvent
        else Invalid CardNumber
            Handler->>Handler: Block whole batch (no rows committed)
        end
    end

    Handler->>DB: SaveChangesAsync (only when every row is valid)
    Handler-->>API: BulkUploadResultDto
    API-->>Maker: Summary View (Step 3)
```

## Architectural Components

### 1. Presentation Layer (Blazor)
- **`BulkUploadDialog.razor`**: A 3-step wizard that handles file selection, data preview/validation feedback, and final submission summary.
- **`OrganizationApiService.cs`**: Client-side wrapper for interacting with the Excel and Organization API endpoints.

### 2. API Layer (ASP.NET Core)
- **`ExcelController`**: Provides an endpoint to parse Excel streams into DTOs without persisting data.
- **`OrganizationsController`**: Contains the bulk submission endpoint which triggers the MediatR command.

### 3. Application Layer (MediatR)
- **`SubmitBulkTransactionCommand`**: Encapsulates the batch data and organizational context.
- **`SubmitBulkTransactionCommandHandler`**: Enforces all-or-nothing commitment — a single invalid row blocks the entire batch and emits `BATCH_SUBMIT_BLOCKED`.

### 4. Infrastructure Layer
- **`ExcelParserService`**: Uses **ClosedXML** to read spreadsheet data (NPOI decrypts password-protected workbooks). Enforces a 10,000-row maximum and a 5 MB file limit.
- **`OrganizationRepository`**: Resolves cardholders using a join between `Accounts` and `ApplicationUsers` based on the `AccountNumber` (CardNumber) field.

## Data Mapping & Validation
| Excel Column | DTO Property | Database Field | Validation |
| :--- | :--- | :--- | :--- |
| **Subscriber** | `Subscriber` | (Display only) | None |
| **CardNumber** | `CardNumber` | `ApplicationUser.AccountNumber` | Must exist within the Organization |
| **Amount** | `Amount` | `Transaction.Amount` | Must be a positive decimal |

## Security & Constraints
- **Role-Based Access**: `Maker`, `SuperAdmin` and `SuperAdminApprover`; SuperAdminApprover uploads only into their own organization. See `bulk_upload_audit_governance.md` for password handling, per-change audit events and visibility rules.
- **4-Eyes Principle**: All transactions created via bulk upload are set to `Pending` status and require an `Approver` (other than the Maker) to authorize them.
- **File Limits**: Maximum file size is 5MB; maximum row count is 100 per upload.
- **Multi-Tenancy**: The system strictly resolves cardholders within the `OrganizationId` of the current Maker.
