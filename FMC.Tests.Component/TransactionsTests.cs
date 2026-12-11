using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using Bunit;
using FMC.Components.Pages;
using FMC.Tests.Component.TestInfrastructure;
using FMC.Shared.DTOs;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Moq.Protected;

namespace FMC.Tests.Component;

public sealed class TransactionsTests
{
    [Fact]
    public async Task OnInitialized_RequestsFiftyRecentTransactionsExactlyOnce()
    {
        var requestUris = new List<string>();
        var handler = ComponentTestContext.CreateHttpHandler("[]", requestUris);
        var client = ComponentTestContext.CreateHttpClient(handler);

        await using var ctx = ComponentTestContext.Create(configure: services =>
        {
            services.AddSingleton(client);
            ComponentTestContext.AddOrganizationService(services, client);
            ComponentTestContext.AddFinanceService(services);
            ComponentTestContext.AddAdminService(services);
            ComponentTestContext.AddViewportMock(services);
            ComponentTestContext.AddPageServiceMocks(services);
        });

        ComponentTestContext.RenderWithMudProviders<Transactions>(ctx);

        var recentCalls = requestUris
            .Where(uri => uri.Contains("api/transactions/recent?count=50", StringComparison.Ordinal))
            .ToList();
        Assert.Single(recentCalls);
        Assert.DoesNotContain(requestUris, uri => uri.Contains("count=200", StringComparison.Ordinal));

        handler.Protected().Verify(
            "SendAsync",
            Times.Once(),
            ItExpr.Is<HttpRequestMessage>(request =>
                request.RequestUri != null &&
                request.RequestUri.ToString().Contains("api/transactions/recent?count=50", StringComparison.Ordinal)),
            ItExpr.IsAny<CancellationToken>());
    }

    [Fact]
    public async Task SearchInput_FiltersTheDesktopTable()
    {
        var transactions = new[]
        {
            new { id = Guid.NewGuid(), date = new DateTime(2026, 1, 1), amount = 100m, label = "Alpha credit", category = "Credit", subscriber = "Alice", status = "Approved" },
            new { id = Guid.NewGuid(), date = new DateTime(2026, 1, 2), amount = 200m, label = "Beta debit", category = "Debit", subscriber = "Bob", status = "Pending" }
        };
        var handler = new Mock<HttpMessageHandler>(MockBehavior.Loose);
        handler.Protected()
            .Setup<Task<HttpResponseMessage>>("SendAsync", ItExpr.IsAny<HttpRequestMessage>(), ItExpr.IsAny<CancellationToken>())
            .ReturnsAsync((HttpRequestMessage request, CancellationToken _) =>
            {
                var uri = request.RequestUri?.ToString() ?? "";
                var payload = uri.Contains("search=Alice", StringComparison.OrdinalIgnoreCase)
                    ? JsonSerializer.Serialize(new PagedTransactionResultDto
                    {
                        Items = new List<TransactionDto>
                        {
                            new() { Label = "Alpha credit", Category = "Credit", Subscriber = "Alice", Status = "Approved" }
                        },
                        TotalCount = 1, Page = 1, PageSize = 50
                    })
                    : JsonSerializer.Serialize(transactions);
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(payload, Encoding.UTF8, "application/json")
                };
            });
        var client = ComponentTestContext.CreateHttpClient(handler);

        await using var ctx = ComponentTestContext.Create(configure: services =>
        {
            services.AddSingleton(client);
            ComponentTestContext.AddOrganizationService(services, client);
            ComponentTestContext.AddFinanceService(services);
            ComponentTestContext.AddAdminService(services);
            ComponentTestContext.AddViewportMock(services);
            ComponentTestContext.AddPageServiceMocks(services);
        });

        var cut = ComponentTestContext.RenderWithMudProviders<Transactions>(ctx);
        Assert.Equal(2, cut.FindAll("tbody tr").Count);

        await cut.Find("input.fmc-search-pill-input")
            .TriggerEventAsync("oninput", new ChangeEventArgs { Value = "Alice" });

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("tbody tr")), TimeSpan.FromSeconds(5));
        var rows = cut.FindAll("tbody tr");
        Assert.Single(rows);
        Assert.Contains("Alice", rows[0].TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("Bob", cut.Find("table").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DateFilter_RequestsPagedEndpointWithDateRange()
    {
        var requestUris = new List<string>();
        var handler = new Mock<HttpMessageHandler>(MockBehavior.Loose);
        handler.Protected()
            .Setup<Task<HttpResponseMessage>>("SendAsync", ItExpr.IsAny<HttpRequestMessage>(), ItExpr.IsAny<CancellationToken>())
            .ReturnsAsync((HttpRequestMessage request, CancellationToken _) =>
            {
                requestUris.Add(request.RequestUri?.ToString() ?? "");
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        JsonSerializer.Serialize(new PagedTransactionResultDto()), Encoding.UTF8, "application/json")
                };
            });
        var client = ComponentTestContext.CreateHttpClient(handler);

        await using var ctx = ComponentTestContext.Create(configure: services =>
        {
            services.AddSingleton(client);
            ComponentTestContext.AddOrganizationService(services, client);
            ComponentTestContext.AddFinanceService(services);
            ComponentTestContext.AddAdminService(services);
            ComponentTestContext.AddViewportMock(services);
            ComponentTestContext.AddPageServiceMocks(services);
        });

        var cut = ComponentTestContext.RenderWithMudProviders<Transactions>(ctx);
        var oneYear = cut.FindAll("button.fmc-date-btn").First(b => b.TextContent.Trim() == "1Y");
        await oneYear.ClickAsync(new Microsoft.AspNetCore.Components.Web.MouseEventArgs());

        cut.WaitForAssertion(
            () => Assert.Contains(requestUris, uri => uri.Contains("recent-paged", StringComparison.Ordinal)
                                                   && uri.Contains("fromDate=", StringComparison.Ordinal)),
            TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task EndOfActivity_AppearsOnlyOnceInThePagerHint()
    {
        var transactions = new[]
        {
            new { id = Guid.NewGuid(), date = new DateTime(2026, 1, 1), amount = 100m, label = "Alpha credit", category = "Credit", subscriber = "Alice", status = "Approved" },
            new { id = Guid.NewGuid(), date = new DateTime(2026, 1, 2), amount = 200m, label = "Beta debit", category = "Debit", subscriber = "Bob", status = "Pending" }
        };
        var handler = ComponentTestContext.CreateHttpHandler(JsonSerializer.Serialize(transactions), new List<string>());
        var client = ComponentTestContext.CreateHttpClient(handler);

        await using var ctx = ComponentTestContext.Create(configure: services =>
        {
            services.AddSingleton(client);
            ComponentTestContext.AddOrganizationService(services, client);
            ComponentTestContext.AddFinanceService(services);
            ComponentTestContext.AddAdminService(services);
            ComponentTestContext.AddViewportMock(services);
            ComponentTestContext.AddPageServiceMocks(services);
        });

        var cut = ComponentTestContext.RenderWithMudProviders<Transactions>(ctx);

        Assert.Single(cut.FindAll(".fmc-page-hint"));
        Assert.Empty(cut.FindAll(".fmc-end-indicator"));
        Assert.DoesNotContain("END OF ACTIVITY", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("End of activity — all 2 records shown", cut.Markup, StringComparison.Ordinal);
    }
}
