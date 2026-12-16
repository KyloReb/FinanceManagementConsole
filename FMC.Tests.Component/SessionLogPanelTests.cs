using System.Net;
using System.Text;
using System.Text.Json;
using Bunit;
using FMC.Components.Pages.Admin;
using FMC.Components.Shared;
using FMC.Shared.DTOs.Admin;
using FMC.Tests.Component.TestInfrastructure;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Moq.Protected;
using MudBlazor;

namespace FMC.Tests.Component;

public sealed class SessionLogPanelTests
{
    [Fact]
    public async Task Panel_HasNoAmountColumnAndOpensDialogOnRowClick()
    {
        var requestUris = new List<string>();
        var handler = JsonHandler(requestUris, JsonSerializer.Serialize(Result()));
        var client = ComponentTestContext.CreateHttpClient(handler);

        await using var ctx = ComponentTestContext.Create(configure: services =>
        {
            services.AddSingleton(client);
            ComponentTestContext.AddOrganizationService(services, client);
            ComponentTestContext.AddViewportMock(services);
            ComponentTestContext.AddPageServiceMocks(services);
        });

        var cut = ctx.Render(builder =>
        {
            builder.OpenComponent<MudPopoverProvider>(0);
            builder.CloseComponent();
            builder.OpenComponent<MudDialogProvider>(1);
            builder.CloseComponent();
            builder.OpenComponent<SessionLogPanel>(2);
            builder.AddAttribute(2, nameof(SessionLogPanel.UserId), "user-1");
            builder.CloseComponent();
        });
        cut.WaitForAssertion(() => Assert.Contains("USER / SESSION", cut.Markup, StringComparison.Ordinal));
        Assert.Equal(5, cut.FindAll(".mud-table-sort-label").Count);

        Assert.Contains(requestUris, uri => uri.Contains("api/audit/sessions", StringComparison.Ordinal)
                                           && uri.Contains("userId=user-1", StringComparison.Ordinal));
        Assert.DoesNotContain("NET AMOUNT", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("View session details for user-1", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("12/15/2026", cut.Markup, StringComparison.Ordinal);

        var row = cut.Find("tbody tr");
        await row.ClickAsync(new Microsoft.AspNetCore.Components.Web.MouseEventArgs());
        cut.WaitForAssertion(() => Assert.Contains("Session Details", cut.Markup, StringComparison.Ordinal));
        Assert.Contains("FINANCIAL ACTIVITY", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("fmc-session-dialog__org", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("Northwind Trading", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("fmc-session-dialog__userid", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AuditExplorer_SessionsToggleUsesTheExistingSearchPillForUserId()
    {
        var requestUris = new List<string>();
        var handler = JsonHandler(requestUris, JsonSerializer.Serialize(Result()));
        var client = ComponentTestContext.CreateHttpClient(handler);

        await using var ctx = ComponentTestContext.Create(configure: services =>
        {
            services.AddSingleton(client);
            ComponentTestContext.AddOrganizationService(services, client);
            ComponentTestContext.AddAdminService(services);
            ComponentTestContext.AddViewportMock(services);
            ComponentTestContext.AddPageServiceMocks(services);
        });

        var cut = ComponentTestContext.RenderWithMudProviders<AuditExplorer>(ctx);
        var toggle = cut.FindAll("button.fmc-date-btn").First(b => b.TextContent.Trim() == "SESSIONS");
        await toggle.ClickAsync(new Microsoft.AspNetCore.Components.Web.MouseEventArgs());
        cut.WaitForAssertion(() => Assert.Contains("USER / SESSION", cut.Markup, StringComparison.Ordinal));

        var search = cut.Find("input.fmc-search-pill-input");
        await search.TriggerEventAsync("oninput", new ChangeEventArgs { Value = "user-9" });
        cut.WaitForAssertion(
            () => Assert.Contains(requestUris, uri => uri.Contains("api/audit/sessions", StringComparison.Ordinal)
                                                     && uri.Contains("userId=user-9", StringComparison.Ordinal)),
            TimeSpan.FromSeconds(5));
        Assert.DoesNotContain("Filter by Action",
            cut.Find("input.fmc-search-pill-input").GetAttribute("placeholder") ?? "", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Dialog_ShowsFinancialSectionOnlyWhenAmountsExist()
    {
        var withMoney = Result().Items[0];
        var noMoney = new SessionLogDto
        {
            UserId = "user-2",
            UserName = "user-2",
            LoginAt = new DateTime(2026, 12, 16, 8, 0, 0, DateTimeKind.Utc),
            Status = "Active"
        };

        foreach (var (session, expectFinancial) in new[] { (withMoney, true), (noMoney, false) })
        {
            await using var ctx = ComponentTestContext.Create(configure: services =>
            {
                ComponentTestContext.AddViewportMock(services);
                ComponentTestContext.AddPageServiceMocks(services);
            });
            var provider = ctx.Render(builder =>
            {
                builder.OpenComponent<MudPopoverProvider>(0);
                builder.CloseComponent();
                builder.OpenComponent<MudDialogProvider>(1);
                builder.CloseComponent();
            });
            await ctx.Services.GetRequiredService<IDialogService>().ShowAsync<SessionDetailDialog>(
                "Session details", new DialogParameters<SessionDetailDialog> { { x => x.Session, session } });

            if (expectFinancial)
            {
                Assert.Contains("FINANCIAL ACTIVITY", provider.Markup, StringComparison.Ordinal);
                Assert.Contains("AUDITED CHANGES (0)", provider.Markup, StringComparison.Ordinal);
                Assert.Contains("+₱100.00", provider.Markup, StringComparison.Ordinal);
                Assert.Contains("-₱50.00", provider.Markup, StringComparison.Ordinal);
                Assert.Contains("fmc-session-dialog__org", provider.Markup, StringComparison.Ordinal);
                Assert.Contains("Northwind Trading", provider.Markup, StringComparison.Ordinal);
            }
            else
            {
                Assert.DoesNotContain("FINANCIAL ACTIVITY", provider.Markup, StringComparison.Ordinal);
                Assert.DoesNotContain("₱", provider.Markup, StringComparison.Ordinal);
                Assert.DoesNotContain("fmc-session-dialog__org", provider.Markup, StringComparison.Ordinal);
                Assert.DoesNotContain("Northwind Trading", provider.Markup, StringComparison.Ordinal);
            }
        }
    }

    private static SessionLogResultDto Result() => new()
    {
        Items = new List<SessionLogDto>
        {
            new()
            {
                SessionId = Guid.NewGuid(),
                UserId = "user-1",
                UserName = "user-1",
                Organization = "Northwind Trading",
                OrganizationId = Guid.NewGuid().ToString(),
                LoginAt = new DateTime(2026, 12, 15, 8, 0, 0, DateTimeKind.Utc),
                LogoutAt = new DateTime(2026, 12, 15, 10, 0, 0, DateTimeKind.Utc),
                Status = "Completed",
                DurationMinutes = 120,
                Changes = new List<AuditLogDto>
                {
                    new() { Action = "CREDIT", Amount = 100m, Label = "Batch payout", CreatedAt = new DateTime(2026, 12, 15, 9, 0, 0, DateTimeKind.Utc) },
                    new() { Action = "DEBIT_REQUESTED", Amount = 50m, Label = "Funding request", CreatedAt = new DateTime(2026, 12, 15, 9, 30, 0, DateTimeKind.Utc) }
                }
            }
        },
        TotalCount = 1,
        Page = 1,
        PageSize = 25
    };

    private static Mock<HttpMessageHandler> JsonHandler(List<string> requestUris, string sessionsJson)
    {
        var handler = new Mock<HttpMessageHandler>(MockBehavior.Loose);
        handler.Protected()
            .Setup<Task<HttpResponseMessage>>("SendAsync", ItExpr.IsAny<HttpRequestMessage>(), ItExpr.IsAny<CancellationToken>())
            .ReturnsAsync((HttpRequestMessage request, CancellationToken _) =>
            {
                var uri = request.RequestUri?.ToString() ?? "";
                requestUris.Add(uri);
                var payload = uri.Contains("api/audit/sessions", StringComparison.Ordinal)
                    ? sessionsJson
                    : JsonSerializer.Serialize(new AuditLogSearchResultDto());
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(payload, Encoding.UTF8, "application/json")
                };
            });
        return handler;
    }
}
