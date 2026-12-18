<h1 align="center">
  <img src="docs/assets/banner.png" alt="Smart Archive" width="100%">
</h1>

<p align="center">
  <strong>Ask your documents a question. Get the exact words back.</strong><br>
  Smart Archive is a self-hosted search app for PDFs and text files.<br>
  Each answer comes with the filename and passage number so you can check the source.
</p>

<p align="center">
  <a href="#roadmap"><img alt="In development" src="https://img.shields.io/badge/status-in%20development-60EAC1?style=flat-square&labelColor=092137"></a>
  <img alt=".NET 10" src="https://img.shields.io/badge/.NET-10-512BD4?style=flat-square&logo=dotnet&logoColor=white&labelColor=092137">
  <img alt="React and TypeScript" src="https://img.shields.io/badge/React-TypeScript-3178C6?style=flat-square&logo=react&labelColor=092137">
  <img alt="PostgreSQL with pgvector" src="https://img.shields.io/badge/PostgreSQL-pgvector-336791?style=flat-square&logo=postgresql&logoColor=white&labelColor=092137">
  <img alt="Local AI with Ollama" src="https://img.shields.io/badge/Ollama-local%20AI-087F73?style=flat-square&logo=ollama&logoColor=white&labelColor=092137">
</p>

<p align="center">
  <a href="#features">Features</a> &nbsp;·&nbsp;
  <a href="#quick-start">Quick start</a> &nbsp;·&nbsp;
  <a href="#how-it-works">How it works</a> &nbsp;·&nbsp;
  <a href="#roadmap">Roadmap</a> &nbsp;·&nbsp;
  <a href="#documentation">Documentation</a>
</p>

![Smart Archive showing a 25-day annual leave entitlement and citing passage 1 of the policy update](docs/assets/preview.png)

<details>
<summary><strong>Watch the demo</strong> · Upload a policy, ask a question and see the citation</summary>

![The annual leave policy is indexed, then Smart Archive displays the matching sentence and filename](docs/assets/demo.gif)

</details>

*Both previews show the React app with mocked API responses based on the [sample leave policy](rag-test-files/01-annual-leave-update.txt).*

> [!IMPORTANT]
> **For local development with non-confidential files.** Anyone who can reach the API can upload and search the same collection. Sign-in and document permissions are still in development.

## Features

You remember the handbook said **22 days** of leave. A policy update mentions **25**. Which sentence explains the change?

> Full-time employees receive 25 days of paid annual leave per calendar year. This replaces the 22-day entitlement stated in the original Employee Handbook.
>
> [01-annual-leave-update.txt](rag-test-files/01-annual-leave-update.txt) · Passage 1

Smart Archive lets you search for *vacation* even when the policy calls it *annual leave*. The model picks a quote and the API checks every character against the passage before displaying it.

| Feature | What you can do today |
| --- | --- |
| **Document indexing** | Upload UTF-8 text and PDFs with selectable text. Indexed passages stay in PostgreSQL after you close the browser. |
| **Semantic search** | Ask in your own words. The app searches across documents indexed with the same embedding model. |
| **Source verification** | See one exact quote and its source. If the API can't verify a quote, it says it couldn't find the information. |
| **Local inference** | Run embeddings and quote selection locally with Ollama, or opt into Groq for quote selection. |

<details>
<summary>File limits and citation boundaries</summary>

- **Text** · Up to 64 KiB per UTF-8 `.txt` file.
- **PDF** · Up to 5 MiB and 100,000 extracted characters. Files must open without a password. Image-only scans need OCR first.
- **Questions** · Up to 1,000 characters each.
- **Sources** · Passage numbers refer to indexed chunks. PDF page numbers are unavailable. A matching quote proves the words appear in the file. It can't establish whether a policy is current or resolve conflicting documents.
- **Upload history** · The sidebar lists files uploaded on the current page only.

</details>

## Quick start

You'll need the .NET 10 SDK, Node.js 24, PostgreSQL with pgvector installed, and a running Ollama instance with an embedding model and a chat model. The embedding model must produce **768-dimensional vectors**.

### 1. Prepare the database

Run these commands from the repository root. Replace the placeholders with your local values. Use an existing development database and a PostgreSQL account that can enable the `vector` extension.

```powershell
psql -h localhost -U "<user>" -d "<database>" -v ON_ERROR_STOP=1 -f Data/Schema.sql
```

### 2. Configure the API

Use the model names shown by `ollama list`. The default Ollama address is `http://localhost:11434`.

```powershell
dotnet user-secrets set "ConnectionStrings:Docs" "Host=localhost;Database=<database>;Username=<user>;Password=<password>"
dotnet user-secrets set "Ollama:EmbeddingModel" "<embedding-model>"
dotnet user-secrets set "Ollama:AnswerModel" "<chat-model>"
```

<details>
<summary>Optional · Use Groq for quote selection</summary>

**Groq receives the question and retrieved passages.** Embeddings still run through Ollama. Configure these settings on the API only.

```powershell
dotnet user-secrets set "Groq:Model" "<groq-model>"
dotnet user-secrets set "GROQ_API_KEY" "<api-key>"
dotnet user-secrets set "Chat:Provider" "Groq"
```

To switch back, configure `Ollama:AnswerModel` and run `dotnet user-secrets set "Chat:Provider" "Ollama"`.

</details>

### 3. Start the API and web app

In one terminal, start the API.

```powershell
dotnet run --launch-profile https
```

In a second terminal at the repository root, start the frontend.

```powershell
npm --prefix Frontend ci
npm --prefix Frontend run dev
```

Open the URL printed by Vite. Upload the [sample policy](rag-test-files/01-annual-leave-update.txt), wait for indexing to finish, then ask **“How much annual leave do full-time employees get?”**

For more examples, try the [sample documents](rag-test-files/) or send the [HTTP requests](smart-archive.http) directly to the API.

## How it works

```mermaid
flowchart TD
    File["PDF or text file"] --> Split["Extract text and split into overlapping passages"]
    Split --> Embed["Ollama · embed passages"]
    Embed --> Store[("PostgreSQL + pgvector")]
    Ask["Question"] --> Query["Ollama · embed question"]
    Query --> Search["Cosine search · up to 5 passages"]
    Store --> Search
    Search --> Select["Ollama or Groq · select a quote"]
    Select --> Check{"Exact match in the cited passage?"}
    Check -->|Yes| Answer["Quote + filename + passage number"]
    Check -->|No| Fallback["No verified answer"]
    classDef local fill:#092137,stroke:#25ba9d,color:#ffffff
    classDef result fill:#c8faea,stroke:#087f73,color:#092137
    class Embed,Store,Query,Search local
    class Answer result
```

The ASP.NET Core API finishes indexing before it confirms an upload. At question time, pgvector ranks passages by cosine similarity. The API checks the selected passage number and quote before returning a citation. If retrieval finds nothing, it skips the model and returns the fallback immediately.

<details>
<summary><strong>Run the tests</strong></summary>

Run these from the repository root with the .NET 10 runtime and a compatible SDK. Install frontend dependencies before running the client tests.

```powershell
# Backend unit tests
dotnet test tests/SmartArchive.Tests

# Backend unit and integration tests
dotnet test smart-archive.slnx

# Frontend tests
npm --prefix Frontend test
```

Integration tests require Docker running Linux containers. Testcontainers starts a disposable `pgvector/pgvector:pg18` database and applies [Schema.sql](Data/Schema.sql). The first run may download images. The test API uses deterministic embeddings and quote selection, so it needs no development database, Ollama service or Groq key.

</details>

## Roadmap

- [x] Index text and PDF documents with local embeddings
- [x] Search by meaning and verify quoted passages
- [x] Support Ollama and optional Groq quote selection
- [ ] Complete sign-in, group management and audit logging
- [ ] Restrict document access by group
- [ ] Store originals and process uploads in the background
- [ ] Preserve document structure and evaluate OCR for scans
- [ ] Combine keyword and vector search
- [ ] Support follow-up questions with source citations

See the [implementation roadmap](docs/IMPLEMENTATION_ROADMAP.md) for proposed phases, open decisions and acceptance criteria.

## Documentation

| Guide | What you'll find |
| --- | --- |
| [Project overview](docs/PROJECT_OVERVIEW.md) | Use cases, scope and project goals |
| [Architecture](docs/ARCHITECTURE.md) | Service boundaries and proposed architecture |
| [Retrieval pipeline](docs/RAG_PIPELINE.md) | Parsing, embeddings, ranking and citations |
| [Database](docs/DATABASE.md) | Storage, vector dimensions and migration plans |
| [Security](docs/SECURITY.md) | Current risks and planned access controls |

<p align="center"><a href="#quick-start">Run Smart Archive locally ↑</a></p>
