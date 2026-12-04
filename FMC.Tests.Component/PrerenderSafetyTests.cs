using System.Net.Http;
using System.Text.Json;
using Bunit;
using FMC.Components.Dashboard;
using FMC.Components.Pages;
using FMC.Components.Pages.Admin;
using FMC.Shared.DTOs.Admin;
using FMC.Tests.Component.TestInfrastructure;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Moq.Protected;

namespace FMC.Tests.Component;

/// <summary>
/// Components guard their data loading with <c>RendererInfo.IsInteractive</c>. In .NET 10 that
/// property is an instance member of the renderer-supplied RendererInfo object, so the safe
/// way to simulate prerendering is <see cref="BunitContext.SetRendererInfo"/> with a
/// non-interactive ("Static") renderer; no static reflection toggle exists or is required.
/// </summary>
[Collection(PrerenderSafetyCollection.Name)]
public sealed class PrerenderSafetyTests
{
    [Fact]
    public async Task ExecutiveAlertPanel_DoesNotCallServices_WhenPrerendering()
    {
        Mock<AuthenticationStateProvider>? auth = null;
        await using var ctx = CreatePrerenderContext(services =>
        {
            auth = ComponentTestContext.AddAuthenticationMock(services);
        }, out var handler, out var requestUris);

        ctx.Render<ExecutiveAlertPanel>();

        Assert.Empty(requestUris);
        auth!.Verify(x => x.GetAuthenticationStateAsync(), Times.Never);
        handler.Protected().Verify("SendAsync", Times.Never(),
            ItExpr.IsAny<HttpRequestMessage>(), ItExpr.IsAny<CancellationToken>());
    }

    [Fact]
    public async Task WorkflowAlertPanel_DoesNotCallServices_WhenPrerendering()
    {
        await using var ctx = CreatePrerenderContext(out var handler, out var requestUris);

        ctx.Render<WorkflowAlertPanel>();

        Assert.Empty(requestUris);
        handler.Protected().Verify("SendAsync", Times.Never(),
            ItExpr.IsAny<HttpRequestMessage>(), ItExpr.IsAny<CancellationToken>());
    }

    [Fact]
    public async Task Transactions_DoesNotCallServices_WhenPrerendering()
    {
        await using var ctx = CreatePrerenderContext(services =>
        {
            ComponentTestContext.AddFinanceService(services);
            ComponentTestContext.AddAdminService(services);
            ComponentTestContext.AddViewportMock(services);
            ComponentTestContext.AddPageServiceMocks(services);
        }, out var handler, out var requestUris);

        ComponentTestContext.RenderWithMudProviders<Transactions>(ctx);

        Assert.Empty(requestUris);
        handler.Protected().Verify("SendAsync", Times.Never(),
            ItExpr.IsAny<HttpRequestMessage>(), ItExpr.IsAny<CancellationToken>());
    }

    [Fact]
    public async Task AuditExplorer_DoesNotCallServices_WhenPrerendering()
    {
        await using var ctx = CreatePrerenderContext(services =>
        {
            ComponentTestContext.AddViewportMock(services);
            ComponentTestContext.AddPageServiceMocks(services);
        }, out var handler, out var requestUris,
            JsonSerializer.Serialize(new AuditLogSearchResultDto()));

        ctx.Render<AuditExplorer>();

        Assert.Empty(requestUris);
        handler.Protected().Verify("SendAsync", Times.Never(),
            ItExpr.IsAny<HttpRequestMessage>(), ItExpr.IsAny<CancellationToken>());
    }

    private static BunitContext CreatePrerenderContext(
        out Mock<HttpMessageHandler> handler,
        out List<string> requestUris,
        string json = "[]") =>
        CreatePrerenderContext(_ => { }, out handler, out requestUris, json);

    private static BunitContext CreatePrerenderContext(
        Action<IServiceCollection> configure,
        out Mock<HttpMessageHandler> handler,
        out List<string> requestUris,
        string json = "[]")
    {
        requestUris = new List<string>();
        handler = ComponentTestContext.CreateHttpHandler(json, requestUris);
        var client = ComponentTestContext.CreateHttpClient(handler);

        return ComponentTestContext.Create(interactive: false, services =>
        {
            services.AddSingleton(client);
            ComponentTestContext.AddOrganizationService(services, client);
            configure(services);
        });
    }
}
