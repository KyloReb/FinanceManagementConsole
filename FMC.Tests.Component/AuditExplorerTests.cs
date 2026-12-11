using System.Net;
using System.Net.Http;
using System.Text.Json;
using Bunit;
using FMC.Components.Pages.Admin;
using FMC.Shared.DTOs.Admin;
using FMC.Tests.Component.TestInfrastructure;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Moq.Protected;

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

    [Fact]
    public async Task BatchSubmitted_WithRowEdits_ExpandsChangesWithoutAGroupRow()
    {
        var correlation = "batch-with-edits";
        var now = DateTime.UtcNow;
        var logs = new List<AuditLogDto>
        {
            new()
            {
                Id = 1, Action = "BULK_FILE_UPLOADED", EntityName = "FMC_Bulk_Upload_Template.xlsx",
                Details = $"{{\"UploadCorrelationId\":\"{correlation}\",\"Sha256\":\"abc\",\"ValidCount\":2,\"RowCount\":2}}",
                CreatedAt = now.AddMinutes(-2), PerformedBy = "david", Organization = "ACME"
            },
            new()
            {
                Id = 2, Action = "BULK_ROW_EDITED", EntityName = "FMC_Bulk_Upload_Template.xlsx",
                Details = "{\"UploadCorrelationId\":\"batch-with-edits\",\"RowBefore\":\"{\\\"RowNumber\\\":1,\\\"Amount\\\":100}\",\"RowAfter\":\"{\\\"RowNumber\\\":1,\\\"Amount\\\":200}\"}",
                CreatedAt = now.AddMinutes(-1), PerformedBy = "david", Organization = "ACME"
            },
            new()
            {
                Id = 3, Action = "BATCH_SUBMITTED", EntityName = "2 Cardholders (Bulk)",
                Details = $"Recorded: Dec 10, 2026 16:15:56 | {{\"UploadCorrelationId\":\"{correlation}\",\"ItemCount\":2}}",
                Amount = 300m, CreatedAt = now, PerformedBy = "david", Organization = "ACME"
            }
        };
        var result = new AuditLogSearchResultDto { Items = logs, TotalCount = logs.Count };

        var handler = ComponentTestContext.CreateHttpHandler(JsonSerializer.Serialize(result), new List<string>());
        var client = ComponentTestContext.CreateHttpClient(handler);
        await using var ctx = ComponentTestContext.Create(configure: services =>
        {
            services.AddSingleton(client);
            ComponentTestContext.AddOrganizationService(services, client);
            ComponentTestContext.AddViewportMock(services);
            ComponentTestContext.AddPageServiceMocks(services);
        });

        var cut = ComponentTestContext.RenderWithMudProviders<AuditExplorer>(ctx);

        Assert.Empty(cut.FindAll(".fmc-audit-group-row"));
        Assert.Single(cut.FindAll(".fmc-audit-group-toggle"));
        Assert.Contains("Batch Submitted", cut.Markup, StringComparison.Ordinal);

        await cut.Find(".fmc-audit-group-toggle").ClickAsync(new Microsoft.AspNetCore.Components.Web.MouseEventArgs());

        Assert.Contains("Bulk Row Edited", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("Row #1 · Amount", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UploadOnlyBatch_HasNoGroupRowAndNoToggle()
    {
        var now = DateTime.UtcNow;
        var logs = new List<AuditLogDto>
        {
            new()
            {
                Id = 1, Action = "BULK_FILE_UPLOADED", EntityName = "FMC_Bulk_Upload_Template.xlsx",
                Details = "{\"UploadCorrelationId\":\"upload-only\"}",
                CreatedAt = now.AddMinutes(-1), PerformedBy = "david", Organization = "ACME"
            },
            new()
            {
                Id = 2, Action = "BATCH_SUBMITTED", EntityName = "2 Cardholders (Bulk)",
                Details = "Recorded: Dec 10, 2026 16:15:56 | {\"UploadCorrelationId\":\"upload-only\",\"ItemCount\":2}",
                Amount = 300m, CreatedAt = now, PerformedBy = "david", Organization = "ACME"
            }
        };
        var result = new AuditLogSearchResultDto { Items = logs, TotalCount = logs.Count };

        var handler = ComponentTestContext.CreateHttpHandler(JsonSerializer.Serialize(result), new List<string>());
        var client = ComponentTestContext.CreateHttpClient(handler);
        await using var ctx = ComponentTestContext.Create(configure: services =>
        {
            services.AddSingleton(client);
            ComponentTestContext.AddOrganizationService(services, client);
            ComponentTestContext.AddViewportMock(services);
            ComponentTestContext.AddPageServiceMocks(services);
        });

        var cut = ComponentTestContext.RenderWithMudProviders<AuditExplorer>(ctx);

        Assert.Empty(cut.FindAll(".fmc-audit-group-row"));
        Assert.Empty(cut.FindAll(".fmc-audit-group-toggle"));
        Assert.DoesNotContain("FMC_Bulk_Upload_Template.xlsx", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchInput_SendsSearchTermToTheServer()
    {
        var requestBodies = new List<string>();
        var handler = new Mock<HttpMessageHandler>(MockBehavior.Loose);
        handler.Protected()
            .Setup<Task<HttpResponseMessage>>("SendAsync", ItExpr.IsAny<HttpRequestMessage>(), ItExpr.IsAny<CancellationToken>())
            .Returns(async (HttpRequestMessage request, CancellationToken _) =>
            {
                requestBodies.Add(request.Content == null ? "" : await request.Content.ReadAsStringAsync());
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(JsonSerializer.Serialize(new AuditLogSearchResultDto()))
                };
            });
        var client = ComponentTestContext.CreateHttpClient(handler);

        await using var ctx = ComponentTestContext.Create(configure: services =>
        {
            services.AddSingleton(client);
            ComponentTestContext.AddOrganizationService(services, client);
            ComponentTestContext.AddViewportMock(services);
            ComponentTestContext.AddPageServiceMocks(services);
        });

        var cut = ComponentTestContext.RenderWithMudProviders<AuditExplorer>(ctx);
        await cut.Find("input.fmc-search-pill-input")
            .TriggerEventAsync("oninput", new ChangeEventArgs { Value = "Alice" });

        cut.WaitForAssertion(
            () => Assert.Contains(requestBodies, body => body.Contains("Alice", StringComparison.OrdinalIgnoreCase)),
            TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task UploadsFilter_RendersSharedUploadHistoryInsteadOfAuditRows()
    {
        var now = DateTime.UtcNow;
        var logs = new List<AuditLogDto>
        {
            new()
            {
                Id = 1, Action = "BULK_FILE_UPLOADED", EntityName = "Filtered.xlsx",
                Details = "{\"UploadCorrelationId\":\"uploads-filter\"}",
                CreatedAt = now, PerformedBy = "david", Organization = "ACME"
            },
            new()
            {
                Id = 2, Action = "CREDIT", EntityName = "Ordinary entry",
                CreatedAt = now.AddMinutes(-1), PerformedBy = "david", Organization = "ACME"
            }
        };
        var result = new AuditLogSearchResultDto { Items = logs, TotalCount = logs.Count };

        var handler = ComponentTestContext.CreateHttpHandler(JsonSerializer.Serialize(result), new List<string>());
        var client = ComponentTestContext.CreateHttpClient(handler);
        await using var ctx = ComponentTestContext.Create(configure: services =>
        {
            services.AddSingleton(client);
            ComponentTestContext.AddOrganizationService(services, client);
            ComponentTestContext.AddViewportMock(services);
            ComponentTestContext.AddPageServiceMocks(services);
        });

        var cut = ComponentTestContext.RenderWithMudProviders<AuditExplorer>(ctx);
        var uploads = cut.FindAll("button.fmc-date-btn").First(b => b.TextContent.Trim() == "UPLOADS");
        await uploads.ClickAsync(new Microsoft.AspNetCore.Components.Web.MouseEventArgs());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fmc-history-panel")), TimeSpan.FromSeconds(5));
        Assert.Contains("Filtered.xlsx", cut.Markup, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll("tbody tr"));
    }
}
