using System.Net.Http;
using System.Text.Json;
using Bunit;
using FMC.Components.Pages;
using FMC.Tests.Component.TestInfrastructure;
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
        Assert.Equal(2, cut.FindAll("tbody tr").Count);

        await cut.Find("input.fmc-search-pill-input")
            .TriggerEventAsync("oninput", new ChangeEventArgs { Value = "Alice" });

        var rows = cut.FindAll("tbody tr");
        Assert.Single(rows);
        Assert.Contains("Alice", rows[0].TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("Bob", cut.Find("table").TextContent, StringComparison.Ordinal);
    }
}
