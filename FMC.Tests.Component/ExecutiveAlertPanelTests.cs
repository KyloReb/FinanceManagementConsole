using Bunit;
using FMC.Components.Dashboard;
using FMC.Tests.Component.TestInfrastructure;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace FMC.Tests.Component;

public sealed class ExecutiveAlertPanelTests
{
    [Fact]
    public async Task Loading_RendersBusySkeleton()
    {
        var requestUris = new List<string>();
        var handler = ComponentTestContext.CreateHttpHandler("[]", requestUris);
        var client = ComponentTestContext.CreateHttpClient(handler);

        await using var ctx = ComponentTestContext.Create(configure: services =>
        {
            services.AddSingleton(client);
            ComponentTestContext.AddOrganizationService(services, client);
            ComponentTestContext.AddAuthenticationMock(services);
        });

        var cut = ctx.Render<ExecutiveAlertPanel>(p => p.Add(c => c.Loading, true));

        Assert.NotNull(cut.Find("[aria-busy='true']"));
        Assert.Contains("Checking workflow", cut.Markup, StringComparison.Ordinal);
        Assert.Equal(3, cut.FindAll(".fmc-alert-skel-row").Count);
    }

    [Fact]
    public async Task NoAlerts_NotifiesOnAlertsChangedWithFalse()
    {
        var requestUris = new List<string>();
        var handler = ComponentTestContext.CreateHttpHandler("[]", requestUris);
        var client = ComponentTestContext.CreateHttpClient(handler);

        await using var ctx = ComponentTestContext.Create(configure: services =>
        {
            services.AddSingleton(client);
            ComponentTestContext.AddOrganizationService(services, client);
            ComponentTestContext.AddAuthenticationMock(services);
        });

        bool? reported = null;
        var cut = ctx.Render<ExecutiveAlertPanel>(p =>
            p.Add(c => c.OnAlertsChanged, EventCallback.Factory.Create<bool>(this, value => reported = value)));

        Assert.False(reported);
        Assert.Empty(cut.FindAll(".fmc-alert-surface"));
        Assert.Contains(requestUris, uri => uri.Contains("api/users/workflow-alerts", StringComparison.Ordinal));
    }
}
