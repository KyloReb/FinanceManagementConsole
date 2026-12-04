using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FMC.Shared.Auth;
using FMC.Shared.DTOs.Admin;
using Moq;

namespace FMC.Tests.Api;

/// <summary>
/// Contract tests for the audit search HTTP envelope: the request accepts
/// page/pageSize, and the response carries items plus a totalCount independent
/// of the number of items in the current page.
/// </summary>
public sealed class AuditContractTests : IDisposable
{
    private readonly FmcApiFactory _factory;
    private readonly HttpClient _client;

    public AuditContractTests()
    {
        _factory = new FmcApiFactory();
        _client = _factory.CreateClient();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", TestJwt.CreateToken(new[] { Roles.SuperAdmin }));
    }

    [Fact]
    public async Task SearchLogs_ReturnsPagedEnvelopeWithItemsAndTotalCount()
    {
        var createdAt = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        var expected = new AuditLogSearchResultDto
        {
            TotalCount = 42,
            Items = new List<AuditLogDto>
            {
                new()
                {
                    Id = 11,
                    Action = "LOGIN",
                    UserName = "synthetic-user",
                    Organization = "synthetic-org",
                    CreatedAt = createdAt
                },
                new()
                {
                    Id = 10,
                    Action = "LOGIN",
                    PerformedBy = "synthetic-performer",
                    CreatedAt = createdAt.AddMinutes(-1)
                }
            }
        };

        AuditLogQueryDto? capturedQuery = null;
        _factory.Audit
            .Setup(service => service.SearchLogsAsync(It.IsAny<AuditLogQueryDto>()))
            .Callback<AuditLogQueryDto>(query => capturedQuery = query)
            .ReturnsAsync(expected);

        var response = await _client.PostAsJsonAsync(
            "/api/audit/search",
            new { page = 2, pageSize = 2, action = "LOGIN" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = document.RootElement;

        Assert.True(root.TryGetProperty("items", out var items));
        Assert.Equal(JsonValueKind.Array, items.ValueKind);
        Assert.Equal(2, items.GetArrayLength());

        Assert.True(root.TryGetProperty("totalCount", out var totalCount));
        Assert.Equal(42, totalCount.GetInt32());

        Assert.Equal(11, items[0].GetProperty("id").GetInt64());
        Assert.Equal("LOGIN", items[0].GetProperty("action").GetString());
        Assert.Equal("synthetic-user", items[0].GetProperty("userName").GetString());
        Assert.Equal("2026-01-02T03:04:05Z", items[0].GetProperty("createdAt").GetString());

        // The request contract must bind page/pageSize through to the service.
        Assert.NotNull(capturedQuery);
        Assert.Equal(2, capturedQuery!.Page);
        Assert.Equal(2, capturedQuery.PageSize);
        Assert.Equal("LOGIN", capturedQuery.Action);

        _factory.Audit.Verify(
            service => service.SearchLogsAsync(It.IsAny<AuditLogQueryDto>()),
            Times.Once);
    }

    [Fact]
    public void AuditLogQueryDto_HasStablePagingDefaults()
    {
        var query = new AuditLogQueryDto();

        Assert.Equal(1, query.Page);
        Assert.Equal(50, query.PageSize);
        Assert.Equal(0, new AuditLogSearchResultDto().TotalCount);
        Assert.Empty(new AuditLogSearchResultDto().Items);
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }
}
