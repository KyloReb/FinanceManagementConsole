using System.Net;
using System.Text.Json;

namespace FMC.Tests.Api;

/// <summary>
/// Probes are anonymous and must expose the documented JSON contract with a
/// status field and a checks array, regardless of the backing infrastructure.
/// </summary>
public sealed class HealthEndpointTests : IDisposable
{
    private readonly FmcApiFactory _factory;
    private readonly HttpClient _client;

    public HealthEndpointTests()
    {
        _factory = new FmcApiFactory();
        _client = _factory.CreateClient();
    }

    [Fact]
    public async Task Live_Returns200AndHealthyStatus()
    {
        using var response = await _client.GetAsync("/health/live");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = document.RootElement;

        Assert.Equal("Healthy", root.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Array, root.GetProperty("checks").ValueKind);
        Assert.Contains(
            root.GetProperty("checks").EnumerateArray(),
            check => check.GetProperty("name").GetString() == "self"
                     && check.GetProperty("status").GetString() == "Healthy");
    }

    [Fact]
    public async Task Ready_AndHealthAlias_AreMappedAndAgree()
    {
        using var readyResponse = await _client.GetAsync("/health/ready");
        using var aliasResponse = await _client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, readyResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, aliasResponse.StatusCode);

        using var ready = JsonDocument.Parse(await readyResponse.Content.ReadAsStringAsync());
        using var alias = JsonDocument.Parse(await aliasResponse.Content.ReadAsStringAsync());

        Assert.Equal("Healthy", ready.RootElement.GetProperty("status").GetString());
        Assert.Equal(ready.RootElement.GetProperty("status").GetString(),
                     alias.RootElement.GetProperty("status").GetString());
        Assert.Equal(ready.RootElement.GetProperty("checks").GetRawText(),
                     alias.RootElement.GetProperty("checks").GetRawText());
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }
}
