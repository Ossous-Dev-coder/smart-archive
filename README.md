# Smart Archive

Smart Archive lets you ask questions about documents you upload. Add a UTF-8 text file or a PDF with selectable text, ask a question, and see the exact passage used to answer it.

## How it works

1. The ASP.NET Core API extracts text and splits it into overlapping chunks. Ollama embeds the chunks, and PostgreSQL with pgvector stores them for similarity search.
2. When you ask a question, the API embeds it with Ollama and retrieves up to five similar chunks from the same embedding model.
3. The configured answer model (Ollama or Groq) proposes a quote. The API checks that the quote appears verbatim in the selected chunk before returning it with the filename and passage number. If there is no verified quote, the app shows a fallback message.

The web interface uses React, TypeScript, and Vite. With Groq configured, the question and retrieved passages are sent to Groq for quote selection.

## Current status

The core upload, indexing, and question-answering workflow is implemented. The web UI shows upload results for the current page session, and indexed passages persist in PostgreSQL.

| Feature | Current limit |
| --- | --- |
| UTF-8 text upload | 64 KiB per file |
| PDF upload | 5 MiB per file and 100,000 extracted characters. PDFs must open without a password and contain selectable text. |
| Questions | 1,000 characters per question |
| Answers | One verified quote with a source, or a fallback message |

Sample documents are in [rag-test-files](rag-test-files), and [smart-archive.http](smart-archive.http) contains example API requests for indexing, answering, and abstaining.

## Run locally

- Use the .NET 10 SDK, Node.js 24, PostgreSQL with pgvector, and Ollama.
- Apply [Data/Schema.sql](Data/Schema.sql) to your database. Set `ConnectionStrings:Docs` and `Ollama:EmbeddingModel` through .NET user secrets or environment variables. The embedding model must return 768-dimensional vectors.
- For the default Ollama answer provider, set `Ollama:AnswerModel`. To use Groq for quote selection, set `Chat:Provider` to `Groq` and configure `Groq:Model` and `GROQ_API_KEY`. Embeddings still use Ollama.
- From the repository root, run `dotnet run --launch-profile https`. In a second terminal, run `npm ci` and `npm run dev` from [Frontend](Frontend). Open the URL printed by Vite.

## Backend tests

Run these commands from the repository root with the .NET 10 SDK or a compatible newer SDK and the .NET 10 runtime.

```powershell
# Unit tests only
dotnet test tests/SmartArchive.Tests

# Entire backend suite, including integration tests
dotnet test smart-archive.slnx
```

Integration tests require a running Docker engine with Linux containers. Testcontainers starts a disposable `pgvector/pgvector:pg18` database and applies [Data/Schema.sql](Data/Schema.sql). The first run may download container images. The in-process API uses deterministic embeddings and answer selections. No development database, Ollama service or Groq key is required.

## Proposed next features

1. **Document library** — list indexed files across sessions and let users delete or re-index them.
2. **Search within selected documents** — let users choose which files can contribute to an answer.
3. **Page-level PDF citations** — retain page numbers during extraction and show them alongside the quoted passage.
4. **Retrieval evaluation** — turn the sample corpus into repeatable checks for correct citations, conflicting passages, and questions that should receive a fallback.
5. **OCR for scanned PDFs** — extract text from image-only pages.
