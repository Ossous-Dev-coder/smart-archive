using System.Net;
using System.Net.Http.Json;
using SmartArchive.Models;
using Xunit;

namespace SmartArchive.IntegrationTests;

public sealed class DocumentApiTests(ArchiveApiFactory factory) : IClassFixture<ArchiveApiFactory>
{
    [Fact]
    public async Task UploadThenAsk_RanksBySimilarityAndVerifiesTheSelectedQuote()
    {
        using var client = CreateClient();
        await UploadAsync(client, "travel.txt", "Travel costs are reimbursed.");
        var id = await UploadAsync(client, "leave.txt", "Annual leave is 20 days.");

        var result = await AskAsync(client, "How much leave do I get?");

        Assert.Equal("20 days", result.Answer);
        Assert.Equal(new DocumentChunk(id, 1, "leave.txt", "20 days"), Assert.Single(result.Sources));

        // The answer double always proposes the same quote, even for the unrelated top result.
        var unsupported = await AskAsync(client, "Which travel costs qualify?");
        Assert.Empty(unsupported.Sources);
        Assert.Equal("I couldn't find that information in the uploaded documents.", unsupported.Answer);
    }

    [Fact]
    public async Task Upload_RejectsUnsupportedExtension()
    {
        using var client = CreateClient();
        using var body = new MultipartFormDataContent();
        body.Add(new StringContent("sample"), "file", "sample.docx");

        using var response = await client.PostAsync("/api/documents", body);

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1001)]
    public async Task Ask_RejectsInvalidLength(int length)
    {
        using var client = CreateClient();
        using var response = await client.PostAsJsonAsync("/api/questions", new { question = new string('x', length) });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private HttpClient CreateClient() => factory.CreateClient(new()
    {
        BaseAddress = new Uri("https://localhost"),
        AllowAutoRedirect = false
    });

    private static async Task<Guid> UploadAsync(HttpClient client, string name, string text)
    {
        using var body = new MultipartFormDataContent();
        body.Add(new StringContent(text), "file", name);
        using var response = await client.PostAsync("/api/documents", body);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<UploadResult>();
        Assert.NotNull(result);
        Assert.NotEqual(Guid.Empty, result.DocumentId);
        Assert.Equal(1, result.ChunkCount);
        return result.DocumentId;
    }

    private static async Task<AskQuestionResponse> AskAsync(HttpClient client, string question)
    {
        using var response = await client.PostAsJsonAsync("/api/questions", new { question });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<AskQuestionResponse>();
        Assert.NotNull(result);
        return result;
    }

    private sealed record UploadResult(Guid DocumentId, int ChunkCount);
}
