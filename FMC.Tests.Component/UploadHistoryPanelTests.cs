using Bunit;
using FMC.Components.Shared;
using FMC.Shared.DTOs.Admin;
using FMC.Tests.Component.TestInfrastructure;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;

namespace FMC.Tests.Component;

public sealed class UploadHistoryPanelTests
{
    [Fact]
    public async Task RelatedBulkEvents_RenderAsOneExpandedGroup()
    {
        var now = DateTime.UtcNow;
        var logs = new List<AuditLogDto>
        {
            new()
            {
                Id = 1, Action = "BULK_FILE_UPLOADED", EntityName = "Protected.xlsx",
                Details = "{\"UploadCorrelationId\":\"c-1\",\"ValidCount\":2,\"RowCount\":2}",
                CreatedAt = now, PerformedBy = "david"
            },
            new()
            {
                Id = 2, Action = "BULK_ROW_EDITED", EntityName = "Protected.xlsx",
                Details = "{\"UploadCorrelationId\":\"c-1\",\"RowBefore\":\"{\\\"RowNumber\\\":1,\\\"Amount\\\":100}\",\"RowAfter\":\"{\\\"RowNumber\\\":1,\\\"Amount\\\":200}\"}",
                CreatedAt = now.AddMinutes(1), PerformedBy = "david"
            }
        };

        await using var ctx = ComponentTestContext.Create(configure: services =>
        {
            ComponentTestContext.AddViewportMock(services);
            ComponentTestContext.AddPageServiceMocks(services);
        });

        var cut = ctx.Render(builder =>
        {
            builder.OpenComponent<MudPopoverProvider>(0);
            builder.CloseComponent();
            builder.OpenComponent<UploadHistoryPanel>(1);
            builder.AddComponentParameter(1, nameof(UploadHistoryPanel.Logs), logs);
            builder.AddComponentParameter(1, nameof(UploadHistoryPanel.ShowHeader), false);
            builder.CloseComponent();
        });

        Assert.Single(cut.FindAll(".fmc-history-group"));
        Assert.Contains("Protected.xlsx", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("ROW_EDITED", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("Row #1 · Amount", cut.Markup, StringComparison.Ordinal);
    }
}
