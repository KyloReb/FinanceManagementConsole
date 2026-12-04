using System.Net;
using System.Text.Json;
using Moq;

namespace FMC.Tests.Api;

/// <summary>
/// The idempotency action filter is registered globally for all controllers.
/// These tests use an anonymous action that needs no database or credentials so
/// the only variable under test is the Idempotency-Key header.
/// </summary>
public sealed class IdempotencyFilterTests : IDisposable
{
    private const string Endpoint = "/api/system/maintenance/block";

    private readonly FmcApiFactory _factory;
    private readonly HttpClient _client;

    public IdempotencyFilterTests()
    {
        _factory = new FmcApiFactory();
        _client = _factory.CreateClient();
    }

    [Fact]
    public async Task DuplicateIdempotencyKey_Returns409Conflict()
    {
        const string key = "contract-test-duplicate-key";

        _factory.Organizations
            .Setup(repository => repository.ExistsTransactionWithIdempotencyKeyAsync(
                It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint);
        request.Headers.TryAddWithoutValidation("Idempotency-Key", key);

        using var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = document.RootElement;

        Assert.False(root.GetProperty("success").GetBoolean());
        Assert.Equal(409, root.GetProperty("error").GetProperty("code").GetInt32());
        Assert.Equal("Duplicate Request", root.GetProperty("error").GetProperty("title").GetString());
        Assert.Contains(key, root.GetProperty("error").GetProperty("detail").GetString());

        _factory.Organizations.Verify(
            repository => repository.ExistsTransactionWithIdempotencyKeyAsync(
                key, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task MissingIdempotencyKey_BypassesFilterEntirely()
    {
        // Configure the repository to report a duplicate: the request must still
        // succeed because no header was supplied.
        _factory.Organizations
            .Setup(repository => repository.ExistsTransactionWithIdempotencyKeyAsync(
                It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        using var response = await _client.PostAsync(Endpoint, content: null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        _factory.Organizations.Verify(
            repository => repository.ExistsTransactionWithIdempotencyKeyAsync(
                It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task NewIdempotencyKey_AllowsRequestThrough()
    {
        _factory.Organizations
            .Setup(repository => repository.ExistsTransactionWithIdempotencyKeyAsync(
                It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint);
        request.Headers.TryAddWithoutValidation("Idempotency-Key", "contract-test-new-key");

        using var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        _factory.Organizations.Verify(
            repository => repository.ExistsTransactionWithIdempotencyKeyAsync(
                It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }
}
