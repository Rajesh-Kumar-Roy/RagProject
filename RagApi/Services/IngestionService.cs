using Microsoft.Extensions.AI;
using RagApi.Models;
using UglyToad.PdfPig;

namespace RagApi.Services;

public class IngestionService(
    IEmbeddingGenerator<string, Embedding<float>> embedder,
    VectorStoreService store)
{
    /// <summary>
    /// Full upload pipeline: extract → chunk → embed → store.
    /// Returns how many chunks were saved.
    /// </summary>
    public async Task<int> IngestAsync(IFormFile file)
    {
        // 1. Extract plain text from the file
        var text = await ExtractTextAsync(file);

        // 2. Split into overlapping chunks
        var pieces = TextChunker.Split(text);
        if (pieces.Count == 0)
            return 0;

        // 3. Turn every chunk into a vector (one call to Ollama for all chunks)
        var embeddings = await embedder.GenerateAsync(pieces);

        // 4. Pair each chunk with its vector and save to Qdrant
        var chunks = pieces
            .Select((text, i) => new DocumentChunk(text, file.FileName, i))
            .ToList();

        var vectors = embeddings
            .Select(e => e.Vector.ToArray())
            .ToList();

        await store.UpsertAsync(chunks, vectors);

        return chunks.Count;
    }

    /// <summary>
    /// Reads text from .pdf, .txt or .md files.
    /// </summary>
    private static async Task<string> ExtractTextAsync(IFormFile file)
    {
        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();

        // Copy upload into memory (PdfPig needs a seekable stream)
        using var memory = new MemoryStream();
        await file.CopyToAsync(memory);
        memory.Position = 0;

        switch (extension)
        {
            case ".pdf":
                using (var pdf = PdfDocument.Open(memory))
                {
                    var pages = pdf.GetPages().Select(page => page.Text);
                    return string.Join("\n", pages);
                }

            case ".txt":
            case ".md":
                using (var reader = new StreamReader(memory))
                {
                    return await reader.ReadToEndAsync();
                }

            default:
                throw new NotSupportedException(
                    $"File type '{extension}' is not supported. Use .pdf, .txt or .md");
        }
    }
}