# FMC — Code Map
> Compact repository map optimized for LLM context. No source code — just structure, routing, schema, patterns, and a page/component inventory.
>
> **Usage:** when locating a page, component, modal, or card, `grep` this file for the name and read only the matching section (§3 routes, §6 inventory). Do not scan source broadly first.

---

## §1. Tech Stack Overview

| Layer | Technology |
|---|---|
| **Runtime** | .NET 10 |
| **Frontend** | Blazor Server (primary), Blazor WebAssembly (thin bootstrap) |
| **UI Framework** | MudBlazor 9.2.0 |
| **API** | ASP.NET Core REST, JWT Bearer auth, Swagger |
| **Database** | SQL Server + Entity Framework Core 10 |
| **Caching** | Redis (`RedisCacheService`) with DistributedMemoryCache dev fallback |
| **Background Jobs** | Hangfire (recurring cleanup, reconciliation, email notifications) |
| **Messaging** | MediatR (CQRS commands/queries, domain events) |
| **Resilience** | Polly (retry, circuit-breaker, bulkhead via `ResiliencePolicies`) |
| **Auth** | ASP.NET Core Identity, JWT access tokens, HTTP-only refresh cookies, enterprise sliding-window rate limiting with Redis-backed progressive backoff |
| **Multi-Tenancy** | `ITenantEntity` base, global EF Core query filters, `ICurrentUserService` |
| **Reporting** | `ReportService` (Excel/PDF export, JS browser download) |

---

## §2. High-Level Folder Architecture

```
FMC/
├── FMC.Api/                          # REST API (controllers, JWT, Swagger, Program.cs)
├── FMC.Application/                  # CQRS (commands/queries/handlers), interfaces, MediatR events
├── FMC.Domain/                       # Entity classes (Transaction, Organization, AuditLog, etc.)
├── FMC.Infrastructure/               # EF Core DbContext, repositories, services, auth, caching, Hangfire, Polly
├── FMC.Shared/                       # DTOs, auth roles constants, time helpers
├── FMC/FMC/                          # Blazor Server host (Components, Services, Authentication)
│   ├── Components/
│   │   ├── Pages/                    # 20+ razor pages (/, /profile, /pending-requests, /admin/audit, etc.)
│   │   │   └── Admin/               # ManageUsers, ManageOrganizations, AuditExplorer, Dialogs/
│   │   │       └── Dialogs/          # PendingDetailDialog, AuditDetailDialog, RejectionDialog, etc.
│   │   ├── Dashboard/                # ExecutiveAlertPanel, AuditLogPanel, MakerDashboard, etc.
│   │   └── Layout/                   # MainLayout, NavMenu
│   ├── Services/Api/                 # Frontend HTTP clients (AuthService, AdminService, OrgService)
│   └── Authentication/               # ApiAuthenticationStateProvider, AuthenticationHeaderHandler
├── FMC/FMC.Client/                   # Blazor WASM bootstrap (thin, minimal)
├── FMC.Tests.Integration/            # Integration tests
├── FMC.Benchmarks/                   # Performance benchmarks
├── ADR/                              # Architecture Decision Records (CQRS, Redis, YARP)
└── Documentation/                    # Auth, RBAC, resilience, workflows docs
```

---

## §3. Core Data Flow & Routing

### Data Flow (Client → Server → DB)
```
Blazor Page → Frontend Service (e.g., OrganizationApiService)
  → CorrelationIdDelegatingHandler (adds X-Correlation-ID from circuit)
  → HTTP (JWT Bearer via AuthenticationHeaderHandler)
  → API CorrelationIdMiddleware (stamps HttpContext.TraceIdentifier)
  → API Controller (e.g., OrganizationsController)
  → Application Interface (e.g., IOrganizationService)
  → Infrastructure Service (OrganizationService)
  → Repository (ResilientOrganizationRepository → Polly decorator → OrganizationRepository)
  → EF Core ApplicationDbContext (multi-tenant query filters, Redis cache check)
  → SQL Server
```

### Redis Caching (Server-Side)
- `RedisCacheService` stores: org lists (5min TTL), transaction queries (5min TTL), audit logs (2min TTL), recent transactions (2min TTL)
- `RecentTransactionCache` (`FMC.Application/Transactions/RecentTransactionCache.cs`) owns the `RecentTransactions_*` prefix, tenant-scoped `BuildKey(count, scope)` and `InvalidateAsync(ICacheService)` (prefix eviction). `GetRecentTransactionsQueryHandler` builds its key from the caller's tenant/org scope (superadmins use `all`) and rejects cached rows outside that scope; `SubmitBulkTransactionCommandHandler`, `AddTransactionCommandHandler` and `OrganizationService.ClearTransactionCacheAsync` call it after a commit so /transactions is not stale.
- `ClearTransactionCacheAsync` (`FMC.Infrastructure/Services/OrganizationService.cs`) evicts the `org-txns:{organizationId}:*`, `RecentTransactions_*`, `RecentAuditLogs_*` and `OrganizationService_GetAll` prefixes/keys — it does **not** evict every transaction key (e.g. `UserTransactions_{userId}` is evicted separately by `AdjustUserBalanceAsync`).
- Org-list cache (`OrganizationService_GetAll`) is evicted directly on create/update/delete and by `ClearTransactionCacheAsync`.

### Distributed Tracing (Zero-Cost Correlation IDs)
- **No external dependency** — uses `HttpContext.TraceIdentifier` + `X-Correlation-ID` header
- **API side**: `CorrelationIdMiddleware` reads incoming `X-Correlation-ID` (or generates a GUID), sets `HttpContext.TraceIdentifier`, attaches to response header, wraps structured logs in `{CorrelationId}` scope
- **Frontend side**: `CorrelationIdDelegatingHandler` (inserted between `AuthenticationHeaderHandler` and `HttpClientHandler`) reads `IHttpContextAccessor.HttpContext.TraceIdentifier` and propagates it as `X-Correlation-ID` on every outgoing API request
- **End-to-end flow**: Blazor circuit `TraceIdentifier` → `X-Correlation-ID` header → API `TraceIdentifier` → `ProblemDetails.Extensions["correlationId"]` → structured logs → response header
- Correlation IDs are custom (no vendor lock-in); OpenTelemetry packages are used separately for telemetry exporters

### Enterprise Rate Limiting (Auth Endpoints)
- **Two-layer defense**:
  1. `AddRateLimiter` with sliding window (5 req / 1 min, 4 segments) — fast first-line rejection across entire controller
  2. `IAuthRateLimitService` + `AuthRateLimitService` (Redis-backed) — per-policy progressive backoff + shared strike escalation
- **Policies**:
  | Policy | Limit | Window | Used by |
  |---|---|---|---|
  | `login` | 5 | 60s | Login |
  | `forgot-password` | 3 | 300s | ForgotPassword |
  | `reset-password` | 3 | 300s | ResetPassword |
  | `change-password` | 3 | 300s | ChangePassword (initiate + complete) |
- **Strikes are shared** across all policies via `rate_limit:{identifier}:strikes` key — abuse on any endpoint escalates lockout for all
- **Progressive backoff levels** (same for all policies, triggered per-policy window exceeded):
  | Strike | Cooldown | Message |
  |---|---|---|
  | 1st | 60s | — |
  | 2nd | 5 min | — |
  | 3rd | 15 min | — |
  | 4th+ | 30 min | "Account temporarily locked. Too many repeated violations." |
- **Tracking**: Per `{identifier}|{IP}` composite key; per-policy attempts stored at `rate_limit:{id}:{policy}:attempts` (JSON timestamp array)
- **Sliding window**: Each policy tracks timestamps of last N attempts within rolling M-second window
- **Suspicious login email**: When all 5 login attempts are exhausted (`remainingAttempts==0`), Hangfire enqueues `SendSuspiciousLoginAlertAsync` which sends an email with IP, timestamp, user agent, and security recommendations. Deduplicated to 1/hr per user via `NotificationAudits` table.
- **Frontend**: `AuthService.Login` reads `retryAfter` from 429 response body and `remainingAttempts` from 401; `Login.razor` shows live countdown with server-exact cooldown + "X attempts remaining" on failed login
- **Successful auth** calls `ClearAsync` — removes ALL policy attempt keys + strikes + lockout for that client
- **Colors**: Warm amber/gold feedback panels — no blue/purple/cyan/teal/gradient AI palette
- **Not rate-limited**: `refresh` and `logout` (stateless / authorized only)

### API Endpoints (Key Routes)
| Method | Path | Auth Role |
|---|---|---|
| POST | `api/auth/login` | Anonymous (rate-limited 5/min) |
| POST | `api/auth/refresh` | Anonymous (cookie) |
| GET | `api/users` | All roles |
| GET | `api/users/{id}/transactions?count=N` | All roles |
| POST | `api/users/{id:guid}/adjust-balance` | Maker, SuperAdmin |
| POST | `api/users/transactions/{id}/approve` | Approver, SuperAdminApprover |
| POST | `api/users/transactions/{id}/reject` | Approver, SuperAdminApprover |
| GET | `api/organizations` | All roles |
| POST | `api/organizations/{id}/adjust-balance` | SuperAdmin, CEO |
| POST | `api/organizations/{id}/request-pending-adjustment` | SuperAdmin (4-eyes flow) |
| GET | `api/organizations/{id}/transactions?status=&count=N` | All roles |
| GET | `api/audit/auth-logs` | All roles |
| GET | `api/audit/sessions?userId=&fromDate=&toDate=&page=1&pageSize=50` | All roles (tenant-scoped by explicit filters; UI role-gated by `Roles.AuditTrail`) |
| POST | `api/audit/search` | All roles (paginated forensic query) |
| GET | `api/transactions/batch/{batchId:guid}?page=1&pageSize=50` | All roles (tenant-scoped by EF filters; UI role-gated by `Roles.AuditTrail`) |
| GET/POST | `api/budgets` | CEO |
| POST | `api/excel/parse-cardholders/{orgId}` | Maker, SuperAdmin |
| GET/POST | `api/accounts` | All roles |
| GET | `api/system/health-pulse` | SuperAdmin |

### Frontend Routes (`@page`)
| URL | Component | Auth |
|---|---|---|
| `/` | `Home.razor` | All roles |
| `/login` | `Auth/Login.razor` | Anonymous |
| `/forgot-password` | `Auth/ForgotPassword.razor` | Anonymous |
| `/verify-email` | `Auth/VerifyEmail.razor` | Anonymous |
| `/profile`, `/profile/{UserId}` | `Profile.razor` | Authorize |
| `/pending-requests` | `PendingRequests.razor` | Maker, Approver, SuperAdmin, SuperAdminApprover |
| `/transactions` | `Transactions.razor` | Authorize |
| `/accounts` | `Accounts.razor` | Authorize |
| `/budgets` | `Budgets.razor` | CEO |
| `/reports` | `Reports.razor` | Authorize |
| `/settings` | `Settings.razor` | Authorize |
| `/admin/audit` | `Admin/AuditExplorer.razor` | `Roles.AuditTrail` = SuperAdmin, SuperAdminApprover, CEO, Maker, Approver (NavMenu link uses the same constant); `?view=sessions&userId=` opens the optional login-sessions view |
| `/admin/batch/{BatchId:guid}` | `Admin/BatchDetails.razor` | `Roles.AuditTrail` (same gate as Audit Trail; rows tenant-scoped server-side) |
| `/admin/users` | `Admin/ManageUsers.razor` | SuperAdmin, CEO |
| `/admin/organizations` | `Admin/ManageOrganizations.razor` | SuperAdmin |
| `/admin/organizations/{Id:guid}` | `Admin/OrganizationProfile.razor` | SuperAdmin |
| `/admin/system` | `Admin/SystemControls.razor` | SuperAdmin |
| `/admin/docs` | `Admin/SystemDocs.razor` | SuperAdmin |
| `/admin/login-logs` | `Admin/LoginLogs.razor` | SuperAdmin |
| `/admin/bulk-upload-manager` | `Admin/BulkUploadManager.razor` | SuperAdmin |
| `/not-found` | `NotFound.razor` | Anonymous |
| `/Error` | `Error.razor` | Anonymous |
| `/weather` | `Weather.razor` | n/a |
| WASM `/counter` | `FMC.Client/Pages/Counter.razor` | n/a |

---

## §4. Database Schema / Data Models

### Core Entities (`FMC.Domain.Entities`)

```
ApplicationUser : IdentityUser
  ├── FirstName, LastName, IsActive, CreatedAt, LastLoginAt
  ├── RefreshToken, RefreshTokenExpiryTime
  ├── Organization (string), OrganizationId (Guid?)
  └── OrganizationInfo (nav → Organization)

Organization : BaseEntity
  ├── Name, Description, IsActive, IsDeleted, DeletedAt
  ├── WalletLimit (decimal), UsageBaseline (decimal)
  ├── ChiefExecutiveId, AccountNumber (16-digit)
  └── Users (ICollection<ApplicationUser>)

Cardholder : ITenantEntity
  ├── Id, TenantId, AccountNumber (16-digit)
  ├── FirstName, LastName, Email, IsActive
  ├── OrganizationId, IdentityUserId
  └── Account (nav)

Account : BaseEntity
  ├── Name, Balance (decimal), RowVersion (concurrency)
  └── OrganizationId (Guid?)

Transaction : BaseEntity
  ├── Date, Amount (decimal), Label, AccountId
  ├── Category (string: "Org Adjustment Pending", "System Adjustment", "Subscriber Allotment")
  ├── Status (string: "Pending", "Completed", "Approved", "Rejected")
  ├── MakerId, ApproverId, ActionDate, RejectionReason
  ├── OrganizationId, BatchId, IdempotencyKey (unique)
  └── ParentTransactionId (self-ref)

AuditLog : ITenantEntity
  ├── Id (long), TenantId, UserId
  ├── Action (string), EntityType, EntityId, EntityName
  ├── Amount (decimal?), Label, PerformedBy, Details (JSON)
  ├── Device, IpAddress, CreatedAt
  └── Organization (computed at query time, not stored)

SystemAlert : ITenantEntity
  ├── Id (long), Title, Message, Severity (enum: Info/Warning/Critical/Security)
  ├── IsResolved, ResolvedBy, ResolvedAt
  └── EntityId, EntityType

NotificationAudit
  ├── Id (long), NotificationKey (unique — idempotency fingerprint)
  ├── Recipient, ActionType, EntityId, ProviderMessageId
  ├── SentAt, Status, ErrorMessage
  └── Used for Hangfire email dedup across all notification types

Budget : BaseEntity
  └── Category, Limit (decimal), Period

BaseEntity (abstract)
  ├── Id (Guid)
  └── TenantId (multi-tenant key)

ITenantEntity (interface)
  └── TenantId
```

### Auth Roles (`FMC.Shared.Auth.Roles`)
| Constant | Description |
|---|---|
| `SuperAdmin` | System admin, complete access |
| `CEO` | Business privilege, org-wide financial records |
| `Maker` | Initiates credit/debit requests (4-eyes principle: cannot approve own) |
| `Approver` | Authorizes/rejects pending transactions |
| `SuperAdminApprover` | Cross-org approval authority for org-level adjustments |
| `User` | Standard user, personal data only |
| `AuditTrail` | Comma-separated role set (`SuperAdmin,SuperAdminApprover,CEO,Maker,Approver`) shared by the Audit Explorer page gate, the NavMenu link and the AccessDenied circuit retry; data is still tenant-scoped server-side |

### Global Query Filters (`ApplicationDbContext`)
- `Transaction`: `t.TenantId == currentUser.TenantId` (bypassed for SuperAdmin/SuperAdminApprover via `_currentUserService` check)
- `Organization`: `o.IsDeleted == false`
- `Account`, `Cardholder`, `SystemAlert`: all tenant-scoped

---

## §5. Golden Reference Files

Best-structured, well-documented files to use as patterns:

### Backend
| File | Why |
|---|---|
| `FMC.Domain\Entities\Transaction.cs` | Every property XML-documented, clear financial workflow model |
| `FMC.Infrastructure\Services\LedgerService.cs` | Atomic ledger ops, concurrency retry, clean single-responsibility |
| `FMC.Infrastructure\Resilience\ResiliencePolicies.cs` | Centralized Polly policies, excellent pattern documentation |
| `FMC.Infrastructure\Repositories\ResilientOrganizationRepository.cs` | Textbook decorator pattern with Polly |
| `FMC.Application\Interfaces\IOrganizationService.cs` | Every method documented (summary, params, returns, exceptions) |

### Frontend
| File | Why |
|---|---|
| `FMC/FMC/Authentication/AuthenticationHeaderHandler.cs` | Delegating handler, JWT attach + expiry handling |
| `FMC/FMC/Authentication/CorrelationIdDelegatingHandler.cs` | Propagates Blazor circuit TraceIdentifier to API via X-Correlation-ID header |
| `FMC/FMC/Services/Api/OrganizationApiService.cs` | Clean HTTP client wrapper, event-based cache invalidation |
| `FMC/FMC/Components/Pages/Admin/Dialogs/PendingDetailDialog.razor` | Complete dialog pattern: liquidity flow diagram, glassmorphism, batch breakdown, full-page outcome overlays |

### Middleware & Infrastructure
| File | Why |
|---|---|
| `FMC.Api\Middleware\CorrelationIdMiddleware.cs` | Zero-cost distributed tracing: reads/propagates X-Correlation-ID across all requests |
| `FMC.Api\Middleware\GlobalExceptionHandler.cs` | Standardized JSON error envelope with correlation IDs |
| `FMC.Api\Filters\IdempotencyFilter.cs` | API-level duplicate request prevention via Idempotency-Key header |
| `FMC.Infrastructure\Data\DatabaseInitializer.cs` | Clean DB schema sync + seed logic extracted from Program.cs |

### Rate Limiting & Security
| File | Why |
|---|---|
| `FMC.Infrastructure\Services\AuthRateLimitService.cs` | Enterprise progressive backoff with Redis — sliding window + strikes escalation + account lockout |
| `FMC.Application\Interfaces\IAuthRateLimitService.cs` | Clean interface for rate-limit check/record/clear |
| `FMC\FMC\Services\Api\AuthService.cs` | Frontend HTTP client that reads `retryAfter` from 429 response and `remainingAttempts` from 401 |
| `FMC\FMC\Components\Pages\Auth\Login.razor` | Server-authoritative countdown with token-based warning alert, remaining attempt counter and live-region announcements |
| `FMC.Infrastructure\BackgroundJobs\NotificationJobService.cs` | Hangfire jobs for all email notifications including suspicious login alert |
| `FMC.Infrastructure\Services\EmailTemplateService.cs` | Premium HTML email templates with Nationlink branding, includes `GenerateSuspiciousLoginAlertEmail` |

---

## §6 Page / Component Inventory

Fast lookup: grep a page, dialog, card, or component name here, then read only the matching section. Paths in this section are relative to `FMC/FMC/Components/`. Line numbers are anchors at the time of writing; confirm with a targeted read before editing.

### Page → contents

| Page | Entry file | Cards / sections | Dialogs opened from it |
|---|---|---|---|
| Home | `Pages/Home.razor` + `.razor.css` | Glass Vault dashboard: Outfit title + Roboto Mono `FMC · GOVERNED OPERATIONS` meta, translucent blurred KPI/main/audit surfaces; wallet health cards, liquidity diagram; activity tooltip uses one tokenized `::deep` rule set (no duplicate white-on-white labels in light mode); SuperAdmin/SuperAdminApprover pending surface tokenized (`.fmc-pending-surface`); wallet header and equal columns shrink with the drawer (`min-width:0`, flexible search pill); cardholder + recent-settlements tables wrapped in `.fmc-table-scroll`; embeds `Admin/SystemHealthPanel` at L620 | — |
| System Health Panel (embedded) | `Admin/SystemHealthPanel.razor` | heading L19, infra list L101-111, global alert L239-245; Glass Vault tokens in `SystemHealthPanel.razor.css` (surface/radius/blur/status); data `FMC.Infrastructure/Services/SystemHealthService.cs` | — |
| Pending Requests | `Pages/PendingRequests.razor` (styles extracted to `wwwroot/css/pending-requests.css`, linked from `App.razor`; no inline `<style>` in the component) | pending queue, role-based filters; ACTION REQUIRED is the eager tab, other tabs fetched with server-side status/category filters on first activation; interactive-only load with parallel current-user lookup; explicit `--fmc-col-*` widths on all 5 `MudTh` (base 14/32/18/18/18, drawer-open 13/29/18/17/23) with `table-layout:fixed` on the real table element, 900px min-width, fixed 44px action icons and wrapping recipient/label text; phone cards ≤768px with 2×2 tab grid; default date range All; accessible tablist/date/pager controls; tokenized Glass Vault styling: Outfit headings, Roboto Mono data, indigo/blue accent only, 12%-alpha tinted status chips with borders, flat surfaces and thin dividers (no gradients/glow/hardcoded theme colors), 44px targets and one visible focus ring per composite control (no double outline on date/search), reduced-motion coverage; toolbar stays one non-wrapping row with the drawer open (search pill flexes, label truncates) and stacks only at ≤768px; batch rejection uses the shared full-page `RejectBatchConfirmationDialog`; phone cards keep the text+icon `.fmc-mobile-approve-btn` / `.fmc-mobile-reject-btn` buttons while the desktop table uses icon-only `.fmc-row-action` buttons; New Debit is disabled with a "currently unavailable" tooltip/aria label; Stopwatch timing log + `PendingRequestsPerformanceTests` regression guard | `UserSelectionDialog`, `UserBalanceDialog`, `BulkUploadDialog`, `PendingDetailDialog`, `SecurityVerificationDialog`, `RejectionDialog`, `RejectBatchConfirmationDialog` (all token-tinted, 44px actions; detail flow diagram is static) |
| Transactions | `Pages/Transactions.razor` + `.razor.css` | main surface; bulk rows carry a read-only "Source upload" link that opens the related upload audit detail; keyboard-accessible rows (dedicated detail icon button, focusable phone cards with Enter/Space), readable phone type (≥0.75rem, no opacity dimming), desktop and phone pagers use the shared Pending Requests `.fmc-pager-*` / `.fmc-mobile-pager-*` markup and global CSS (10/25/50/100 rows, first/prev/count/next/last) plus a single always-present `.fmc-page-hint` last row ("More results on the next page" / "End of activity — all N records shown") — the decorative "END OF ACTIVITY" dividers were removed as duplicates; the filter toolbar now uses the exact Transactions/Pending Requests `.fmc-toolbar` composition (icon + "RECENT ACTIVITY" + subtitle, then category pills, quick dates, custom dates, search pill and exports) and wraps on available width, so the controls stop overlapping the heading when the drawer is open; selecting UPLOADS swaps the table body for the shared `UploadHistoryPanel` (grouped upload history) while all other categories keep the normal audit table; date pills, search and paging are now server-side via `GET api/transactions/recent-paged` (with server-side batch collapsing so summaries keep their `SubTransactions` breakdown), while the default load still fetches only 50 rows from `GET api/transactions/recent`; both desktop and phone pagers request pages from the server and show skeletons while loading; its shared `.fmc-search-pill` keeps the 200px minimum with `flex:0 0 auto` and a 48px height at ≤768px, so it no longer becomes a tall oval; the "Transaction History" title uses a fluid `clamp()` with `white-space:nowrap` to stay on one line; the table grows to its rows (no `FixedHeader` and no inner vertical scrollbar — the page scrolls) using `fmc-premium-table`, `--fmc-col-*` widths, fixed layout and `.fmc-table-scroll`; semantic credit/debit ledger pill before the timestamp, tokenized radii/colors, gradient text and side-tab stripe removed, user-account fallback resolved through one lookup dictionary instead of per-row scans | `AddTransactionDialog` L857 (Glass Vault styling in new `AddTransactionDialog.razor.css`), `PendingDetailDialog` L940-946 |
| Settings | `Pages/Settings.razor` | three `fmc-settings-card` panels L20/48/69 | `ChangePasswordDialog` L96 |
| Profile | `Pages/Profile.razor` + `Pages/Profile.razor.css` | sidebar and tab cards; tokenized Glass Vault palette and `--fmc-vault-radius`/`--fmc-radius-*` with no hardcoded colors; bounce easing and side-tab stripe removed; 44px tab/date/pager/export/Edit targets; eight pager buttons named; solid token avatar; menu activators named via `Layout/MainLayout.razor` + `wwwroot/js/a11y.js`; Activity Session toolbar wraps category filter, quick date range, custom date range, exports and full-width search instead of squeezing the search field; structured profile and activity skeletons with `aria-busy`; row-size buttons drive `MudTable.RowsPerPage`; PDF/XLS use `ActivityReportRow` with masked cardholder/card details in financial mode and Detail/Type/Status in security mode, named `<user>_<filter>_<timestamp>`; IP Address is the last export column in both modes; desktop Activity table adds an `IP ADDRESS` column after STATUS (Roboto Mono, `—` when missing) with a matching skeleton cell; phone cards show IP for every entry, not just ones without an amount | — |
| Reports | `Pages/Reports.razor` | report-type pills, org dropdown, per-type KPI and table sections | — |
| Budgets | `Pages/Budgets.razor` | budget cards | — |
| Accounts | `Pages/Accounts.razor` | account table and cards | — |
| Manage Users | `Pages/Admin/ManageUsers.razor` | three panels L32/43/55 | `UserDialog` L227/244-246 |
| Manage Organizations | `Pages/Admin/ManageOrganizations.razor` | org surface L75 | `OrganizationDialog` L391/402-404 |
| Organization Profile | `Pages/Admin/OrganizationProfile.razor` | glass cards and `liquidityCard` fragment L43/54/71/97/168/280/314/337/361 | `OrganizationBalanceDialog` L591-598, `UserBalanceDialog` L609-616, `OrganizationDialog` L629-635 |
| Full Batch View | `Pages/Admin/BatchDetails.razor` + `.razor.css` | role-gated by `Roles.AuditTrail`; reads `GET api/transactions/batch/{batchId}?page=1&pageSize=50` because workbook bytes are never stored; one whole-batch summary strip (count, total magnitude, statuses) plus server-side paged desktop table and phone cards with mono amounts and tinted credit/debit ink; reached from the BATCH BREAKDOWN "View full batch ->" link when a batch has more than 20 items | |
| Audit Explorer | `Pages/Admin/AuditExplorer.razor` + `.razor.css` | audit surface with an EVENTS / SESSIONS toggle; the `.fmc-main-surface` uses the same frosted-glass treatment as Transactions, driven by non-scoped `html.dark` / `html:not(.dark)` overrides; toolbar reflows from its real container width (`@container fmc-audit-toolbar`) so date filters and search stay contained when the drawer is open; role-gated by `Roles.AuditTrail` (SuperAdmin/SuperAdminApprover/CEO/Maker/Approver) — the NavMenu link uses the same constant so visibility and access cannot drift; tenants see only their own data (server-side `TenantId` scoping in `AuditController`/`AuditService`, no API change); `UPLOADS` action filter for `BULK_*` events; the recent-activity toolbar reflows from its own measured width (`@container fmc-audit-toolbar`): wide containers use a grid with heading, view/category/quick-date pills and a compact 260px custom date range that shows both full years on row 1, with search and Excel/PDF on row 2; narrower containers wrap in the same order, with the heading on the left and the view/category/quick-date groups right-aligned as a block by an auto margin (never stretched), the date range immediately after the quick dates and exports + search on row 2; date labels are visually hidden but still accessible and the two date inputs are compacted to fit; the phone breakpoint stacks everything; filter groups size to their content instead of stretching; search is server-side (`AuditLogQueryDto.Search`) and both desktop/phone pagers drive `_query.Page`/`PageSize` with `TotalCount`, so a multi-year range stays fast; no standalone bulk-group row: bulk events are hidden as rows, and when a `BATCH_SUBMITTED` event carries an `UploadCorrelationId` its row (desktop and phone card) gains a chevron that expands the related `BULK_*` events with `HH:mm:ss` children and FROM → TO diff lines via the shared `BulkAuditGrouper`; the toggle appears only when there is at least one row edit, so upload-only batches have no group row and no dropdown; non-bulk rows stay flat; exports include the raw bulk events; desktop and phone pagers use the same `.fmc-pager-*` / `.fmc-mobile-pager-*` markup and global CSS as Pending Requests, with an always-present `.fmc-page-hint` last row for more/no-more results | `AuditDetailDialog` |
| System Controls | `Pages/Admin/SystemControls.razor` | maintenance controls | `SecurityVerificationDialog` L895, `MaintenanceSuccessDialog` L920/969 |
| Bulk Upload Manager | `Pages/Admin/BulkUploadManager.razor` | Glass Vault header: Outfit title, flat tinted icon tile, tokenized 44px buttons, responsive wrap. custom semantic table (no `MudTable`): sticky tracked header with `aria-sort`, 64px rows, 3px financial bar, tinted mono card chip, tinted bordered status chip, visible error detail, tokenized full-width search/pager and a centered trailing hint row ("more rows on the next page" / "End of batch"); `<colgroup>` widths (narrow #, centered CARD NUMBER and VALIDATION) and one cohesive token palette; a card list replaces the table at ≤768px. **Edit** enters inline edit mode on all uploaded rows (no picker, no edit dialog); the header swaps Edit / Sync & Validate / Commit Batch for Cancel / Save Changes. Subscriber, card and amount become inline inputs; a per-row Delete/restore icon appears only in edit mode and marks a row for removal. Cancel drops the whole working copy; plain Save audits `BULK_ROW_EDITED` (row number, before/after, amount delta) and `BULK_ROW_REMOVED` (before snapshot) before applying changes. No Add-to-Batch path and no sidebar: the ledger spans the full container, and Total Allocation lives inside the single full-width BATCH READY / ACTION REQUIRED pill (mono credit/debit ink, wraps at phone widths). Commit Batch remains disabled while any row has a validation error and is gated by step-up verification; Commit and Save show a whole-page Glass Vault busy overlay (inline button spinner kept) and Cancel/Edit are disabled while busy; organization-scoped Upload History: quick date pills (ALL/7D/1M/3M/1Y), custom start/end dates, icon-only refresh button after the date inputs, a search pill filling the remaining toolbar width, 10-row default paging with its own centered end hint, and events grouped per upload by `UploadCorrelationId` (`AuditLogDto.EntityId`) via the shared `UploadHistoryPanel` with child `HH:mm:ss` timestamps and FROM → TO diff lines; the multipart file name now comes from `IBrowserFile.Name`. | `SecurityVerificationDialog` (commit gate) |
| Login Logs | `Pages/Admin/LoginLogs.razor` | log panel L17, card rows L131-140 | — |
| System Docs | `Pages/Admin/SystemDocs.razor` | doc nav L42, doc paper L92 | — |
| Login | `Pages/Auth/Login.razor` | wrapped in `Layout/AuthShell`; maintenance warning, rate-limit countdown and error alert with `role=status`/`role=alert`; sr-only `ValidationSummary`; `HelperId` hints on both inputs | — |
| Access Denied | `Pages/Auth/AccessDenied.razor` + `Shared/AccessDeniedCard.razor(.css)` | `/Account/AccessDenied`, `AllowAnonymous`, BlankLayout; cookie scheme `AccessDeniedPath` target; role-safe ReturnUrl "Go back", "Go to Dashboard" and logout/sign-in-again actions; same card used by `Routes.razor` `NotAuthorized`; on circuit first render the card resolves `AuthenticationStateProvider`, logs roles (`[AccessDeniedCard]`), and if the circuit has any `Roles.AuditTrail` role it retries client-side to a safe local ReturnUrl (or `/`) without `forceLoad`, never to AccessDenied itself — recovering from a prerender role check that failed on refresh | — |
| Forgot Password | `Pages/Auth/ForgotPassword.razor` | wrapped in `Layout/AuthShell`; two-step form (request/reset), `role=alert`/`role=status` alerts, sr-only `ValidationSummary`, named resend button replaces OTP adornment, `HelperId` hints with password requirement | — |
| Auth Shell (shared) | `Layout/AuthShell.razor` | split glass brand/action frame: NLK brand, governed-access principles, Outfit headings, mono meta, Outfit/Roboto/Mono type ramp; panel rule, primary CTA slot | — |
| Verify Email | `Pages/Auth/VerifyEmail.razor` | `MudCard` L12 | — |
| Maker Dashboard (embedded) | `Dashboard/MakerDashboard.razor` + `Dashboard/MakerDashboard.razor.css` | Glass Vault KPI cards and main surfaces, Outfit heading + mono role meta; action palette is solid primary Credit, muted/disabled Debit with "currently unavailable" tooltip and aria label, neutral translucent surface with thin divider Bulk Upload (8px radius, 44px, no gradients/glow, focus ring); cards are `role="group"` with nested action buttons stopped from bubbling; KPI cards shrink with the drawer (`min-width:0`); batch and individual cards share the same text+icon `.fmc-action-btn` approve/reject buttons, show their status pill under the amount for all roles, and use the same full-page `RejectBatchConfirmationDialog` confirmation (Go Back / Confirm Reject); individual rejection keeps a `RejectionDialog` reason prompt afterward, batch keeps its original flow; the shared overlay accepts `Title`/`Message` so the individual copy reads REJECT REQUEST; request cards are frosted Glass Vault surfaces that stretch to fill the panel, use tinted borders plus a small status dot instead of 4px side bars, and the queue hint shares the glass treatment; when 1-3 groups are queued the cards expand with reference/category/organization/requester metadata (batch cards also preview up to 3 items with a View-all action) so the space is used, while larger queues stay compact; when a single card is queued and tall enough, a short factual description and the shared liquidity-flow diagram (`.fmc-op-flow`, organization mother account → subscriber wallet, `is-reverse` for debits, desktop + mobile variants) sit under the 1-3 metadata grid; a batch uses its total and addresses "N cardholder wallets" with an "N Cardholders" / "MULTIPLE" destination; min-height keeps the block visible at every width; both the SuperAdmin mini card and the QUEUE panel end with a responsive token-tinted hint row (count + "View all requests" link) | `SecurityVerificationDialog`, `PendingDetailDialog`, `UserSelectionDialog`, `UserBalanceDialog`, `BulkUploadDialog` |
| App Shell (shared) | `Components/App.razor`, `Layout/MainLayout.razor`, `wwwroot/js/a11y.js` | app chrome and drawer; loads global `app.css` plus `css/pending-requests.css`; `fmcLabelMenuActivators` names MudMenu's generated activator wrappers (notifications, account) for screen readers | — |
| Audit Log Panel (embedded) | `Dashboard/AuditLogPanel.razor` | forensic telemetry stream, row `role="group"` with focus-visible path, Details button opens the unified Transaction Details dialog (same header/status/data rhythm as the maker pending card) and dismisses tooltip on Escape; floating tooltip uses one tokenized rule set for both themes (surface/divider/text tokens, ≥0.75rem labels, readable footer, wrapped label/value grid) | `AuditDetailDialog` L630 |
| Pending Approval Queue (embedded) | `Dashboard/PendingApprovalQueue.razor` | glass surface L14, `aria-pressed` filter/toggle state, translucent forensic tooltip | `AuditDetailDialog` L281-283 |

### Dialog / modal file index

| Dialog | File | Typical opener |
|---|---|---|
| `ChangePasswordDialog` | `Shared/Dialogs/ChangePasswordDialog.razor` | Settings |
| `AddTransactionDialog` | `Pages/AddTransactionDialog.razor` + `.razor.css` | Transactions; shared by New Credit / New Debit entry points, Glass Vault polished |
| `UserDialog` | `Pages/Admin/UserDialog.razor` | Manage Users |
| `UserBalanceDialog` | `Pages/Admin/UserBalanceDialog.razor` | Pending Requests, Organization Profile, Maker Dashboard; success/error outcomes use a full-page overlay portaled to `document.body` (`fmcMoveToBody`) so its `blur(12px) saturate(180%)` frosts the whole page like the Reject Batch overlay; card/icon animations match the batch confirmation and respect reduced motion; clicking the backdrop closes the dialog while the card keeps its own actions |
| `OrganizationDialog` | `Pages/Admin/OrganizationDialog.razor` | Manage Organizations, Organization Profile |
| `OrganizationBalanceDialog` | `Pages/Admin/OrganizationBalanceDialog.razor` | Organization Profile |
| `SecurityVerificationDialog` | `Pages/Admin/SecurityVerificationDialog.razor` | System Controls, UserDialog, balance dialogs, PendingDetailDialog, Maker Dashboard, Bulk Upload Manager (Commit Batch), `BulkUploadDialog` (Submit Batch) |
| `MaintenanceSuccessDialog` | `Pages/Admin/MaintenanceSuccessDialog.razor` | System Controls |
| `UserSelectionDialog` | `Pages/Admin/Dialogs/UserSelectionDialog.razor` | Pending Requests, Maker Dashboard |
| `RejectionDialog` | `Pages/Admin/Dialogs/RejectionDialog.razor` | Pending Requests, PendingDetailDialog, Maker Dashboard (individual rejection reason) |
| `RejectBatchConfirmationDialog` | `Shared/Dialogs/RejectBatchConfirmationDialog.razor` | Maker Dashboard (all approver roles) and Pending Requests; shared full-page Glass Vault `alertdialog` with centered Go Back / Confirm Reject; `Title`/`Message` default to REJECT BATCH and the batch count copy, and individual rejection passes REJECT REQUEST copy |
| `PendingDetailDialog` | `Pages/Admin/Dialogs/PendingDetailDialog.razor` | Pending Requests, Transactions, Maker Dashboard; shares one tokenized Transaction Details layer in `wwwroot/app.css` with `AuditDetailDialog` (tinted header status badge, mono IDs/amounts/timestamps, unified section rhythm and a flat flow diagram with one animated packet (no glow/gradient/depth cues); component `.razor.css` holds only dialog-specific surfaces; the header holds only the icon-only PDF (spinner while generating, green check on success, file-named snackbar) plus a copy-ID control beside the mono ID; Close/Cancel are back in the footer (phone order: Reject/Approve, Cancel, Close; desktop one right-aligned row); batch breakdown renders only the first 10 rows with a trailing-row hint ("Showing the first 10 of N · view full batch" or "End of batch — all N items shown"); MudDialog owns the only vertical scrollbar; success/error outcomes are full-page Glass Vault overlays portaled to `document.body` with the Done/Dismiss action centered below the text |
| `BulkUploadDialog` | `Pages/Admin/Dialogs/BulkUploadDialog.razor` | Pending Requests, Maker Dashboard; Glass Vault polish (vault radius/blur, 44px actions, focus rings, phone wrapping); password prompt for encrypted workbooks is a centered scrim overlay covering Prepare Your Data (auto-focused input, Enter submits, 3 attempts then 60s cooldown) with a tinted decrypt/parse progress overlay over the form while the entered password is verified; Agile-encrypted workbooks are decrypted via EPPlus fallback when NPOI cannot handle them; step-2 header shows a left-side signed TOTAL of all parsed rows (+ Credit / − Debit, Roboto Mono in DESIGN inks, wraps at phone widths); compact footer; Submit Batch is gated by `SecurityVerificationDialog` (cancel = no submission, no loader) and disabled when any row has an error; after verification a whole-page busy overlay shows "Submitting batch…" while the inline button spinner stays; carries upload correlation id into the manager |
| `AuditDetailDialog` | `Pages/Admin/Dialogs/AuditDetailDialog.razor` | Audit Explorer, audit panels, Transactions "Source upload"; `BULK_*` section with file name, SHA-256, counts, password flag, uploader and "View related changes" (all read through `BulkAuditGrouper.GetField`, which is case-insensitive and tolerates the `Recorded: … | {json}` prefix on financial details — fixes blank metadata, "No" password flag and an empty related-changes list); related events are listed with `HH:mm:ss` dates and FROM → TO diff lines; shares the same tokenized Transaction Details layer in `wwwroot/app.css` with `PendingDetailDialog`; tinted header status badge, mono forensic data, flat flow diagram with one direction-aware animated packet (reverse for debits, draw-in and arrival pulse, no glow/gradients); header holds icon-only PDF + copy-ID control, footer holds Close; batch breakdown renders the 20 persisted sample rows with a trailing-row hint ("Showing the first 20 of N items in this batch." plus a "View full batch ->" deep link to /admin/batch/{BatchId} when ItemCount > 20, else "End of batch - all N items shown"); the Details section shows only the clean "Recorded: ... PHT" prefix, never raw JSON; TryGetBatchData/GetMemo/GetCardNumber/GetOrgIdentity all read through BulkAuditGrouper.ExtractJson (prefix-tolerant) and scrolls horizontally only |
| `AuditLogDetailDialog` | `Pages/Admin/AuditLogDetailDialog.razor` | defined; no known opener |
| `AuditSessionGrouper` (shared helper) | `FMC.Application/Audit/AuditSessionGrouper.cs` | pure login/logout pairing used by the sessions query: explicit `SessionId` wins, legacy rows fall back to the most recent unmatched login with the same IP/device, unclosed sessions become `Active` or `Expired` after 12 hours |
| `BulkAuditGrouper` (shared helper) | `Shared/BulkAuditGrouper.cs` | Bulk Upload Manager history and Audit Trail; one grouping model for bulk events by correlation id plus FROM → TO row-diff parsing; `GetField(details, name)` is the shared, case-insensitive, prefix-tolerant Details reader used by `GetCorrelation`, `GetRowSnapshots` and `AuditDetailDialog.BulkField` |
| `SessionDetailDialog` | `Shared/SessionDetailDialog.razor` + `.razor.css` | opens on session row/card click; session id, user with the user id as a mono caption and the organization as a secondary-text caption underneath (org comes from the pairing login event's `EntityName`/`TenantId`, carried as its own DTO field and never encoded into `SessionId`/`UserId`), login/logout, status, duration, IP/device and all audited changes; a FINANCIAL ACTIVITY section appears only when a change carries an Amount, with signed net and action-aware direction; two-column layout: a narrow 150px identity/status rail with a LOGIN -> duration -> LOGOUT timeline, and an activity feed with one tinted financial panel (3px credit/debit bar per DESIGN) plus compact change rows; dialog capped at ~600px (`Style="max-width: 600px;"` with `MaxWidth.Small`, MudBlazor 9's 600px step — no `MaxWidth.Normal` member exists), 16px grid gaps, single column on small screens or whenever the dialog itself is under 700px (named container query), so the activity feed stacks below the rail instead of squeezing it; frosted Glass Vault surface (vault radius, translucent surface, `blur(var(--fmc-vault-blur))`, themed vault shadow) with the theme class applied on the portaled surface so ink tokens resolve; one 180ms ease-out entrance, reduced-motion safe |
| `SessionLogPanel` (shared component) | `Shared/SessionLogPanel.razor` + `.razor.css` | optional login-sessions view rendered by Audit Trail; no banner — one row per login/logout pair with status (`Active` / `Completed` / `Expired` after 12h), duration and change count; no amount column - amounts live in `SessionDetailDialog`; the Audit Trail search pill supplies `userId`; all five desktop headers sort via `MudTableSortLabel` and re-query from page 1 with `sortBy`/`sortDescending`, so ordering is server-side across every session (`AuditService` sorts before paging); USER / SESSION cells show an initial avatar, username, organization (or user id) and session id; phone cards carry the same organization caption; LOGIN/LOGOUT columns use MM/dd/yyyy HH:mm:ss; row click or the keyboard-accessible user-cell link opens the dialog at `MaxWidth.Small` / 600px (capped at ~600px, no redundant View button); desktop table and phone cards with the shared pager; fed by `GET api/audit/sessions` |
| `UploadHistoryPanel` (shared component) | `Shared/UploadHistoryPanel.razor` + `.razor.css` | grouped, paged, expandable upload history used by Bulk Upload Manager and the Audit Trail UPLOADS filter; parent owns the date/search toolbar and passes `Logs`/`Search`/`FromDate`/`ToDate`, the component owns grouping, paging, first-group expansion and FROM → TO diffs |
