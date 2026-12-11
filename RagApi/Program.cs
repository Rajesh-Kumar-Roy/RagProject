using Microsoft.Extensions.AI;
using OllamaSharp;
using Qdrant.Client;
using RagApi.Models;
using RagApi.Services;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;

// ── 1. AI models (Ollama) ───────────────────────────────────────────
var ollamaUrl = new Uri(config["Ollama:Url"]!);

// Chat model → writes the answers
IChatClient chatClient =
    new OllamaApiClient(ollamaUrl, config["Ollama:ChatModel"]!);

// Embedding model → turns text into vectors
IEmbeddingGenerator<string, Embedding<float>> embeddingGenerator =
    new OllamaApiClient(ollamaUrl, config["Ollama:EmbeddingModel"]!);

builder.Services.AddChatClient(chatClient);
builder.Services.AddEmbeddingGenerator(embeddingGenerator);

// ── 2. Vector database (Qdrant, gRPC port 6334) ─────────────────────
builder.Services.AddSingleton(new QdrantClient(config["Qdrant:Host"]!));
builder.Services.AddSingleton<VectorStoreService>();

// ── 3. RAG services ─────────────────────────────────────────────────
builder.Services.AddScoped<IngestionService>();
builder.Services.AddScoped<RagService>();

// ── 4. CORS: allow the Angular dev server ───────────────────────────
builder.Services.AddCors(options =>
    options.AddDefaultPolicy(policy =>
        policy.WithOrigins("http://localhost:4200")
              .AllowAnyHeader()
              .AllowAnyMethod()));

var app = builder.Build();

app.UseCors();

// ── 5. Make sure the Qdrant collection exists ───────────────────────
await app.Services.GetRequiredService<VectorStoreService>().EnsureCollectionAsync();

// ── 6. Endpoints ────────────────────────────────────────────────────

// Upload a document → extract, chunk, embed, store
app.MapPost("/api/documents", async (IFormFile file, IngestionService ingestion) =>
{
    try
    {
        var chunkCount = await ingestion.IngestAsync(file);
        return Results.Ok(new { file = file.FileName, chunks = chunkCount });
    }
    catch (NotSupportedException ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
})
.DisableAntiforgery();

// Ask a question → retrieve, augment, generate
app.MapPost("/api/chat", async (ChatRequest request, RagService rag) =>
{
    if (string.IsNullOrWhiteSpace(request.Question))
        return Results.BadRequest(new { error = "Question is required." });

    var answer = await rag.AskAsync(request.Question);
    return Results.Ok(answer);
});

app.Run();