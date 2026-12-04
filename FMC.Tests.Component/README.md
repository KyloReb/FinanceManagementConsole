# FMC.Tests.Component

bUnit component tests for the real Blazor components (`net10.0`, xUnit 2.9.3, Moq 4.20.72,
bUnit 2.15.2, MudBlazor 9.2.0). This project is intentionally not added to `FMC.slnx`.

Run from the repository root:

```
dotnet test FMC.Tests.Component/FMC.Tests.Component.csproj -c Release --verbosity minimal
```

## Documented deviations / blockers

1. **RendererInfo is not a static property in .NET 10.** In .NET 10,
   `Microsoft.AspNetCore.Components.RendererInfo` is an instance object exposed through the
   protected `ComponentBase.RendererInfo` property and supplied by the renderer; its
   `IsInteractive` property has a non-public setter and is an *instance* member. A reflection
   toggle on a static property is therefore impossible. The supported equivalent is
   `BunitContext.SetRendererInfo(new RendererInfo("Server", true))` for interactive tests and
   `new RendererInfo("Static", false)` for prerender-safety tests. This must be called after all
   service registrations, because bUnit freezes its service provider on first resolution. The
   prerender tests still live in a `[CollectionDefinition(DisableParallelization = true)]`
   collection.
2. **`WorkflowAlertPanel` has no `OnAlertsChanged` parameter.** It only exposes `Loading` and
   `IsCeo`; the parent-facing notification is owned by `MainLayout`. The no-alerts test therefore
   asserts the observable equivalent (no alert surface / rows rendered) instead of a callback
   that does not exist.
3. **API service methods are non-virtual.** `ApiFinanceService.GetRecentTransactionsAsync` and
   `OrganizationApiService` methods are concrete, so a Moq-backed `HttpMessageHandler` records
   the actual request URLs and call counts (`api/transactions/recent?count=50`, exactly once).

`bunit` 2.15.2 is the unified bUnit 2.x package (bUnit.Web/Core functionality is included
transitively); it ships a `lib/net10.0` target.
