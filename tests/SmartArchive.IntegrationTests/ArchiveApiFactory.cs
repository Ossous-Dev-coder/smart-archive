using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using SmartArchive.Controllers;
using SmartArchive.Models;
using SmartArchive.Services;
using Testcontainers.PostgreSql;
using Xunit;

namespace SmartArchive.IntegrationTests;

public sealed class ArchiveApiFactory : WebApplicationFactory<DocumentsController>, IAsyncLifetime
{
    private readonly PostgreSqlContainer database = new PostgreSqlBuilder("pgvector/pgvector:pg18").Build();

    public async Task InitializeAsync()
    {
        await database.StartAsync();
        await using var connection = new NpgsqlConnection(database.GetConnectionString());
        await connection.OpenAsync();
        var schema = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Schema.sql"));
        await using var command = new NpgsqlCommand(schema, connection);
        await command.ExecuteNonQueryAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("Ollama:EmbeddingModel", "test-embedding");
        builder.ConfigureServices(services =>
        {
            // Never fall back to a developer's database or configured answer provider.
            services.RemoveAll<NpgsqlDataSource>();
            services.AddSingleton(_ => NpgsqlDataSource.Create(database.GetConnectionString()));
            services.RemoveAll<IAnswerModelClient>();
            services.AddSingleton<IAnswerModelClient, TestAnswerClient>();
            services.AddHttpClient<OllamaEmbeddingClient>()
                .ConfigurePrimaryHttpMessageHandler(() => new EmbeddingHandler());
        });
    }

    public override async ValueTask DisposeAsync()
    {
        try
        {
            await base.DisposeAsync();
        }
        finally
        {
            await database.DisposeAsync();
        }
    }

    Task IAsyncLifetime.DisposeAsync() => DisposeAsync().AsTask();

    private sealed class EmbeddingHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var payload = await request.Content!.ReadFromJsonAsync<JsonElement>(cancellationToken);
            var vectors = payload.GetProperty("input").EnumerateArray().Select(input =>
            {
                var vector = new float[768];
                vector[input.GetString()!.Contains("leave", StringComparison.OrdinalIgnoreCase) ? 0 : 1] = 1;
                return vector;
            }).ToArray();

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { embeddings = vectors })
            };
        }
    }

    private sealed class TestAnswerClient : IAnswerModelClient
    {
        public Task<AnswerSelection?> SelectAsync(
            string question, IReadOnlyList<DocumentChunk> chunks, CancellationToken cancellationToken) =>
            Task.FromResult<AnswerSelection?>(new AnswerSelection(1, "20 days"));
    }
}
