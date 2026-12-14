using System.Net;
using System.Text;
using System.Text.Json;
using Bunit;
using FMC.Components.Pages.Admin;
using FMC.Shared.DTOs;
using FMC.Tests.Component.TestInfrastructure;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Moq.Protected;
using MudBlazor;

namespace FMC.Tests.Component;

public sealed class BatchDetailsTests
{
    [Fact]
    public async Task OnInitialized_RequestsBatchEndpointAndRendersSummaryAndPagedRows()
    {
        var batchId = Guid.NewGuid();
        var requestUris = new List<string>();
        var response = Page(1);
        var handler = new Mock<HttpMessageHandler>(MockBehavior.Loose);
        handler.Protected()
            .Setup<Task<HttpResponseMessage>>("SendAsync", ItExpr.IsAny<HttpRequestMessage>(), ItExpr.IsAny<CancellationToken>())
            .ReturnsAsync((HttpRequestMessage request, CancellationToken _) =>
            {
                var uri = request.RequestUri?.ToString() ?? "";
                requestUris.Add(uri);
                var payload = JsonSerializer.Serialize(uri.Contains("page=2", StringComparison.Ordinal) ? Page(2) : response);
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(payload, Encoding.UTF8, "application/json")
                };
            });
        var client = ComponentTestContext.CreateHttpClient(handler);

        await using var ctx = ComponentTestContext.Create(configure: services =>
        {
            services.AddSingleton(client);
            ComponentTestContext.AddFinanceService(services);
            ComponentTestContext.AddPageServiceMocks(services);
            ComponentTestContext.AddViewportMock(services);
        });

        var cut = ctx.Render(builder =>
        {
            builder.OpenComponent<MudPopoverProvider>(0);
            builder.CloseComponent();
            builder.OpenComponent<BatchDetails>(1);
            builder.AddAttribute(1, nameof(BatchDetails.BatchId), batchId);
            builder.CloseComponent();
        });
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("tbody tr").Count), TimeSpan.FromSeconds(5));

        Assert.Contains(requestUris, uri => uri.Contains(
            $"api/transactions/batch/{batchId:D}?page=1&pageSize=50", StringComparison.Ordinal));
        var markup = cut.Markup;
        Assert.Contains("Batch Details", markup, StringComparison.Ordinal);
        Assert.Contains("TRANSACTIONS", markup, StringComparison.Ordinal);
        Assert.Contains("TOTAL MAGNITUDE", markup, StringComparison.Ordinal);
        Assert.Contains("STATUSES", markup, StringComparison.Ordinal);
        Assert.Contains("Row One", markup, StringComparison.Ordinal);
        Assert.Contains("Row Two", markup, StringComparison.Ordinal);

        var nextButtons = cut.FindAll("button[aria-label='Next page']");
        Assert.NotEmpty(nextButtons);
        await nextButtons[0].ClickAsync(new Microsoft.AspNetCore.Components.Web.MouseEventArgs());
        cut.WaitForAssertion(
            () => Assert.Contains(requestUris, uri => uri.Contains("page=2", StringComparison.Ordinal)),
            TimeSpan.FromSeconds(5));
    }

    private static BatchDetailsResultDto Page(int page) => new()
    {
        BatchId = Guid.Empty,
        Count = 120,
        TotalAmount = 300m,
        Statuses = new List<string> { "Approved", "Pending" },
        Items = new List<TransactionDto>
        {
            new()
            {
                Id = Guid.NewGuid(),
                BatchId = Guid.Empty,
                Subscriber = page == 2 ? "Page Two" : "Row One",
                AccountNumber = "6364112345678901",
                Amount = 100m,
                Status = "Approved",
                Label = "Bulk Credit Allotment"
            },
            new()
            {
                Id = Guid.NewGuid(),
                BatchId = Guid.Empty,
                Subscriber = page == 2 ? "Page Two B" : "Row Two",
                AccountNumber = "6364198765432109",
                Amount = -50m,
                Status = "Pending",
                Label = "Bulk Debit Allotment"
            }
        },
        TotalCount = 120,
        Page = page,
        PageSize = 50
    };
}
