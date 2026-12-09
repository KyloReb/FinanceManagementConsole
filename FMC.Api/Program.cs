using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using System.Text;
using Microsoft.AspNetCore.RateLimiting;
using FMC.Infrastructure.Authentication;
using FMC.Infrastructure.Data;
using FMC.Domain.Entities;
using FMC.Application.Interfaces;
using FMC.Application.Transactions.Queries;
using FMC.Infrastructure.Services;
using FMC.Infrastructure.Caching;
using FMC.Infrastructure.Repositories;
using FMC.Infrastructure.Resilience;
using FMC.Infrastructure.BackgroundJobs;
using FMC.Infrastructure.Diagnostics;
using FMC.Shared.Auth;
using Hangfire;
using Hangfire.SqlServer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using System.Text.Json;
using StackExchange.Redis;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
// Observability: traces + metrics via OTLP when configured, console exporter in development.
// Alert rules for 5xx, health failures and Hangfire job failures are documented in docs/RUNBOOK.md.
var otlpEndpoint = builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]
                   ?? Environment.GetEnvironmentVariable("OTEL_EXPORTER_OTLP_ENDPOINT");

// Console export is opt-in to avoid flooding the terminal with metric histograms locally.
var consoleExport = builder.Configuration.GetValue("OTEL:ConsoleExport", false) ||
                    string.Equals(Environment.GetEnvironmentVariable("OTEL_CONSOLE_EXPORT"),
                        "true", StringComparison.OrdinalIgnoreCase);

if (!builder.Environment.IsDevelopment())
{
    builder.Logging.AddJsonConsole(options =>
        options.JsonWriterOptions = new JsonWriterOptions { Indented = false });
}

builder.Services.AddOpenTelemetry()
    .ConfigureResource(resource => resource.AddService("fmc-api", serviceVersion: "1.0.0"))
    .WithTracing(tracing =>
    {
        tracing.AddAspNetCoreInstrumentation()
               .AddHttpClientInstrumentation()
               .AddSource("FMC.*");

        if (consoleExport)
        {
            tracing.AddConsoleExporter();
        }
        else if (!string.IsNullOrWhiteSpace(otlpEndpoint) &&
                 Uri.TryCreate(otlpEndpoint, UriKind.Absolute, out var traceEndpoint))
        {
            tracing.AddOtlpExporter(options => options.Endpoint = traceEndpoint);
        }
    })
    .WithMetrics(metrics =>
    {
        metrics.AddAspNetCoreInstrumentation()
               .AddHttpClientInstrumentation()
               .AddRuntimeInstrumentation();

        if (consoleExport)
        {
            metrics.AddConsoleExporter();
        }
        else if (!string.IsNullOrWhiteSpace(otlpEndpoint) &&
                 Uri.TryCreate(otlpEndpoint, UriKind.Absolute, out var metricEndpoint))
        {
            metrics.AddOtlpExporter(options => options.Endpoint = metricEndpoint);
        }
    });

#region Culture Configuration
var cultureInfo = new System.Globalization.CultureInfo("en-PH");
System.Globalization.CultureInfo.DefaultThreadCurrentCulture = cultureInfo;
System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = cultureInfo;
#endregion

builder.Services.AddControllers(options =>
{
    options.Filters.AddService<FMC.Api.Filters.IdempotencyFilter>();
});
builder.Services.AddScoped<FMC.Api.Filters.IdempotencyFilter>();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddHttpContextAccessor();
builder.Services.AddExceptionHandler<FMC.Api.Middleware.GlobalExceptionHandler>();
builder.Services.AddProblemDetails();

// 1. CORS Configuration — origins come exclusively from configuration.
// Local development supplies them via appsettings.Development.json or
// CorsSettings__AllowedOrigins__0 environment variables. Set
// CorsSettings:RequireConfiguredOrigins=true outside Development to fail fast.
var allowedOrigins = builder.Configuration.GetSection("CorsSettings:AllowedOrigins").Get<string[]>()
                     ?? Array.Empty<string>();

if (allowedOrigins.Length == 0 &&
    builder.Configuration.GetValue("CorsSettings:RequireConfiguredOrigins",
        !builder.Environment.IsDevelopment() &&
        !string.Equals(builder.Environment.EnvironmentName, "Testing", StringComparison.OrdinalIgnoreCase)))
{
    throw new InvalidOperationException(
        "CorsSettings:AllowedOrigins is empty. Configure at least one origin (for example CorsSettings__AllowedOrigins__0).");
}

builder.Services.AddCors(options =>
{
    options.AddPolicy("FmcCorsPolicy", policy =>
    {
        policy.WithOrigins(allowedOrigins)
              .AllowAnyMethod()
              .AllowAnyHeader()
              .AllowCredentials();
    });
});

// 2. Rate Limiting Configuration (Enterprise — Sliding Window + Progressive Backoff)
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddSlidingWindowLimiter("AuthPolicy", limiterOptions =>
    {
        limiterOptions.PermitLimit = 5;
        limiterOptions.Window = TimeSpan.FromMinutes(1);
        limiterOptions.SegmentsPerWindow = 4;
        limiterOptions.QueueLimit = 0;
    });
});
builder.Services.Configure<CookiePolicyOptions>(options =>
{
    options.MinimumSameSitePolicy = SameSiteMode.Lax;
    options.Secure = CookieSecurePolicy.SameAsRequest;
    options.HttpOnly = Microsoft.AspNetCore.CookiePolicy.HttpOnlyPolicy.Always;
});
// Caching Configuration
if (builder.Environment.IsDevelopment())
{
    // Use Memory Cache for easy local development without needing Redis
    builder.Services.AddDistributedMemoryCache();
}
else
{
    var redisConnection = builder.Configuration.GetConnectionString("RedisConnection");
    builder.Services.AddStackExchangeRedisCache(options =>
    {
        options.Configuration = redisConnection;
    });

    // Shared connection used by RedisCacheService to evict keys server-side by prefix.
    // RedisCache keeps its own connection for Get/Set; this one is only for SCAN-based
    // invalidation. AbortOnConnectFail=false keeps startup resilient to a brief outage.
    builder.Services.AddSingleton<IConnectionMultiplexer>(_ =>
    {
        var options = ConfigurationOptions.Parse(redisConnection!);
        options.AbortOnConnectFail = false;
        options.ConnectTimeout = 2_000;
        options.SyncTimeout = 2_000;
        return ConnectionMultiplexer.Connect(options);
    });
}

// ─────────────────────────────────────────────────────────────
// Hangfire Background Job Infrastructure
// Uses the same SQL Server DB — zero additional infrastructure cost.
// Jobs persist across restarts and are retried automatically on failure.
// ─────────────────────────────────────────────────────────────
builder.Services.AddHangfire(config => config
    .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
    .UseSimpleAssemblyNameTypeSerializer()
    .UseRecommendedSerializerSettings()
    .UseSqlServerStorage(
        builder.Configuration.GetConnectionString("DefaultConnection"),
        new SqlServerStorageOptions
        {
            CommandBatchMaxTimeout       = TimeSpan.FromMinutes(5),
            SlidingInvisibilityTimeout   = TimeSpan.FromMinutes(5),
            QueuePollInterval            = TimeSpan.Zero, // Immediately processes jobs
            UseRecommendedIsolationLevel = true,
            DisableGlobalLocks           = true
        }));

// Register the Hangfire background processing server
// WorkerCount: 2 workers is ideal for a company server; increase if email volume grows.
builder.Services.AddHangfireServer(options =>
{
    options.WorkerCount = 2;
    options.ServerName  = "FMC-BackgroundWorker";
    options.Queues      = new[] { "critical", "default", "low" };
});

// Authentication Settings
builder.Services.Configure<JwtSettings>(builder.Configuration.GetSection(JwtSettings.SectionName));

// Identity
builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
{
    // LOCKOUT SETTINGS (Anti-Brute Force)
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.AllowedForNewUsers = true;

    // PASSWORD SETTINGS — align with the UI contract ("Minimum 6 characters").
    // The default Identity policy requires uppercase, lowercase, digit AND a
    // non-alphanumeric symbol, which silently rejects otherwise-valid passwords
    // during reset/change flows. Keep it simple and consistent with the UI.
    options.Password.RequiredLength = 6;
    options.Password.RequiredUniqueChars = 1;
    options.Password.RequireDigit = false;
    options.Password.RequireLowercase = false;
    options.Password.RequireUppercase = false;
    options.Password.RequireNonAlphanumeric = false;
})
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddDefaultTokenProviders();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.None : CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Lax;
});

// JWT Authentication
var jwtSettings = builder.Configuration.GetSection(JwtSettings.SectionName).Get<JwtSettings>() 
                 ?? throw new InvalidOperationException("JwtSettings are missing.");

builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options =>
{
    options.Events = new JwtBearerEvents
    {
        OnAuthenticationFailed = context =>
        {
            if (context.Exception is SecurityTokenExpiredException)
            {
                context.Response.Headers.Append("Token-Expired", "true");
            }
            // Details are logged through the framework's structured logger; never
            // write token contents or validation details to the console.
            return Task.CompletedTask;
        }
    };
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = builder.Configuration.GetValue("JwtSettings:ValidateLifetime", true),
        ValidateIssuerSigningKey = true,
        ValidIssuer = jwtSettings.Issuer,
        ValidAudience = jwtSettings.Audience,
        IssuerSigningKey = new SymmetricSecurityKey(
            Encoding.UTF8.GetBytes(builder.Configuration["JwtSettings:Key"] ?? jwtSettings.Secret)),
        ClockSkew = TimeSpan.FromSeconds(30)
    };

});

// RBAC Authorization Policies
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(Roles.CEO, policy => policy.RequireRole(Roles.CEO, Roles.SuperAdmin));
    options.AddPolicy(Roles.Maker, policy => policy.RequireRole(Roles.Maker));
    options.AddPolicy(Roles.Approver, policy => policy.RequireRole(Roles.Approver));
    options.AddPolicy(Roles.SuperAdminApprover, policy => policy.RequireRole(Roles.SuperAdminApprover, Roles.Approver));
});

// Database with built-in EF Core transient fault retry (SQL Server)
// EnableRetryOnFailure automatically retries up to 5 times on known transient SQL errors.
// This is the first layer of resilience — Polly adds a second layer on top.
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("DefaultConnection"),
        sqlOptions => sqlOptions.EnableRetryOnFailure(
            maxRetryCount: 5,
            maxRetryDelay: TimeSpan.FromSeconds(10),
            errorNumbersToAdd: null)));

// DI for Layers
builder.Services.AddScoped<IApplicationDbContext>(provider => provider.GetRequiredService<ApplicationDbContext>());
builder.Services.AddScoped<IIdentityService, IdentityService>();
builder.Services.AddScoped<IAuditService, AuditService>();
// Resilience: Register the concrete repository (for the decorator to inject)
// and then override the interface binding with the resilient decorator.
// This means every time IOrganizationRepository is requested, the system gets
// a version that automatically retries on transient database faults.
builder.Services.AddScoped<OrganizationRepository>();
builder.Services.AddScoped<IOrganizationRepository, ResilientOrganizationRepository>();
builder.Services.AddScoped<IOrganizationService, OrganizationService>();
builder.Services.AddScoped<IJwtService, JwtService>();
builder.Services.AddScoped<ICurrentUserService, CurrentUserService>();
builder.Services.AddScoped<ICacheService, RedisCacheService>();
builder.Services.AddScoped<IAuthRateLimitService, AuthRateLimitService>();
builder.Services.AddScoped<DatabaseInitializer>();
builder.Services.AddScoped<ILedgerService, LedgerService>();
builder.Services.AddScoped<IEmailService, EmailService>();
builder.Services.AddScoped<IEmailTemplateService, EmailTemplateService>();
builder.Services.AddScoped<ISystemAlertService, SystemAlertService>();
builder.Services.AddScoped<IExcelParserService, FMC.Infrastructure.Services.ExcelParserService>();
builder.Services.AddScoped<IReconciliationService, ReconciliationService>();
builder.Services.AddScoped<ISystemHealthService, SystemHealthService>();

// Infrastructure Diagnostics & Monitoring
// Liveness = process is up. Readiness = all external dependencies are usable.
builder.Services.AddHealthChecks()
    .AddCheck("self", () => HealthCheckResult.Healthy("FMC API is online"),
        tags: new[] { "live", "ready" })
    .AddCheck<DatabaseHealthCheck>("database", tags: new[] { "ready", "database" })
    .AddCheck<RedisHealthCheck>("redis", tags: new[] { "ready", "cache" })
    .AddCheck<HangfireHealthCheck>("hangfire", tags: new[] { "ready", "jobs" });

// Background Job Services
// NotificationJobService is the typed job class that Hangfire instantiates in its own DI scope.
// IBackgroundJobService is the clean abstraction used by the notification handler.
builder.Services.AddScoped<NotificationJobService>();
builder.Services.AddScoped<MaintenanceJobService>();
builder.Services.AddScoped<IBackgroundJobService, HangfireBackgroundJobService>();
builder.Services.AddHostedService<FMC.Infrastructure.BackgroundServices.HealthMonitorService>();

// MediatR
builder.Services.AddMediatR(cfg => {
    cfg.RegisterServicesFromAssemblies(
        typeof(GetRecentTransactionsQuery).Assembly,
        typeof(OrganizationNotificationHandler).Assembly);
});

var app = builder.Build();

// Schema changes and seeding are release steps, NOT API startup steps.
// Only a developer who explicitly opts in (SeedOnStartup=true) may run the
// legacy initializer locally. Deployments apply docs/sql/fmc-migrations.sql first.
if (app.Environment.IsDevelopment() &&
    app.Configuration.GetValue("SeedOnStartup", false))
{
    using var seedScope = app.Services.CreateScope();
    var initializer = seedScope.ServiceProvider.GetRequiredService<DatabaseInitializer>();
    await initializer.InitializeAsync();
}

// Maintenance state recovery — restore from audit log after restart.
// Skipped in the contract-test environment, which has no persistent store.
if (!string.Equals(app.Environment.EnvironmentName, "Testing", StringComparison.OrdinalIgnoreCase))
using (var scope = app.Services.CreateScope())
{
    try
    {
        var cache = scope.ServiceProvider.GetRequiredService<ICacheService>();
        var audit = scope.ServiceProvider.GetRequiredService<IAuditService>();
        var isActive = await cache.GetAsync<bool>("maintenance:mode");
        if (!isActive)
        {
            var logs = await audit.GetRecentLogsAsync(20);
            var maintEvents = logs.Where(l => l.Action?.StartsWith("MAINTENANCE_", StringComparison.OrdinalIgnoreCase) == true)
                                  .OrderByDescending(l => l.CreatedAt).ToList();
            var lastEnabled = maintEvents.FirstOrDefault(e => e.Action == "MAINTENANCE_ENABLED");
            var lastDisabled = maintEvents.FirstOrDefault(e => e.Action == "MAINTENANCE_DISABLED");
            if (lastEnabled != null && (lastDisabled == null || lastEnabled.CreatedAt > lastDisabled.CreatedAt))
            {
                var details = lastEnabled.Details ?? "Maintenance auto-recovered from audit log.";
                var userName = lastEnabled.PerformedBy ?? "System (Recovery)";
                await cache.SetAsync("maintenance:mode", true, null);
                await cache.SetAsync("maintenance:message", details, null);
                await cache.SetAsync("maintenance:activated_by", userName, null);
                await cache.SetAsync("maintenance:activated_at", lastEnabled.CreatedAt.ToString("O"), null);
                await cache.SetAsync("maintenance:blocked_count", 0L, null);
                await cache.SetAsync("maintenance:mode_type", "full", null);
                Console.WriteLine($"[STARTUP] Maintenance state RECOVERED from audit log. Enabled at: {lastEnabled.CreatedAt:O}");
            }
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[STARTUP] Maintenance recovery skipped: {ex.Message}");
    }
}

// Configure the HTTP request pipeline.
// Correlation IDs propagate through logs and are echoed to callers.
var correlationLogger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("FMC.Correlation");
app.Use(async (context, next) =>
{
    var correlationId = context.Request.Headers["X-Correlation-Id"].FirstOrDefault();
    if (string.IsNullOrWhiteSpace(correlationId))
    {
        correlationId = Guid.NewGuid().ToString("N");
        context.Request.Headers["X-Correlation-Id"] = correlationId;
    }

    context.Response.Headers["X-Correlation-Id"] = correlationId;

    using (correlationLogger.BeginScope(new Dictionary<string, object>
           {
               ["CorrelationId"] = correlationId,
               ["TenantId"] = context.User.FindFirst("OrganizationId")?.Value ?? "anonymous"
           }))
    {
        await next();
    }
});

app.UseExceptionHandler();

// 3. Hide Swagger behind Development Environment Check (P2 #7)
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseStaticFiles();
if (!app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}

// 4. Inject CORS and Rate Limiting into HTTP Pipeline (before authentication/authorization)
app.UseCors("FmcCorsPolicy");
app.UseRateLimiter();

app.UseCookiePolicy();

app.UseAuthentication();
app.UseAuthorization();

// Maintenance Mode Middleware — blocks non-admin API requests when active
app.Use(async (context, next) =>
{
    var cache = context.RequestServices.GetRequiredService<ICacheService>();
    var isActive = await cache.GetAsync<bool>("maintenance:mode");
    if (isActive && !context.User.IsInRole(Roles.SuperAdmin) && !context.Request.Path.StartsWithSegments("/health") && !context.Request.Path.StartsWithSegments("/api/system/maintenance") && !context.Request.Path.StartsWithSegments("/api/auth/login") && !context.Request.Path.StartsWithSegments("/api/auth/forgot-password") && !context.Request.Path.StartsWithSegments("/api/auth/reset-password"))
    {
        context.Response.StatusCode = 503;
        context.Response.Headers["Retry-After"] = "30";
        await context.Response.WriteAsJsonAsync(new { error = "Service Unavailable", message = "System is undergoing maintenance.", retryAfter = 30 });
        return;
    }
    await next();
});

// Hangfire Dashboard — SuperAdmin + optional IP allowlist (see Hangfire:AllowedIpAddresses).
app.UseHangfireDashboard("/hangfire", new DashboardOptions
{
    Authorization = new[] { new FMC.Api.Filters.SuperAdminDashboardAuthorizationFilter() }
});

app.MapControllers();

// Liveness: process is running. Readiness: DB, Redis and Hangfire are reachable.
app.MapHealthChecks("/health/live", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("live"),
    ResponseWriter = WriteHealthResponse
});
app.MapHealthChecks("/health/ready", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("ready"),
    ResponseWriter = WriteHealthResponse
});
// Backwards-compatible alias for existing probes; same semantics as /health/ready.
app.MapHealthChecks("/health", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("ready"),
    ResponseWriter = WriteHealthResponse
});

static async Task WriteHealthResponse(HttpContext context, Microsoft.Extensions.Diagnostics.HealthChecks.HealthReport report)
{
    context.Response.ContentType = "application/json";
    var payload = new
    {
        status = report.Status.ToString(),
        checks = report.Entries.Select(entry => new
        {
            name = entry.Key,
            status = entry.Value.Status.ToString(),
            description = entry.Value.Description
        })
    };
    await context.Response.WriteAsJsonAsync(payload);
}

// ─────────────────────────────────────────────────────────────
// Recurrent Background Jobs (Hangfire) — registered in every real environment.
// Skipped for WebApplicationFactory contract tests (no SQL storage).
// ─────────────────────────────────────────────────────────────
if (!string.Equals(app.Environment.EnvironmentName, "Testing", StringComparison.OrdinalIgnoreCase))
using (var scope = app.Services.CreateScope())
{
    var recurringJobManager = scope.ServiceProvider.GetRequiredService<IRecurringJobManager>();
    
    // Daily cleanup of resolved system alerts older than 90 days.
    // This ensures the database remains lean while preserving recent history.
    recurringJobManager.AddOrUpdate<NotificationJobService>(
        "system-alerts-cleanup",
        job => job.CleanupOldSystemAlertsJobAsync(),
        Cron.Daily);

    // Nightly Ledger Integrity Check (Reconciliation)
    // Runs at 2:00 AM every day to ensure balance consistency across all accounts.
    recurringJobManager.AddOrUpdate<IReconciliationService>(
        "ledger-reconciliation",
        svc => svc.ReconcileAllAccountsAsync(default),
        Cron.Daily(2, 0));
}

app.Run();

