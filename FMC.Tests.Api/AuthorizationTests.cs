using System.Net;
using System.Net.Http.Headers;
using FMC.Shared.Auth;
using FMC.Shared.DTOs.Admin;
using Moq;

namespace FMC.Tests.Api;

/// <summary>
/// Authentication and role-policy behaviour of the real JWT pipeline.
/// All tokens are synthetic and signed with the test-only key from TestJwt.
/// </summary>
public sealed class AuthorizationTests : IDisposable
{
    private readonly FmcApiFactory _factory;

    public AuthorizationTests()
    {
        _factory = new FmcApiFactory();
    }

    [Fact]
    public async Task ProtectedEndpoint_WithoutToken_Returns401()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync("/api/audit/logs");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData(Roles.User)]
    [InlineData("Viewer")]
    public async Task ProtectedEndpoint_WithUnauthorisedRole_Returns403(string role)
    {
        using var client = CreateAuthenticatedClient(new[] { role });

        var response = await client.GetAsync("/api/audit/logs");

        // Authenticated, but the role is absent from the endpoint's role list.
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task ProtectedEndpoint_WithAllowedRole_Returns200()
    {
        _factory.Audit
            .Setup(service => service.GetRecentLogsAsync(
                It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>()))
            .ReturnsAsync(new List<AuditLogDto>
            {
                new() { Id = 1, Action = "LOGIN", CreatedAt = DateTime.UtcNow }
            });

        using var client = CreateAuthenticatedClient(
            new[] { Roles.Maker },
            new[] { new KeyValuePair<string, string>("OrganizationId", "synthetic-org") });

        var response = await client.GetAsync("/api/audit/logs");

        // An org user reaches the action; tenant scoping is applied server-side.
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotEqual(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task PolicyProtectedEndpoint_WithWrongRole_Returns403()
    {
        // BudgetsController is decorated with [Authorize(Policy = Roles.CEO)].
        using var client = CreateAuthenticatedClient(new[] { Roles.Maker });

        var response = await client.GetAsync("/api/budgets");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    private HttpClient CreateAuthenticatedClient(
        IEnumerable<string> roles,
        IEnumerable<KeyValuePair<string, string>>? additionalClaims = null)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", TestJwt.CreateToken(roles, additionalClaims));
        return client;
    }

    public void Dispose()
    {
        _factory.Dispose();
    }
}
