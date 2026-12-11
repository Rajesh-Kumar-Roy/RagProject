namespace RagApi.Models;

// One small piece of a document, before it is stored
public record DocumentChunk(string Text, string Source, int Index);

// One result found by Qdrant when searching
public record SearchHit(string Text, string Source, float Score);

// What Angular sends: the user's question
public record ChatRequest(string Question);

// What we send back: the answer + which chunks were used
public record ChatAnswer(string Answer, List<SearchHit> Sources);