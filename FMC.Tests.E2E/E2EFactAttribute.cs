namespace FMC.Tests.E2E;

/// <summary>
/// A <see cref="FactAttribute"/> for smoke tests that drive a running UI with Playwright.
/// Tests are skipped unless the operator explicitly opts in with <c>RUN_E2E_TESTS=1</c>,
/// so a plain <c>dotnet test</c> never needs browsers or running hosts.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class E2EFactAttribute : FactAttribute
{
    public const string EnableVariable = "RUN_E2E_TESTS";

    public E2EFactAttribute()
    {
        var enabled = Environment.GetEnvironmentVariable(EnableVariable);
        if (!string.Equals(enabled?.Trim(), "1", StringComparison.Ordinal))
        {
            Skip =
                $"E2E tests are disabled. Set {EnableVariable}=1 and start the UI/API hosts " +
                "(plus install Playwright browsers) to run these smoke tests.";
        }
    }
}
