using Qdrant.Client;
using Qdrant.Client.Grpc;
using RagApi.Models;

namespace RagApi.Services;

public class VectorStoreService(QdrantClient client, IConfiguration config)
{
    private readonly string _collection = config["Qdrant:Collection"]!;
    private readonly ulong _vectorSize = ulong.Parse(config["Qdrant:VectorSize"]!);

    /// <summary>
    /// Creates the collection if it does not exist yet. Called once at startup.
    /// </summary>
    public async Task EnsureCollectionAsync()
    {
        if (await client.CollectionExistsAsync(_collection))
            return;

        await client.CreateCollectionAsync(_collection, new VectorParams
        {
            Size = _vectorSize,          // must match the embedding model (768)
            Distance = Distance.Cosine   // similarity by meaning/direction
        });
    }

    /// <summary>
    /// Saves chunks with their vectors. chunks[i] belongs to vectors[i].
    /// </summary>
    public async Task UpsertAsync(IReadOnlyList<DocumentChunk> chunks, IReadOnlyList<float[]> vectors)
    {
        var points = new List<PointStruct>();

        for (int i = 0; i < chunks.Count; i++)
        {
            points.Add(new PointStruct
            {
                Id = Guid.NewGuid(),        // unique id for each chunk
                Vectors = vectors[i],       // the 768 numbers
                Payload =                   // normal data stored next to the vector
                {
                    ["text"] = chunks[i].Text,
                    ["source"] = chunks[i].Source,
                    ["index"] = (long)chunks[i].Index
                }
            });
        }

        await client.UpsertAsync(_collection, points);
    }

    /// <summary>
    /// Finds the chunks most similar to the given vector.
    /// </summary>
    public async Task<List<SearchHit>> SearchAsync(float[] queryVector, ulong limit = 5)
    {
        var results = await client.SearchAsync(_collection, queryVector, limit: limit);

        return results.Select(r => new SearchHit(
            Text: r.Payload["text"].StringValue,
            Source: r.Payload["source"].StringValue,
            Score: r.Score
        )).ToList();
    }
}