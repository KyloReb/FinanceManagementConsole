using System.Text.Json;
using Bunit;
using FMC.Components.Pages.Admin.Dialogs;
using FMC.Shared.DTOs.Admin;
using FMC.Tests.Component.TestInfrastructure;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;

namespace FMC.Tests.Component;

public sealed class AuditDetailDialogTests
{
    [Fact]
    public async Task BulkUploadFile_ShowsMetadataAndRelatedChanges()
    {
        const string correlation = "dialog-batch";
        var now = DateTime.UtcNow;
        var upload = new AuditLogDto
        {
            Id = 1,
            Action = "BULK_FILE_UPLOADED",
            EntityName = "Protected.xlsx",
            Details = $"{{\"UploadCorrelationId\":\"{correlation}\",\"Sha256\":\"sha-abc123\",\"ValidCount\":2,\"RowCount\":3,\"PasswordProtected\":true}}",
            CreatedAt = now,
            PerformedBy = "david",
            Organization = "ACME"
        };
        var rowEdit = new AuditLogDto
        {
            Id = 2,
            Action = "BULK_ROW_EDITED",
            EntityName = "Protected.xlsx",
            Details = "{\"UploadCorrelationId\":\"dialog-batch\",\"RowBefore\":\"{\\\"RowNumber\\\":1,\\\"Amount\\\":100}\",\"RowAfter\":\"{\\\"RowNumber\\\":1,\\\"Amount\\\":200}\"}",
            CreatedAt = now.AddMinutes(1),
            PerformedBy = "david"
        };
        var history = JsonSerializer.Serialize(new List<AuditLogDto> { upload, rowEdit });

        var handler = ComponentTestContext.CreateHttpHandler(history, new List<string>());
        var client = ComponentTestContext.CreateHttpClient(handler);
        await using var ctx = ComponentTestContext.Create(configure: services =>
        {
            services.AddSingleton(client);
            ComponentTestContext.AddOrganizationService(services, client);
            ComponentTestContext.AddAdminService(services);
            ComponentTestContext.AddViewportMock(services);
            ComponentTestContext.AddPageServiceMocks(services);
        });

        var provider = ctx.Render(builder =>
        {
            builder.OpenComponent<MudPopoverProvider>(0);
            builder.CloseComponent();
            builder.OpenComponent<MudDialogProvider>(1);
            builder.CloseComponent();
        });
        await ctx.Services.GetRequiredService<IDialogService>().ShowAsync<AuditDetailDialog>(
            "Upload details", new DialogParameters<AuditDetailDialog> { { x => x.Log, upload } });
        provider.WaitForAssertion(() => Assert.Contains("Protected.xlsx", provider.Markup, StringComparison.Ordinal));

        var markup = provider.Markup;
        Assert.Contains("Protected.xlsx", markup, StringComparison.Ordinal);
        Assert.Contains("sha-abc123", markup, StringComparison.Ordinal);
        Assert.Contains("2 / 3", markup, StringComparison.Ordinal);
        Assert.Contains(correlation, markup, StringComparison.Ordinal);
        Assert.Contains("Yes", markup, StringComparison.Ordinal);
        Assert.Contains("View related changes (1)", markup, StringComparison.Ordinal);
        Assert.Contains("BULK_ROW_EDITED", markup, StringComparison.Ordinal);
        Assert.Contains("Row #1 · Amount", markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BatchSubmitted_WithSixtyItems_ShowsCleanMemoTwentySamplesAndFullBatchLink()
    {
        var batchId = Guid.NewGuid();
        var log = new AuditLogDto
        {
            Id = 7,
            Action = "BATCH_SUBMITTED",
            EntityName = "60 Cardholders (Bulk)",
            Organization = "ACME",
            Label = "Bulk Credit Allotment Initiation",
            Amount = 3540m,
            Details = BatchDetails(batchId, itemCount: 60, sampleCount: 20),
            CreatedAt = DateTime.UtcNow,
            PerformedBy = "maker-1"
        };

        var handler = ComponentTestContext.CreateHttpHandler("[]", new List<string>());
        var client = ComponentTestContext.CreateHttpClient(handler);
        await using var ctx = ComponentTestContext.Create(configure: services =>
        {
            services.AddSingleton(client);
            ComponentTestContext.AddOrganizationService(services, client);
            ComponentTestContext.AddAdminService(services);
            ComponentTestContext.AddViewportMock(services);
            ComponentTestContext.AddPageServiceMocks(services);
        });

        var provider = ctx.Render(builder =>
        {
            builder.OpenComponent<MudPopoverProvider>(0);
            builder.CloseComponent();
            builder.OpenComponent<MudDialogProvider>(1);
            builder.CloseComponent();
        });
        await ctx.Services.GetRequiredService<IDialogService>().ShowAsync<AuditDetailDialog>(
            "Transaction details", new DialogParameters<AuditDetailDialog> { { x => x.Log, log } });
        provider.WaitForAssertion(() => Assert.Contains("Subscriber-19", provider.Markup, StringComparison.Ordinal));

        var markup = provider.Markup;
        Assert.Equal(20, provider.FindAll("tbody tr").Count);
        Assert.Contains("Showing the first 20 of 60 items in this batch.", markup, StringComparison.Ordinal);
        Assert.Contains($"/admin/batch/{batchId:D}", markup, StringComparison.Ordinal);
        Assert.Contains("View full batch", markup, StringComparison.Ordinal);
        Assert.DoesNotContain("Subscriber-59", markup, StringComparison.Ordinal);
        Assert.DoesNotContain("\"Items\"", markup, StringComparison.Ordinal);
        Assert.DoesNotContain("UploadCorrelationId", markup, StringComparison.Ordinal);
        Assert.Contains("Recorded: Dec 14, 2026 16:15:56 PHT", markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BatchSubmitted_WithTwelveItems_HasNoFullBatchLink()
    {
        var batchId = Guid.NewGuid();
        var log = new AuditLogDto
        {
            Id = 8,
            Action = "BATCH_SUBMITTED",
            EntityName = "12 Cardholders (Bulk)",
            Organization = "ACME",
            Label = "Bulk Credit Allotment Initiation",
            Amount = 666m,
            Details = BatchDetails(batchId, itemCount: 12, sampleCount: 12),
            CreatedAt = DateTime.UtcNow,
            PerformedBy = "maker-1"
        };

        var handler = ComponentTestContext.CreateHttpHandler("[]", new List<string>());
        var client = ComponentTestContext.CreateHttpClient(handler);
        await using var ctx = ComponentTestContext.Create(configure: services =>
        {
            services.AddSingleton(client);
            ComponentTestContext.AddOrganizationService(services, client);
            ComponentTestContext.AddAdminService(services);
            ComponentTestContext.AddViewportMock(services);
            ComponentTestContext.AddPageServiceMocks(services);
        });

        var provider = ctx.Render(builder =>
        {
            builder.OpenComponent<MudPopoverProvider>(0);
            builder.CloseComponent();
            builder.OpenComponent<MudDialogProvider>(1);
            builder.CloseComponent();
        });
        await ctx.Services.GetRequiredService<IDialogService>().ShowAsync<AuditDetailDialog>(
            "Transaction details", new DialogParameters<AuditDetailDialog> { { x => x.Log, log } });
        provider.WaitForAssertion(() => Assert.Contains("Subscriber-11", provider.Markup, StringComparison.Ordinal));

        var markup = provider.Markup;
        Assert.Equal(12, provider.FindAll("tbody tr").Count);
        Assert.Contains("End of batch", markup, StringComparison.Ordinal);
        Assert.DoesNotContain("View full batch", markup, StringComparison.Ordinal);
        Assert.DoesNotContain("/admin/batch/", markup, StringComparison.Ordinal);
    }

    private static string BatchDetails(Guid batchId, int itemCount, int sampleCount)
    {
        var payload = new
        {
            BatchId = batchId,
            UploadCorrelationId = batchId,
            OrganizationId = Guid.NewGuid(),
            MakerName = "Maker One",
            TotalAmount = itemCount * 100m,
            ItemCount = itemCount,
            IsCredit = true,
            Items = Enumerable.Range(0, sampleCount).Select(i => new
            {
                CardNumber = $"636411234567{i:0000}",
                Amount = 100m + i,
                Subscriber = $"Subscriber-{i:D2}"
            }).ToList()
        };
        return "Recorded: Dec 14, 2026 16:15:56 PHT | " + JsonSerializer.Serialize(payload);
    }
}
