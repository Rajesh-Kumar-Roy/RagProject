# RAG Project — .NET 10 API + Angular 22 + Ollama + Qdrant

A fully **local** Retrieval-Augmented Generation (RAG) app. You upload documents (PDF, TXT, MD), then ask questions and get answers grounded in those documents, with the source chunks shown.

No cloud, no API keys: the AI models run on your machine through Ollama.

---

## Table of contents

1. [What is RAG?](#1-what-is-rag)
2. [Architecture](#2-architecture)
3. [Project structure](#3-project-structure)
4. [Prerequisites](#4-prerequisites)
5. [Installation and first run](#5-installation-and-first-run)
6. [Daily start-up checklist](#6-daily-start-up-checklist)
7. [How it works: upload flow](#7-how-it-works-upload-flow-ingestion)
8. [How it works: question flow](#8-how-it-works-question-flow-rag)
9. [API reference](#9-api-reference)
10. [Angular client](#10-angular-client)
11. [Configuration](#11-configuration)
12. [Important concepts](#12-important-concepts)
13. [Troubleshooting](#13-troubleshooting)
14. [Known limitations and ideas for improvement](#14-known-limitations-and-ideas-for-improvement)

---

## 1. What is RAG?

An LLM only knows what it was trained on. It knows nothing about *your* documents. RAG fixes this in three steps:

| Step | Name | What happens |
|------|------|--------------|
| **R** | Retrieve | Find the document pieces most related to the question (vector search). |
| **A** | Augment | Paste those pieces into the prompt as "context". |
| **G** | Generate | The LLM answers using only that context. |

This reduces hallucination and lets the model answer from private data without retraining.

---

## 2. Architecture

```
┌────────────────┐   HTTP/JSON    ┌──────────────────────────┐
│ Angular client │ ─────────────► │  .NET 10 Minimal API     │
│ localhost:4200 │ ◄───────────── │  localhost:5000          │
└────────────────┘                └───────┬──────────┬───────┘
                                          │          │
                         embeddings/chat  │          │ gRPC (6334)
                                          ▼          ▼
                                  ┌────────────┐ ┌───────────┐
                                  │   Ollama   │ │  Qdrant   │
                                  │ :11434     │ │ vector DB │
                                  │ llama3.2   │ │ :6333/6334│
                                  │ nomic-embed│ └───────────┘
                                  └────────────┘
```

| Component | Role |
|-----------|------|
| **Angular 22** | UI: file upload + chat window. |
| **.NET 10 API** | Orchestrates the whole pipeline. |
| **Ollama** | Runs local models: `nomic-embed-text` (text to vector) and `llama3.2` (writes answers). |
| **Qdrant** | Vector database: stores chunk vectors and finds the nearest ones. |
| **PdfPig** | Extracts text from PDFs. |
| **Microsoft.Extensions.AI** | Provider-neutral interfaces (`IChatClient`, `IEmbeddingGenerator`) so models can be swapped. |

---

## 3. Project structure

```
RAGProjects/
├── RagProject.slnx                 Solution file
├── RagApi/                         .NET backend
│   ├── Program.cs                  DI setup, CORS, endpoints
│   ├── appsettings.json            Model names, Qdrant settings
│   ├── RagApi.http                 Sample requests for testing
│   ├── Models/RagModels.cs         DTO records
│   └── Services/
│       ├── IngestionService.cs     Upload pipeline: extract, chunk, embed, store
│       ├── TextChunker.cs          Word-based chunking with overlap
│       ├── VectorStoreService.cs   Qdrant: create collection, upsert, search
│       └── RagService.cs           Question pipeline: retrieve, augment, generate
└── rag-client/                     Angular frontend
    └── src/app/
        ├── app.ts / app.html / app.css   Chat UI component (signals)
        ├── rag-api.ts                    HTTP service that calls the API
        └── app.config.ts                 provideHttpClient(), router
```

---

## 4. Prerequisites

Install these once:

| Tool | Version | Download |
|------|---------|----------|
| .NET SDK | 10 | https://dotnet.microsoft.com/download |
| Node.js | current LTS (npm 11) | https://nodejs.org |
| Angular CLI | 22 | `npm i -g @angular/cli` |
| Ollama | latest | https://ollama.com/download |
| Docker Desktop | latest | https://www.docker.com/products/docker-desktop (to run Qdrant) |

---

## 5. Installation and first run

### Step 1: Pull the Ollama models (one time)

```bash
ollama pull llama3.2           # chat model (about 2 GB)
ollama pull nomic-embed-text   # embedding model (768 dimensions)
```

Check that Ollama is running: open http://localhost:11434. It should say "Ollama is running".

### Step 2: Start Qdrant (Docker)

```bash
docker run -d --name qdrant \
  -p 6333:6333 -p 6334:6334 \
  -v qdrant_storage:/qdrant/storage \
  qdrant/qdrant
```

- `6333` is the REST API and dashboard: http://localhost:6333/dashboard
- `6334` is gRPC, which the .NET client uses
- The `-v` volume keeps your vectors after the container restarts

Next time: `docker start qdrant`

### Step 3: Run the API

```bash
cd RagApi
dotnet restore
dotnet run --launch-profile http
```

The API listens on **http://localhost:5000**. On start-up it creates the Qdrant collection `documents` if it doesn't exist. If Qdrant isn't running, the API crashes at start-up.

### Step 4: Run the Angular client

```bash
cd rag-client
npm install
npm start          # = ng serve
```

Open **http://localhost:4200**.

### Step 5: Try it

1. Click the upload button and choose a `.pdf`, `.txt` or `.md` file.
2. Wait for "indexed into N chunk(s)".
3. Ask a question about the document.
4. The answer appears with its source chunks.

---

## 6. Daily start-up checklist

```
1. Ollama running         (tray icon, or: ollama serve)
2. docker start qdrant
3. cd RagApi      && dotnet run --launch-profile http
4. cd rag-client  && npm start
5. Open http://localhost:4200
```

---

## 7. How it works: upload flow (ingestion)

`POST /api/documents` runs `IngestionService.IngestAsync`:

```
file ─► extract text ─► chunk ─► embed ─► store in Qdrant
```

1. **Extract**: `.pdf` uses PdfPig (all pages joined). `.txt` and `.md` are read as text. Other types throw `NotSupportedException` and return HTTP 400.
2. **Chunk**: `TextChunker.Split` cuts the text into pieces of **300 words** with **50 words overlap**. The window moves forward 250 words each time.
3. **Embed**: all chunks are sent to Ollama (`nomic-embed-text`) in one call. Each chunk becomes a **768-number vector**.
4. **Store**: `VectorStoreService.UpsertAsync` saves each chunk to Qdrant as a *point*:
   - `Id`: new GUID
   - `Vector`: the 768 floats
   - `Payload`: `{ text, source (file name), index (chunk number) }`

---

## 8. How it works: question flow (RAG)

`POST /api/chat` runs `RagService.AskAsync`:

```
question ─► embed ─► Qdrant top-5 search ─► build prompt ─► LLM ─► answer + sources
```

1. **Retrieve**: the question is embedded with the **same model** as the chunks. Qdrant returns the 5 closest chunks by cosine similarity.
2. **Augment**: the chunks are formatted as a numbered context block:
   ```
   [1] (source: report.pdf)
   ...chunk text...
   ---
   [2] (source: report.pdf)
   ...
   ```
3. **Generate**: a system prompt and the context + question go to `llama3.2`. The system prompt tells the model to:
   - answer **only** from the context,
   - reply `"I don't know based on the uploaded documents."` if the answer isn't there,
   - cite sources as `[1]`, `[2]`.
4. The API returns `{ answer, sources[] }`. Each source has its `text`, `source` file and similarity `score`.

If the collection is empty, it returns "No documents found. Please upload a document first."

---

## 9. API reference

Base URL: `http://localhost:5000`

### `POST /api/documents`

Upload and index a document.

- Content-Type: `multipart/form-data`
- Field name: **`file`** (must match the C# parameter name `IFormFile file`)

Response `200`:
```json
{ "file": "report.pdf", "chunks": 12 }
```
Response `400` (unsupported type):
```json
{ "error": "File type '.docx' is not supported. Use .pdf, .txt or .md" }
```

### `POST /api/chat`

Ask a question.

Request:
```json
{ "question": "What is the refund policy?" }
```
Response `200`:
```json
{
  "answer": "Refunds are accepted within 30 days [1].",
  "sources": [
    { "text": "...chunk text...", "source": "policy.pdf", "score": 0.82 }
  ]
}
```
Response `400` if `question` is empty.

You can test both endpoints from [RagApi/RagApi.http](RagApi/RagApi.http) in Visual Studio or VS Code.

---

## 10. Angular client

- **Standalone components + signals**: `question`, `messages`, `loading`, `uploading` and `uploadStatus` are `signal()`s. The template re-renders when they change.
- **[rag-api.ts](rag-client/src/app/rag-api.ts)**: an injectable service with `upload(file)` (FormData) and `ask(question)`. The base URL is hard-coded to `http://localhost:5000/api`.
- **[app.config.ts](rag-client/src/app/app.config.ts)**: registers `provideHttpClient()`. Without it, `HttpClient` injection fails.
- The TypeScript interfaces (`SearchHit`, `ChatAnswer`, `UploadResult`) mirror the C# records. If you change one side, change the other.

Useful commands:
```bash
npm start        # dev server on :4200
npm run build    # production build into dist/
npm test         # unit tests (Vitest)
```

---

## 11. Configuration

[RagApi/appsettings.json](RagApi/appsettings.json):

| Key | Default | Meaning |
|-----|---------|---------|
| `Ollama:Url` | `http://localhost:11434` | Ollama server |
| `Ollama:ChatModel` | `llama3.2` | Model that writes answers |
| `Ollama:EmbeddingModel` | `nomic-embed-text` | Model that creates vectors |
| `Qdrant:Host` | `localhost` | Qdrant host (gRPC port 6334 is the client default) |
| `Qdrant:Collection` | `documents` | Collection name |
| `Qdrant:VectorSize` | `768` | **Must equal the embedding model's output size** |

Other places to change:
- CORS origin `http://localhost:4200`: [Program.cs](RagApi/Program.cs)
- API URL for the client: [rag-api.ts](rag-client/src/app/rag-api.ts)
- Chunk size and overlap: defaults in [TextChunker.cs](RagApi/Services/TextChunker.cs)
- Number of retrieved chunks (`limit: 5`): [RagService.cs](RagApi/Services/RagService.cs)

---

## 12. Important concepts

**Embeddings.** A model converts text to a list of numbers (a vector) so that text with similar *meaning* gets similar vectors. "car" and "automobile" end up close together.

**Vector database.** Qdrant stores vectors and quickly finds the nearest ones to a query vector. A normal database can't do meaning-based search.

**Cosine similarity.** The distance metric used (`Distance.Cosine`). It compares the *direction* of two vectors. Scores closer to 1 mean more similar.

**Chunking.** Whole documents are too big to embed or put in a prompt, so they are split into pieces. Chunk size is a trade-off:
- too small: loses context
- too large: vague embeddings and wasted prompt space

**Overlap.** Each chunk repeats the last 50 words of the previous one, so a sentence cut at a boundary still appears whole in one chunk.

**Same embedding model for upload and query.** Vectors from different models are not comparable. If you change `EmbeddingModel`, you must **delete the collection and re-upload** all documents.

**Vector size must match.** `nomic-embed-text` gives 768 dimensions. A model with a different size needs a matching `Qdrant:VectorSize` and a new collection.

**Grounding via the system prompt.** The "answer only from the context" rule is what makes it RAG instead of free chat. Edit `SystemPrompt` in [RagService.cs](RagApi/Services/RagService.cs) to change behaviour.

**Microsoft.Extensions.AI abstractions.** The code depends on `IChatClient` and `IEmbeddingGenerator`, not on Ollama directly. To use OpenAI or Azure OpenAI, change only the registration in `Program.cs`.

**Payload.** Qdrant stores normal metadata (text, source, index) next to each vector. That's how the original text comes back with search results.

---

## 13. Troubleshooting

| Problem | Likely cause and fix |
|---------|----------------------|
| API crashes on start-up with a gRPC or connection error | Qdrant isn't running: `docker start qdrant`. |
| `model not found` error | Run `ollama pull llama3.2` and `ollama pull nomic-embed-text`. |
| Browser shows a CORS error | The client must run on `http://localhost:4200`, or update the CORS origin in `Program.cs`. |
| Client can't reach the API | Check the API is on port 5000 and matches `baseUrl` in `rag-api.ts`. |
| Vector dimension error from Qdrant | `Qdrant:VectorSize` doesn't match the embedding model. Delete the collection and restart. |
| Upload says "0 chunks" | The PDF is probably scanned images with no text layer. PdfPig can't OCR. |
| First answer is very slow | Ollama is loading the model into memory. Later calls are faster. CPU-only machines are slow. |
| Answers are poor or irrelevant | Try a bigger chat model, tune chunk size, or raise the retrieval `limit`. |
| Reset all data | Delete the `documents` collection in the Qdrant dashboard (http://localhost:6333/dashboard) and restart the API. |

---

## 14. Known limitations and ideas for improvement

Current limitations:
- Re-uploading the same file **creates duplicate chunks** (random GUID ids).
- No way to list or delete documents.
- No chat memory: each question is independent.
- Answers are returned whole, not streamed.
- No authentication.
- Chunking is by word count, not by sentence or section.
- No similarity-score threshold: the top 5 are always used, even if irrelevant.

Possible next steps:
- Delete old chunks by `source` before re-ingesting.
- Stream answers with `GetStreamingResponseAsync` and show them as they arrive.
- Add a `/api/documents` GET and DELETE.
- Filter out hits below a minimum score.
- Pass the chat history into the prompt for follow-up questions.
- Support `.docx` files.
- Move the API URL into Angular environment config.
- Run everything in `docker compose` (API, Qdrant, Ollama).
