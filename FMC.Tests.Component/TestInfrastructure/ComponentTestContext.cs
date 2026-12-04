using System.Net;
using System.Net.Http;
using System.Security.Claims;
using System.Text;
using Bunit;
using FMC.Application.Interfaces;
using FMC.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using Moq;
using Moq.Protected;
using MudBlazor;
using MudBlazor.Services;

namespace FMC.Tests.Component.TestInfrastructure;

/// <summary>
/// Shared setup for rendering the real FMC components under bUnit.
/// </summary>
/// <remarks>
/// RendererInfo note (documented blocker): in .NET 10 <c>RendererInfo.IsInteractive</c> is NOT a
/// static property. <see cref="Microsoft.AspNetCore.Components.RendererInfo"/> is an instance
/// object exposed through the protected <c>ComponentBase.RendererInfo</c> property and supplied by
/// the renderer. There is no static member to toggle with reflection. bUnit supplies the supported
/// control point, <see cref="BunitContext.SetRendererInfo"/>, which is used here for both the
/// interactive and prerender (<c>Static</c>) cases. It must be called after all service
/// registrations because bUnit freezes its service provider on first service resolution.
/// </remarks>
internal static class ComponentTestContext
{
    public static BunitContext Create(bool interactive = true, Action<IServiceCollection>? configure = null)
    {
        var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;

        var services = ctx.Services;
        services.AddMudServices();
        services.AddSingleton<IHttpContextAccessor>(new HttpContextAccessor());
        services.AddSingleton(sp => new ThemeService(
            sp.GetRequiredService<IJSRuntime>(),
            sp.GetRequiredService<IHttpContextAccessor>()));

        configure?.Invoke(services);

        ctx.SetRendererInfo(new RendererInfo(interactive ? "Server" : "Static", interactive));
        return ctx;
    }

    public static Mock<AuthenticationStateProvider> AddAuthenticationMock(IServiceCollection services)
    {
        var auth = new Mock<AuthenticationStateProvider>();
        auth.Setup(x => x.GetAuthenticationStateAsync())
            .ReturnsAsync(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity())));
        services.AddSingleton<AuthenticationStateProvider>(auth.Object);
        return auth;
    }

    public static Mock<IBrowserViewportService> AddViewportMock(
        IServiceCollection services,
        Breakpoint breakpoint = Breakpoint.Lg)
    {
        var viewport = new Mock<IBrowserViewportService>();
        viewport.Setup(x => x.GetCurrentBreakpointAsync()).ReturnsAsync(breakpoint);
        viewport.Setup(x => x.SubscribeAsync(It.IsAny<IBrowserViewportObserver>(), It.IsAny<bool>()))
            .Returns(Task.CompletedTask);
        viewport.Setup(x => x.UnsubscribeAsync(It.IsAny<IBrowserViewportObserver>()))
            .Returns(Task.CompletedTask);
        services.AddSingleton(viewport.Object);
        return viewport;
    }

    public static void AddPageServiceMocks(IServiceCollection services)
    {
        services.AddSingleton(new Mock<IReportService>().Object);
        services.AddSingleton(new Mock<ICurrentUserService>().Object);
    }

    /// <summary>
    /// Moq-backed HttpMessageHandler. Every SendAsync call is recorded in <paramref name="requestUris"/>
    /// so tests can assert the exact API URL and call count without relying on virtual service methods
    /// (the FMC API service methods are concrete, non-virtual).
    /// </summary>
    /// <summary>
    /// Renders a component inside a minimal MudBlazor host that supplies the
    /// MudPopoverProvider required by MudTable/MudSelect and friends.
    /// </summary>
    public static IRenderedComponent<Bunit.Rendering.ContainerFragment> RenderWithMudProviders<TComponent>(
        BunitContext ctx)
        where TComponent : IComponent
    {
        return ctx.Render(builder =>
        {
            builder.OpenComponent<MudPopoverProvider>(0);
            builder.CloseComponent();
            builder.OpenComponent<TComponent>(1);
            builder.CloseComponent();
        });
    }

    public static Mock<HttpMessageHandler> CreateHttpHandler(string json, List<string> requestUris)
    {
        var handler = new Mock<HttpMessageHandler>();
        handler.Protected()
            .Setup<Task<HttpResponseMessage>>(
                "SendAsync",
                ItExpr.IsAny<HttpRequestMessage>(),
                ItExpr.IsAny<CancellationToken>())
            .ReturnsAsync((HttpRequestMessage request, CancellationToken _) =>
            {
                requestUris.Add(request.RequestUri?.ToString() ?? string.Empty);
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(json, Encoding.UTF8, "application/json")
                };
            });
        return handler;
    }

    public static HttpClient CreateHttpClient(Mock<HttpMessageHandler> handler) =>
        new(handler.Object) { BaseAddress = new Uri("http://localhost/") };

    public static void AddOrganizationService(IServiceCollection services, HttpClient client) =>
        services.AddSingleton(new FMC.Services.Api.OrganizationApiService(client));

    public static void AddFinanceService(IServiceCollection services) =>
        services.AddSingleton<FMC.Services.Api.ApiFinanceService>();

    public static void AddAdminService(IServiceCollection services) =>
        services.AddSingleton<FMC.Services.Api.AdminService>();
}
