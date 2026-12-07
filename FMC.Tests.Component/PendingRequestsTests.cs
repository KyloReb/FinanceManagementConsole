using System.Net;
using System.Security.Claims;
using System.Text;
using Bunit;
using FMC.Components.Pages;
using FMC.Services.Api;
using FMC.Tests.Component.TestInfrastructure;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using Moq;
using Moq.Protected;

namespace FMC.Tests.Component;

public sealed class PendingRequestsTests
{
    private const string OrgId = "11111111-1111-1111-1111-111111111111";

    [Fact]
    public async Task OrgAdjustmentPendingOlderThanSevenDays_IsVisibleWithDefaultFilters()
    {
        var orgsJson = "[{\"id\":\"" + OrgId + "\",\"name\":\"Test Tenant\",\"isActive\":true}]";
        var oldUtcDate = DateTime.UtcNow.AddDays(-30).ToString("O");
        var pendingJson = "[{\"id\":\"22222222-2222-2222-2222-222222222222\",\"date\":\"" + oldUtcDate + "\","
            + "\"amount\":125.50,\"label\":\"Old org adjustment\",\"accountId\":\"33333333-3333-3333-3333-333333333333\","
            + "\"category\":\"Org Adjustment Pending\",\"subscriber\":\"Treasury Operations\",\"status\":\"Pending\","
            + "\"makerName\":\"System Admin\",\"makerId\":\"44444444-4444-4444-4444-444444444444\"}]";

        var requestUris = new List<string>();
        var handler = new Mock<HttpMessageHandler>();
        handler.Protected()
            .Setup<Task<HttpResponseMessage>>(
                "SendAsync",
                ItExpr.IsAny<HttpRequestMessage>(),
                ItExpr.IsAny<CancellationToken>())
            .ReturnsAsync((HttpRequestMessage request, CancellationToken _) =>
            {
                var uri = request.RequestUri?.ToString() ?? string.Empty;
                requestUris.Add(uri);
                var json = uri.Contains("api/organizations", StringComparison.Ordinal)
                    ? orgsJson
                    : uri.Contains("pending-transactions", StringComparison.Ordinal)
                        ? pendingJson
                        : "[]";
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(json, Encoding.UTF8, "application/json")
                };
            });

        var client = new HttpClient(handler.Object) { BaseAddress = new Uri("http://localhost/") };
        var identity = new ClaimsIdentity(
            new[]
            {
                new Claim(ClaimTypes.NameIdentifier, "44444444-4444-4444-4444-444444444444"),
                new Claim(ClaimTypes.Name, "Super Admin"),
                new Claim(ClaimTypes.Role, "SuperAdminApprover"),
            },
            "TestAuth");
        var authState = new AuthenticationState(new ClaimsPrincipal(identity));
        var authProvider = new Mock<AuthenticationStateProvider>();
        authProvider.Setup(x => x.GetAuthenticationStateAsync()).ReturnsAsync(authState);

        await using var ctx = ComponentTestContext.Create(configure: services =>
        {
            services.AddSingleton(client);
            services.AddSingleton<AuthenticationStateProvider>(authProvider.Object);
            services.AddSingleton<AuthService>();
            ComponentTestContext.AddOrganizationService(services, client);
            ComponentTestContext.AddViewportMock(services);
            ComponentTestContext.AddPageServiceMocks(services);
        });

        var cut = ctx.Render(builder =>
        {
            builder.OpenComponent<MudPopoverProvider>(0);
            builder.CloseComponent();
            builder.OpenComponent<CascadingAuthenticationState>(1);
            builder.AddAttribute(2, "ChildContent", (RenderFragment)(child =>
            {
                child.OpenComponent<PendingRequests>(0);
                child.CloseComponent();
            }));
            builder.CloseComponent();
        });

        Assert.Contains(requestUris, uri => uri.Contains("pending-transactions", StringComparison.Ordinal));

        var tabs = cut.FindAll("button.fmc-tab-btn");
        Assert.Equal(4, tabs.Count);
        tabs[1].Click(); // ACTION REQUIRED

        cut.WaitForAssertion(() =>
            Assert.Contains("Old org adjustment", cut.Markup, StringComparison.Ordinal),
            TimeSpan.FromSeconds(3));
    }
}
