namespace FMC.Tests.Component.TestInfrastructure;

/// <summary>
/// Serializes the prerender tests. bUnit's renderer info is per-context, but keeping these
/// tests non-parallel also protects against any future shared/static render-mode state.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class PrerenderSafetyCollection
{
    public const string Name = "Prerender safety";
}
