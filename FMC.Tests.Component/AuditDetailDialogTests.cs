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
}
