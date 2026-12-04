using Xunit;
using Xunit.Abstractions;
using Xunit.Sdk;

namespace FMC.Tests.Integration;

/// <summary>
/// Central switch for container-backed integration tests. CI sets RUN_INTEGRATION_TESTS=1
/// to actually start SQL Server via Testcontainers; locally the variable is unset.
/// </summary>
internal static class IntegrationTestEnvironment
{
    public const string VariableName = "RUN_INTEGRATION_TESTS";

    public const string SkipReason =
        "Container-backed integration test. Set RUN_INTEGRATION_TESTS=1 (with Docker available) to run it.";

    public static bool IsEnabled =>
        string.Equals(
            Environment.GetEnvironmentVariable(VariableName),
            "1",
            StringComparison.Ordinal);
}

/// <summary>
/// A Fact that is skipped unless <see cref="IntegrationTestEnvironment.VariableName"/> is 1.
/// It is also tagged with Trait(Category, Integration) so CI can split the suite with
/// --filter "Category!=Integration" / --filter "Category=Integration".
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
[TraitDiscoverer("FMC.Tests.Integration.IntegrationFactTraitDiscoverer", "FMC.Tests.Integration")]
public sealed class IntegrationFactAttribute : FactAttribute, ITraitAttribute
{
    public IntegrationFactAttribute()
    {
        if (!IntegrationTestEnvironment.IsEnabled)
        {
            Skip = IntegrationTestEnvironment.SkipReason;
        }
    }
}

/// <summary>
/// Supplies the Category=Integration trait for <see cref="IntegrationFactAttribute"/>.
/// </summary>
public sealed class IntegrationFactTraitDiscoverer : ITraitDiscoverer
{
    public IEnumerable<KeyValuePair<string, string>> GetTraits(IAttributeInfo traitAttribute)
    {
        yield return new KeyValuePair<string, string>("Category", "Integration");
    }
}
