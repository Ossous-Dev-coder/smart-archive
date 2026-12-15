# Smart Archive architecture

[Project overview](PROJECT_OVERVIEW.md) · [Database](DATABASE.md) · [Security](SECURITY.md) · [RAG pipeline](RAG_PIPELINE.md) · [Roadmap](IMPLEMENTATION_ROADMAP.md)

## Current system

Smart Archive has one .NET 10 API project and a separate React 19 client. Use [smart-archive.slnx](../smart-archive.slnx). The older `docs.slnx` references a missing project. The repository has no Docker Compose stack, Python service, backend test project or deployment workflow at the Phase 0 baseline.

```mermaid
flowchart LR
    UI[React and Vite] -->|/api| API[ASP.NET Core controllers]
    API --> Index[DocumentIndexingService]
    API --> Ask[QuestionAnsweringService]
    Index --> Embed[Ollama embeddings]
    Ask --> Embed
    Index --> Repo[DocumentChunkRepository]
    Ask --> Repo
    Repo --> DB[(PostgreSQL with pgvector)]
    Ask --> Answer[IAnswerModelClient]
    Answer --> Local[Ollama]
    Answer -. optional .-> External[Groq]
```

| Entry point                                                  | Responsibility and current boundary                                                                                                                                                                   |
| ------------------------------------------------------------ | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| [Frontend](../Frontend/src/api.ts)                           | Vite proxies requests to the API. React holds the latest answer and session upload list. No account or library state is loaded.                                                                       |
| [POST /api/documents](../Controllers/DocumentsController.cs) | Validates multipart input and extracts text. The indexing service embeds and saves all chunks before HTTP 201.                                                                                        |
| [POST /api/questions](../Controllers/QuestionsController.cs) | Validates and trims the question. The answering service retrieves passages, requests a quote and verifies it before returning a citation.                                                             |
| [Composition root](../Program.cs)                            | Registers singleton Npgsql data source and repository, scoped application services and typed HTTP clients. Configures Problem Details, exception handling, HTTPS redirection and development OpenAPI. |
| [Persistence](../Data/DocumentChunkRepository.cs)            | Parameterized SQL and transactional batch writes. Retrieval filters only by embedding model. Neither endpoint requires an authenticated user.                                                         |

The API reads `ConnectionStrings:Docs`, `Ollama:BaseUrl` and model settings from server configuration. `Chat:Provider` selects Ollama by default or Groq at startup. The existing interface selects quotes. Streaming and query rewriting will require additional capabilities in Phase 6.

## Recommended structure

Keep a single ASP.NET Core deployment. Add feature folders as responsibilities appear. Keep existing controllers and services in place until a change needs a clearer boundary. This avoids moving working code while authentication and database ownership are changing.

```text
smart-archive.slnx
smart-archive.csproj
Program.cs
Controllers/                 HTTP contracts and validation
Services/                    Existing indexing, retrieval and provider clients
Data/                        EF Core context, migrations and specialized SQL
Features/                    Proposed feature folders, introduced incrementally
  Identity/                  Accounts, roles, groups and sessions
  Audit/                     Event recording and restricted audit queries
  Documents/                 Permissions, versions, storage and job processing
  Conversations/             Ownership, history and source references
Frontend/                    React application
tests/                       Proposed xUnit projects
processing/                  Proposed Python FastAPI service from Phase 4
```

The web project sits at the repository root. Exclude nested test sources from its default compile items when adding tests. Check published output for test fixtures, local prompts and Python assets. Register only the API and test projects in the .NET solution.

## Planned boundaries and trade-offs

- **Identity and data.** Use ASP.NET Core Identity with a scoped EF Core context for accounts, memberships and migrations. Keep parameterized Npgsql queries for retrieval where ranking and filtering benefit from explicit SQL. Assign schema changes to one migration history. Use a shared transaction when an operation crosses data access paths. Never inject a scoped context into the singleton repository.
- **Authorization.** Resolve the actor on the server. Keep application policies separate from document grants. Put the same eligibility rules inside each content query so a new search path cannot bypass them. The [security design](SECURITY.md) covers historical answers and revocation.
- **Ingestion.** Run a hosted worker with a fresh dependency injection scope per job. PostgreSQL persists work across restarts. The worker owns version publication and calls an internal Python service for Docling and optional reranking. Give the service only the input it needs. It has no authority to choose accessible documents.
- **AI and retrieval.** Keep provider-specific requests behind clients. Preserve exact quote verification while it serves the current API. Introduce interfaces for genuinely interchangeable providers or test boundaries. Keep embedding compatibility and permission filtering independent of chat provider choice.
- **Operations.** Target one organization per Compose installation, persistent database and file volumes, and preloaded local models. Keep the database, model and processing services private. Test offline startup and inference before claiming offline support. An external provider requires explicit administrator configuration.

## Failure boundaries

A failed upload currently returns no successful result and a failed batch rolls back. In the proposed workflow, HTTP 202 acknowledges durable work. A failed replacement leaves the previous ready version searchable. A provider outage should produce an operational error distinct from a successful search with insufficient evidence. Carry cancellation and correlation IDs through calls. Once a job is accepted, worker lifetime and job state govern cancellation independently of the upload request.

Start with [identity and group management](IMPLEMENTATION_ROADMAP.md#phase-1-implementation-plan). Keep the current collection isolated until document authorization is verified.
