using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Security.Claims;
using System.Text;
using Bunit;
using FMC.Components.Pages;
using FMC.Services.Api;
using FMC.Tests.Component.TestInfrastructure;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using Moq;
using Moq.Protected;

namespace FMC.Tests.Component;

/// <summary>
/// Timing regression guard for the /pending-requests load path. The old implementation
/// duplicated all API work across prerender + interactive passes, fetched every tab
/// eagerly and awaited the current-user lookup serially. These assertions keep the
/// parallel, lazy, server-filtered shape in place with a Stopwatch budget.
/// </summary>
public sealed class PendingRequestsPerformanceTests
{
    private const string OrgA = "11111111-1111-1111-1111-111111111111";
    private const string OrgB = "22222222-2222-2222-2222-222222222222";
    private const string OrgC = "33333333-3333-3333-3333-333333333333";

    private sealed record Request(string Uri, long StartedAtMs);

    [Fact]
    public async Task InitialLoad_IsParallelLazyAndWithinTimingBudget()
    {
        var requests = new ConcurrentBag<Request>();
        var handler = new Mock<HttpMessageHandler>();
        handler.Protected()
            .Setup<Task<HttpResponseMessage>>("SendAsync", ItExpr.IsAny<HttpRequestMessage>(), ItExpr.IsAny<CancellationToken>())
            .Returns(async (HttpRequestMessage request, CancellationToken _) =>
            {
                var uri = request.RequestUri?.ToString() ?? string.Empty;
                requests.Add(new Request(uri, Stopwatch.GetTimestamp()));
                await Task.Delay(25);
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(JsonFor(uri), Encoding.UTF8, "application/json")
                };
            });

        var client = new HttpClient(handler.Object) { BaseAddress = new Uri("http://localhost/") };
        var identity = new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, "44444444-4444-4444-4444-444444444444"),
            new Claim(ClaimTypes.Name, "System Admin"),
            new Claim(ClaimTypes.Role, "SuperAdmin"),
        }, "TestAuth");
        var authProvider = new Mock<AuthenticationStateProvider>();
        authProvider.Setup(x => x.GetAuthenticationStateAsync())
            .ReturnsAsync(new AuthenticationState(new ClaimsPrincipal(identity)));

        await using var ctx = ComponentTestContext.Create(configure: services =>
        {
            services.AddSingleton(client);
            services.AddSingleton<AuthenticationStateProvider>(authProvider.Object);
            services.AddSingleton<AuthService>();
            ComponentTestContext.AddOrganizationService(services, client);
            ComponentTestContext.AddViewportMock(services);
            ComponentTestContext.AddPageServiceMocks(services);
        });

        var sw = Stopwatch.StartNew();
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
        sw.Stop();

        cut.WaitForAssertion(() =>
            Assert.Equal(3, requests.Count(r => r.Uri.Contains("pending-transactions", StringComparison.Ordinal))),
            TimeSpan.FromSeconds(5));

        var snapshot = requests.ToList();
        var orgRequests = snapshot.Count(r => r.Uri.Contains("api/organizations?", StringComparison.Ordinal)
                                              || r.Uri.EndsWith("api/organizations", StringComparison.Ordinal));
        var pendingRequests = snapshot.Count(r => r.Uri.Contains("pending-transactions", StringComparison.Ordinal));
        var meRequests = snapshot.Count(r => r.Uri.Contains("api/users/me", StringComparison.Ordinal));
        var historyRequests = snapshot.Count(r => r.Uri.Contains("/transactions?", StringComparison.Ordinal));

        Assert.Equal(1, orgRequests);
        Assert.Equal(3, pendingRequests);
        Assert.Equal(1, meRequests);
        Assert.Equal(0, historyRequests); // non-pending tabs are lazy

        // The current-user call starts in parallel with the data work, not after it.
        var meStart = snapshot.First(r => r.Uri.Contains("api/users/me", StringComparison.Ordinal)).StartedAtMs;
        var pendingStart = snapshot.Where(r => r.Uri.Contains("pending-transactions", StringComparison.Ordinal)).Min(r => r.StartedAtMs);
        Assert.True(meStart <= pendingStart, "current-user lookup must be started before pending data is awaited");

        // Structural assertions above guard the parallelism. This generous budget only
        // catches gross regressions; a tight wall-clock limit flakes when the test host is busy.
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(10),
            $"initial load took {sw.ElapsedMilliseconds}ms; expected < 10000ms");

        // Activating a non-pending tab issues status-filtered requests only then.
        cut.FindAll("button.fmc-tab-btn")[2].Click();
        cut.WaitForAssertion(() =>
            Assert.Equal(6, requests.Count(r => r.Uri.Contains("/transactions?", StringComparison.Ordinal))),
            TimeSpan.FromSeconds(3));
    }

    private static string JsonFor(string uri)
    {
        if (uri.Contains("pending-transactions", StringComparison.Ordinal))
        {
            return "[{\"id\":\"99999999-9999-9999-9999-999999999999\",\"date\":\"" + DateTime.UtcNow.ToString("O") + "\","
                 + "\"amount\":100,\"label\":\"Pending item\",\"accountId\":\"55555555-5555-5555-5555-555555555555\","
                 + "\"category\":\"Org Adjustment Pending\",\"subscriber\":\"Test\",\"status\":\"Pending\"}]";
        }
        if (uri.EndsWith("api/organizations", StringComparison.Ordinal) || uri.Contains("api/organizations?", StringComparison.Ordinal))
        {
            return "[{\"id\":\"" + OrgA + "\",\"name\":\"Org A\",\"isActive\":true},"
                 + "{\"id\":\"" + OrgB + "\",\"name\":\"Org B\",\"isActive\":true},"
                 + "{\"id\":\"" + OrgC + "\",\"name\":\"Org C\",\"isActive\":true}]";
        }
        if (uri.Contains("api/users/me", StringComparison.Ordinal))
        {
            return "{\"id\":\"44444444-4444-4444-4444-444444444444\",\"userName\":\"admin\",\"displayName\":\"System Admin\"}";
        }
        return "[]";
    }
}
