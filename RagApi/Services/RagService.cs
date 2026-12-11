using Microsoft.Extensions.AI;
using RagApi.Models;

namespace RagApi.Services;

public class RagService(
    IChatClient chat,
    IEmbeddingGenerator<string, Embedding<float>> embedder,
    VectorStoreService store)
{
    private const string SystemPrompt = """
        You are a helpful assistant that answers questions about the user's documents.
        Rules:
        - Answer ONLY using the information in the provided context.
        - If the answer is not in the context, reply exactly:
          "I don't know based on the uploaded documents."
        - Cite the context pieces you used, like [1] or [2].
        - Keep answers clear and concise.
        """;

    public async Task<ChatAnswer> AskAsync(string question)
    {
        // ── R: RETRIEVE ─────────────────────────────────────────────
        // Turn the question into a vector (same model as the chunks!)
        var embeddings = await embedder.GenerateAsync([question]);
        var questionVector = embeddings[0].Vector.ToArray();

        // Find the 5 most similar chunks in Qdrant
        var hits = await store.SearchAsync(questionVector, limit: 5);

        if (hits.Count == 0)
        {
            return new ChatAnswer(
                "No documents found. Please upload a document first.",
                hits);
        }

        // ── A: AUGMENT ──────────────────────────────────────────────
        // Build a numbered context block from the retrieved chunks
        var context = string.Join("\n\n---\n\n",
            hits.Select((hit, i) => $"[{i + 1}] (source: {hit.Source})\n{hit.Text}"));

        var messages = new List<ChatMessage>
        {
            new(ChatRole.System, SystemPrompt),
            new(ChatRole.User, $"""
                Context:
                {context}

                Question: {question}
                """)
        };

        // ── G: GENERATE ─────────────────────────────────────────────
        var response = await chat.GetResponseAsync(messages);

        return new ChatAnswer(response.Text, hits);
    }
}