using Microsoft.Playwright;

namespace FMC.Tests.E2E;

/// <summary>
/// Configuration + browser session factory for the end-to-end smoke tests.
/// <para>
/// This fixture only reads environment variables; it deliberately does NOT start the
/// Blazor host or the API. An operator (or CI job) must have both applications running
/// before <c>RUN_E2E_TESTS=1</c> is set. This keeps a plain <c>dotnet test</c> free of
/// browser and host dependencies.
/// </para>
/// </summary>
public sealed class E2EFixture
{
    public const string DefaultUiUrl = "http://localhost:7027";
    public const string DefaultApiUrl = "http://localhost:7026";

    public E2EFixture()
    {
        UiUrl = ReadUrl("E2E_UI_URL", DefaultUiUrl);
        ApiUrl = ReadUrl("E2E_API_URL", DefaultApiUrl);
        TestUser = Environment.GetEnvironmentVariable("E2E_TEST_USER");
        TestPassword = Environment.GetEnvironmentVariable("E2E_TEST_PASSWORD");
        StorageStatePath = Environment.GetEnvironmentVariable("E2E_STORAGE_STATE");
    }

    /// <summary>Base URL of the running Blazor UI host.</summary>
    public string UiUrl { get; }

    /// <summary>Base URL of the running API host.</summary>
    public string ApiUrl { get; }

    /// <summary>Optional test-only account used to exercise the sign-in form.</summary>
    public string? TestUser { get; }

    /// <summary>Optional test-only password used to exercise the sign-in form.</summary>
    public string? TestPassword { get; }

    /// <summary>Optional Playwright storage-state file for a pre-authenticated session.</summary>
    public string? StorageStatePath { get; }

    public bool HasCredentials =>
        !string.IsNullOrWhiteSpace(TestUser) && !string.IsNullOrWhiteSpace(TestPassword);

    /// <summary>
    /// Launches a fresh headless Chromium browser/context/page. Callers dispose the
    /// returned session with <c>await using</c>.
    /// </summary>
    public async Task<E2EBrowserSession> OpenSessionAsync()
    {
        var playwright = await Playwright.CreateAsync();
        try
        {
            var browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
            {
                Headless = true
            });

            var contextOptions = new BrowserNewContextOptions { BaseURL = UiUrl };
            if (!string.IsNullOrWhiteSpace(StorageStatePath) && File.Exists(StorageStatePath))
            {
                contextOptions.StorageState = StorageStatePath;
            }

            var context = await browser.NewContextAsync(contextOptions);
            var page = await context.NewPageAsync();
            return new E2EBrowserSession(playwright, browser, context, page);
        }
        catch
        {
            playwright.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Returns a Playwright API request context pointed at the API host. Used to verify
    /// server-side API traffic that a browser-level response listener cannot observe.
    /// </summary>
    public Task<IAPIRequestContext> CreateApiContextAsync(E2EBrowserSession session) =>
        session.Playwright.APIRequest.NewContextAsync(new APIRequestNewContextOptions
        {
            BaseURL = ApiUrl
        });

    /// <summary>
    /// Navigates to the login page and submits the form only when test credentials are
    /// configured. With a supplied storage-state file the session is already signed in.
    /// </summary>
    public async Task SignInAsync(IPage page)
    {
        if (!string.IsNullOrWhiteSpace(StorageStatePath) && File.Exists(StorageStatePath))
        {
            return;
        }

        if (!HasCredentials)
        {
            throw new InvalidOperationException(
                "E2E authentication requires either E2E_TEST_USER/E2E_TEST_PASSWORD " +
                "or a Playwright storage-state file in E2E_STORAGE_STATE.");
        }

        await page.GotoAsync("/login");
        await SubmitLoginAsync(page);
    }

    /// <summary>
    /// Submits the already-rendered login form. Never uses hard-coded credentials.
    /// </summary>
    public async Task SubmitLoginAsync(IPage page)
    {
        if (!HasCredentials)
        {
            // Intentionally no submission: the login smoke test still verifies the form.
            return;
        }

        await page.GetByLabel("Username or Email").FillAsync(TestUser!);
        await page.GetByLabel("Password").FillAsync(TestPassword!);
        await page.GetByRole(AriaRole.Button, new() { Name = "Log In" }).ClickAsync();

        // The app navigates away from /login on success (forceLoad to "/"). Wait for
        // that navigation; a failed login leaves us on /login and this times out.
        await page.WaitForURLAsync(
            url => !(Uri.TryCreate(url, UriKind.Absolute, out var uri)
                ? uri.AbsolutePath.TrimEnd('/').EndsWith("/login", StringComparison.OrdinalIgnoreCase)
                : url.Contains("/login", StringComparison.OrdinalIgnoreCase)),
            new PageWaitForURLOptions { Timeout = 20_000 });
    }

    /// <summary>
    /// Waits for the Blazor circuit (and its splash screen) to finish starting.
    /// </summary>
    public static async Task WaitForAppReadyAsync(IPage page)
    {
        await Expect(page.Locator("#fmc-preloader"))
            .ToBeHiddenAsync(new LocatorAssertionsToBeHiddenOptions { Timeout = 30_000 });
    }

    private static string ReadUrl(string variable, string fallback)
    {
        var value = Environment.GetEnvironmentVariable(variable);
        return string.IsNullOrWhiteSpace(value) ? fallback : value.TrimEnd('/');
    }
}

/// <summary>Owns the Playwright objects created for a single test.</summary>
public sealed class E2EBrowserSession : IAsyncDisposable
{
    internal E2EBrowserSession(
        IPlaywright playwright,
        IBrowser browser,
        IBrowserContext context,
        IPage page)
    {
        Playwright = playwright;
        Browser = browser;
        Context = context;
        Page = page;
    }

    public IPlaywright Playwright { get; }
    public IBrowser Browser { get; }
    public IBrowserContext Context { get; }
    public IPage Page { get; }

    public async ValueTask DisposeAsync()
    {
        await Context.CloseAsync();
        await Browser.CloseAsync();
        Playwright.Dispose();
    }
}
