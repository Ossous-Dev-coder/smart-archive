using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.Configuration;
using SmartArchive.Services;
using Xunit;

namespace SmartArchive.Tests;

public sealed class OllamaEmbeddingClientTests
{
    [Fact]
    public async Task EmbedAsync_PreservesBatchOrder()
    {
        using var http = CreateHttpClient([[1, 0], [0, 1]]);
        var client = CreateClient(http);

        var vectors = await client.EmbedAsync(["first", "second"], CancellationToken.None);

        Assert.Equal(new float[] { 1, 0 }, vectors[0]);
        Assert.Equal(new float[] { 0, 1 }, vectors[1]);
    }

    [Fact]
    public async Task EmbedAsync_RejectsMissingBatchResult()
    {
        using var http = CreateHttpClient([[1, 0]]);
        var client = CreateClient(http);

        await Assert.ThrowsAsync<InvalidDataException>(() =>
            client.EmbedAsync(["first", "second"], CancellationToken.None));
    }

    [Fact]
    public async Task EmbedAsync_RejectsZeroVector()
    {
        using var http = CreateHttpClient([[0, 0]]);
        var client = CreateClient(http);

        await Assert.ThrowsAsync<InvalidDataException>(() =>
            client.EmbedAsync(["first"], CancellationToken.None));
    }

    private static OllamaEmbeddingClient CreateClient(HttpClient http) =>
        new(http, new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["Ollama:EmbeddingModel"] = "test-model" }).Build());

    private static HttpClient CreateHttpClient(float[][] embeddings) =>
        new(new EmbeddingHandler(embeddings)) { BaseAddress = new Uri("http://ollama.invalid/") };

    private sealed class EmbeddingHandler(float[][] embeddings) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { embeddings })
            });
    }
}
