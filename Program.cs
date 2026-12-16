using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SmartArchive.Data;
using SmartArchive.Features.Identity;
using SmartArchive.Services;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.

builder.Services.AddControllers();
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.AddSingleton(services => NpgsqlDataSource.Create(
    services.GetRequiredService<IConfiguration>().GetConnectionString("Docs")
        ?? throw new InvalidOperationException("Configure ConnectionStrings:Docs.")));
builder.Services.AddDbContext<ApplicationDbContext>((services, options) =>
    options.UseNpgsql(services.GetRequiredService<NpgsqlDataSource>()));
builder.Services.AddIdentityCore<ApplicationUser>()
    .AddRoles<IdentityRole<Guid>>()
    .AddEntityFrameworkStores<ApplicationDbContext>();

builder.Services.AddSingleton<DocumentChunkRepository>();
builder.Services.AddScoped<DocumentIndexingService>();
builder.Services.AddScoped<QuestionAnsweringService>();
builder.Services.AddHttpClient<OllamaEmbeddingClient>(ConfigureOllama);
switch ((builder.Configuration["Chat:Provider"] ?? "Ollama").Trim().ToUpperInvariant())
{
    case "OLLAMA":
        builder.Services.AddHttpClient<IAnswerModelClient, OllamaAnswerModelClient>(ConfigureOllama);
        break;
    case "GROQ":
        builder.Services.AddHttpClient<IAnswerModelClient, GroqAnswerModelClient>(client =>
            client.BaseAddress = new Uri("https://api.groq.com/openai/v1/"));
        break;
    default:
        throw new InvalidOperationException("Chat:Provider must be Ollama or Groq.");
}

var app = builder.Build();
app.UseExceptionHandler();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
	app.MapOpenApi();
}

app.UseHttpsRedirection();

app.UseAuthorization();

app.MapControllers();

app.Run();

void ConfigureOllama(HttpClient client)
{
    var address = builder.Configuration["Ollama:BaseUrl"] ?? "http://localhost:11434";
    client.BaseAddress = new Uri(address.TrimEnd('/') + "/");
}
