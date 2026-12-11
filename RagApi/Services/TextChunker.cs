namespace RagApi.Services;

public static class TextChunker
{
    /// <summary>
    /// Splits text into overlapping chunks of words.
    /// </summary>
    /// <param name="text">The full document text.</param>
    /// <param name="chunkSize">How many words per chunk.</param>
    /// <param name="overlap">How many words each chunk shares with the previous one.</param>
    public static List<string> Split(string text, int chunkSize = 300, int overlap = 50)
    {
        if (overlap >= chunkSize)
            throw new ArgumentException("Overlap must be smaller than chunk size.");

        // Split on any whitespace (spaces, tabs, new lines) and drop empty entries
        var words = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

        var chunks = new List<string>();
        var step = chunkSize - overlap;   // 300 - 50 = move forward 250 words each time

        for (int start = 0; start < words.Length; start += step)
        {
            var chunkWords = words.Skip(start).Take(chunkSize);
            chunks.Add(string.Join(' ', chunkWords));

            // Stop once this chunk reached the end of the document
            if (start + chunkSize >= words.Length)
                break;
        }

        return chunks;
    }
}