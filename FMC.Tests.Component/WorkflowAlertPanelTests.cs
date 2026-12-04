using Bunit;
using FMC.Components.Dashboard;
using FMC.Tests.Component.TestInfrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace FMC.Tests.Component;

public sealed class WorkflowAlertPanelTests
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
        });

        var cut = ctx.Render<WorkflowAlertPanel>(p => p.Add(c => c.Loading, true));

        Assert.NotNull(cut.Find("[aria-busy='true']"));
        Assert.Contains("Checking required actions", cut.Markup, StringComparison.Ordinal);
        Assert.Equal(3, cut.FindAll(".fmc-wf-alert-skel-row").Count);
    }

    [Fact]
    public async Task NoAlerts_RendersNoAlertSurface()
    {
        // WorkflowAlertPanel exposes only Loading and IsCeo parameters; unlike
        // ExecutiveAlertPanel it has no OnAlertsChanged callback, so the "notify false"
        // behavior cannot be asserted on this component. The observable equivalent of
        // "no alerts" is that no alert surface or alert rows are rendered.
        var requestUris = new List<string>();
        var handler = ComponentTestContext.CreateHttpHandler("[]", requestUris);
        var client = ComponentTestContext.CreateHttpClient(handler);

        await using var ctx = ComponentTestContext.Create(configure: services =>
        {
            services.AddSingleton(client);
            ComponentTestContext.AddOrganizationService(services, client);
        });

        var cut = ctx.Render<WorkflowAlertPanel>();

        Assert.Empty(cut.FindAll(".fmc-alert-surface"));
        Assert.Empty(cut.FindAll(".fmc-alert-row-hub"));
        Assert.Contains(requestUris, uri => uri.Contains("api/users/workflow-alerts", StringComparison.Ordinal));
    }
}
