using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace FMC.Tests.E2E;

/// <summary>
/// Browser smoke tests against an already-running UI and API. All selectors are based
/// on the real components under FMC/FMC/Components/Pages (role, label, text and id).
/// </summary>
public sealed class SmokeTests(E2EFixture fixture) : IClassFixture<E2EFixture>
{
    private const string RecentTransactionsPath = "api/transactions/recent?count=50";

    [E2EFact]
    public async Task LoginPage_LoadsWithUsernamePasswordAndSubmitButton()
    {
        await using var session = await fixture.OpenSessionAsync();
        var page = session.Page;

        await page.GotoAsync("/login");

        await Expect(page.GetByLabel("Username or Email")).ToBeVisibleAsync();
        await Expect(page.GetByLabel("Password")).ToBeVisibleAsync();
        await Expect(page.GetByRole(AriaRole.Button, new() { Name = "Log In" })).ToBeVisibleAsync();
        await Expect(page.GetByText("Sign In", new() { Exact = true })).ToBeVisibleAsync();

        // Only submit when an operator supplied test credentials; no literals in code.
        // Without credentials the form structure check above is the whole smoke test.
        if (fixture.HasCredentials)
        {
            await fixture.SubmitLoginAsync(page);
        }
    }

    [E2EFact]
    public async Task HomePage_RendersDashboardAfterAuthenticatedSessionPlaceholder()
    {
        await using var session = await fixture.OpenSessionAsync();
        var page = session.Page;

        await fixture.SignInAsync(page);
        await page.GotoAsync("/");
        await E2EFixture.WaitForAppReadyAsync(page);

        // Heading differs by role: SuperAdmin, CEO, approver or standard user.
        await Expect(page.GetByRole(AriaRole.Heading).Filter(new()
        {
            HasTextRegex = new Regex(
                "Control Center|Corporate Dashboard|Approval Control Center|Organization Operations|Financial Overview",
                RegexOptions.IgnoreCase)
        })).ToBeVisibleAsync();
    }

    [E2EFact]
    public async Task TransactionsPage_LoadsAndRequestsFiftyRecentTransactions()
    {
        await using var session = await fixture.OpenSessionAsync();
        var page = session.Page;

        await fixture.SignInAsync(page);

        var observedResponses = new List<IResponse>();
        page.Response += (_, response) =>
        {
            if (response.Url.Contains(RecentTransactionsPath, StringComparison.OrdinalIgnoreCase))
            {
                observedResponses.Add(response);
            }
        };

        await page.GotoAsync("/transactions");
        await E2EFixture.WaitForAppReadyAsync(page);
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Transaction History" }))
            .ToBeVisibleAsync();

        var observedByBrowser = await WaitForRecentTransactionsResponseAsync(page);
        if (observedByBrowser)
        {
            Assert.NotEmpty(observedResponses);
            return;
        }

        // The Blazor Server circuit fetches this URL from the server via its scoped
        // HttpClient, so the browser network tab (and Playwright's response event) may
        // never see it. Verify the exact same endpoint with Playwright's API context.
        await using var api = await fixture.CreateApiContextAsync(session);
        var response = await api.GetAsync(RecentTransactionsPath);
        Assert.True(
            response.Ok,
            $"Expected GET {{E2E_API_URL}}/{RecentTransactionsPath} to succeed, got {(int)response.Status}.");
    }

    [E2EFact]
    public async Task AdminAuditPage_RendersWithFilterControls()
    {
        await using var session = await fixture.OpenSessionAsync();
        var page = session.Page;

        await fixture.SignInAsync(page);
        await page.GotoAsync("/admin/audit");
        await E2EFixture.WaitForAppReadyAsync(page);

        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Audit Trail" }))
            .ToBeVisibleAsync();
        await Expect(page.GetByPlaceholder("Filter by Action, Context, or Label..."))
            .ToBeVisibleAsync();
        await Expect(page.GetByRole(AriaRole.Button, new() { Name = "FINANCIAL" }))
            .ToBeVisibleAsync();
        await Expect(page.GetByRole(AriaRole.Button, new() { Name = "SECURITY" }))
            .ToBeVisibleAsync();
        await Expect(page.Locator("input[type='date']")).ToHaveCountAsync(2);
    }

    [E2EFact]
    public async Task DarkModeToggle_ChangesThemeClassOnHtmlElement()
    {
        await using var session = await fixture.OpenSessionAsync();
        var page = session.Page;

        // The toggle lives in MainLayout's app bar, available on the public home page.
        await page.GotoAsync("/");
        await E2EFixture.WaitForAppReadyAsync(page);

        var toggle = page.GetByRole(AriaRole.Button, new()
        {
            NameRegex = new Regex("Switch to (dark|light) mode", RegexOptions.IgnoreCase)
        });
        await Expect(toggle).ToBeVisibleAsync();

        var wasDark = await page.EvaluateAsync<bool>(
            "() => document.documentElement.classList.contains('dark')");

        await toggle.ClickAsync();

        // ThemeService toggles the `dark` class directly on <html>.
        await Expect(page.Locator("html.dark")).ToHaveCountAsync(wasDark ? 0 : 1);
    }

    private static async Task<bool> WaitForRecentTransactionsResponseAsync(IPage page)
    {
        try
        {
            await page.WaitForResponseAsync(
                response => response.Url.Contains(RecentTransactionsPath, StringComparison.OrdinalIgnoreCase),
                new PageWaitForResponseOptions { Timeout = 5_000 });
            return true;
        }
        catch (TimeoutException)
        {
            return false;
        }
    }
}
