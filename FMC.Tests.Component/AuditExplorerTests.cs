using System.Text.Json;
using Bunit;
using FMC.Components.Pages.Admin;
using FMC.Shared.DTOs.Admin;
using FMC.Tests.Component.TestInfrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace FMC.Tests.Component;

public sealed class AuditExplorerTests
{
    [Fact]
    public async Task SearchResult_RendersTenRowsAndPager()
    {
        var logs = Enumerable.Range(1, 10)
            .Select(i => new AuditLogDto
            {
                Id = i,
                Action = "CREDIT",
                EntityName = $"Synthetic entity {i}",
                Organization = "Synthetic tenant",
                Label = "Synthetic adjustment",
                IpAddress = "127.0.0.1",
                Device = "test-device",
                PerformedBy = "test-runner",
                CreatedAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMinutes(i)
            })
            .ToList();
        var result = new AuditLogSearchResultDto { Items = logs, TotalCount = logs.Count };

        var requestUris = new List<string>();
        var handler = ComponentTestContext.CreateHttpHandler(JsonSerializer.Serialize(result), requestUris);
        var client = ComponentTestContext.CreateHttpClient(handler);

        await using var ctx = ComponentTestContext.Create(configure: services =>
        {
            services.AddSingleton(client);
            ComponentTestContext.AddOrganizationService(services, client);
            ComponentTestContext.AddViewportMock(services);
            ComponentTestContext.AddPageServiceMocks(services);
        });

        var cut = ComponentTestContext.RenderWithMudProviders<AuditExplorer>(ctx);

        Assert.Equal(10, cut.FindAll("tbody tr").Count);
        Assert.NotNull(cut.Find(".mud-table-pagination"));
        Assert.Contains(requestUris, uri => uri.Contains("api/audit/search", StringComparison.Ordinal));
    }
}
