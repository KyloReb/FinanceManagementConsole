using System.Net.Http;
using Bunit;
using FMC.Components.Pages;
using FMC.Tests.Component.TestInfrastructure;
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
}
