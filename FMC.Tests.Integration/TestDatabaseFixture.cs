using FMC.Application.Interfaces;
using FMC.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Moq;
using Respawn;
using Testcontainers.MsSql;
using Xunit;

namespace FMC.Tests.Integration;

public class TestDatabaseFixture : IAsyncLifetime
{
    /// <summary>Synthetic, test-only tenant value; never a real customer identifier.</summary>
    public const string TestTenantId = "integration-test-tenant";

    /// <summary>Second synthetic tenant used to prove cross-tenant data is isolated.</summary>
    public const string OtherTenantId = "integration-test-tenant-b";

    private readonly MsSqlContainer _container = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest")
        .Build();

    private SqlConnection? _connection;
    private Respawner? _respawner;
    private bool _started;

    public string ConnectionString => _container.GetConnectionString();

    /// <summary>
    /// A non-elevated current-user stub so EF global tenant filters are actually exercised.
    /// </summary>
    public ICurrentUserService CreateCurrentUserService() => CreateCurrentUserService(TestTenantId);

    /// <summary>
    /// A non-elevated current-user stub scoped to the given tenant. An empty tenant
    /// deliberately exercises the write guard in ApplicationDbContext.SaveChangesAsync.
    /// </summary>
    public ICurrentUserService CreateCurrentUserService(string? tenantId)
    {
        var user = new Mock<ICurrentUserService>();
        user.SetupGet(u => u.TenantId).Returns(tenantId);
        user.SetupGet(u => u.IsSuperAdmin).Returns(false);
        user.SetupGet(u => u.IsSuperAdminApprover).Returns(false);
        user.SetupGet(u => u.OrganizationId).Returns((Guid?)null);
        return user.Object;
    }

    public ApplicationDbContext CreateDbContext() => CreateDbContext(TestTenantId);

    public ApplicationDbContext CreateDbContext(string? tenantId)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(ConnectionString)
            .Options;

        return new ApplicationDbContext(options, CreateCurrentUserService(tenantId));
    }

    public async Task InitializeAsync()
    {
        // Skipped tests must not touch Docker at all, so do not start the container
        // when integration tests are disabled.
        if (!IntegrationTestEnvironment.IsEnabled)
        {
            return;
        }

        await _container.StartAsync();
        _started = true;

        // Schema creation: the repository ships EF Core migrations in
        // FMC.Infrastructure/Migrations, so we apply the real migration history with
        // Database.MigrateAsync() (no EnsureCreated fallback, no app-source changes).
        await using (var db = CreateDbContext())
        {
            await db.Database.MigrateAsync();
        }

        // Hold a dedicated connection: a connection obtained from a disposed DbContext
        // would be disposed along with it, which breaks Respawn between tests.
        _connection = new SqlConnection(ConnectionString);
        await _connection.OpenAsync();

        _respawner = await Respawner.CreateAsync(_connection, new RespawnerOptions
        {
            DbAdapter = DbAdapter.SqlServer,
            SchemasToInclude = new[] { "dbo" }
        });
    }

    public async Task ResetDatabaseAsync()
    {
        if (_respawner is null || _connection is null)
        {
            return;
        }

        await _respawner.ResetAsync(_connection);
    }

    public async Task DisposeAsync()
    {
        if (_connection is not null)
        {
            await _connection.DisposeAsync();
        }

        if (_started)
        {
            await _container.DisposeAsync();
        }
    }
}

[CollectionDefinition("SharedDatabase")]
public class SharedDatabaseCollection : ICollectionFixture<TestDatabaseFixture>
{
}
