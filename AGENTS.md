# Smart Archive development instructions

## Scope and approval

- Treat questions, explanations, opinions and reviews as read-only. For a planning request, provide the plan and wait for explicit implementation approval. Ask before editing if intent is unclear.
- Work on the approved task only. Briefly explain complex changes before implementing them. Stop at agreed review points and wait for approval before continuing.
- During Phase 0, inspect the repository, run existing checks and write documentation. Leave application code, tests, configuration and the database unchanged. Submit each documentation file for review separately. Stop after Phase 0 for review.
- Check the working tree before editing. Preserve existing work and relevant instructions. Never delete or overwrite user work, commit, push, switch branches or perform destructive Git operations without explicit authorization.

## Current implementation

- Use `smart-archive.slnx` and `smart-archive.csproj` for the .NET 10 API. The legacy `docs.slnx` references a missing project.
- Start with `Program.cs` for dependency injection and provider selection. Follow requests from `Controllers/` through `Services/` to `Data/DocumentChunkRepository.cs`. The PostgreSQL schema is in `Data/Schema.sql`.
- Uploads use UTF-8 text or PdfPig extraction, overlapping character chunks, Ollama embeddings and transactional Npgsql inserts. The request completes after indexing.
- Questions use pgvector cosine search over up to five chunks from the same embedding model. Ollama or Groq selects a quote. The API verifies the quote against its source or returns a fallback.
- The React and TypeScript client lives in `Frontend/`. Vite proxies `/api` requests. See `README.md` for local setup.
- Both endpoints currently share one collection without authentication or document permissions. Groq receives questions and retrieved text when configured. Use non-confidential fixtures for development.

## Engineering practices

- Inspect the relevant code, dependencies and data flow first. Verify API behavior before relying on it. Reuse existing patterns and make the smallest focused change that preserves compatibility.
- Keep controllers thin and business logic in focused services. Use dependency injection, asynchronous I/O, cancellation tokens, structured logging, centralized error handling and strongly typed configuration where appropriate.
- Use descriptive names, shallow control flow and comments that explain non-obvious decisions. Handle failures explicitly. Avoid duplicated logic, speculative abstractions, premature optimization and unrelated refactoring.
- Add files, dependencies or architectural layers only for a clear need. Change configuration, environment files, schemas and public interfaces only when required by the approved task.
- Keep documentation synchronized with implementation. Clearly distinguish verified behavior from proposals. Explain any necessary deviations from the target design.

## Target architecture and safeguards

Apply these requirements as the relevant phases are approved. Include security controls, audit events and tests in each phase.

- Keep the application single-tenant and self-hosted. Default to local storage, parsing, embeddings and Ollama inference. Require explicit administrator configuration for external AI providers and block external AI requests in local-only mode.
- Evolve the ASP.NET Core backend as a modular monolith. Use ASP.NET Core Identity and EF Core with PostgreSQL and pgvector. Reserve the Python FastAPI service for Docling processing and optional reranking. Justify any additional infrastructure.
- Use secure cookies and CSRF protection. Resolve the authenticated user and current permissions on the server. Roles grant application capabilities. Administrative roles alone never grant access to document content.
- Deny document access by default. For each retrieval branch, restrict the database query to ready documents, active versions and an explicit Read grant to one of the user's current groups. Apply this before ranking or sending content to a model.
- Enforce document permissions on previews, downloads, citations and cached results. Verify conversation ownership and recheck source access before returning historical answers or reusing history. Revocation must take effect without re-embedding.
- Treat retrieved text as untrusted data. Keep authorization outside the model. Require supporting sources and acknowledge insufficient evidence. Never hardcode secrets, expose provider keys to the client or log credentials or unnecessary document content.
- Preserve the existing ingestion path until its replacement is tested. Use persistent PostgreSQL jobs and a background worker for asynchronous processing. Keep partial results out of retrieval.
- Plan safe migrations. Preserve embedding model identity and vector dimensions, and evaluate immutable versions for historical citations. Restrict existing documents until permissions are explicitly assigned. Never silently reset data or grant blanket access during migration.

## Verification and reporting

Add or update relevant tests for approved implementation changes. Use real PostgreSQL with pgvector for database-dependent integration tests. Run the applicable checks from the repository root. In environments using RTK, prefix shell commands with `rtk proxy`.

```powershell
dotnet build smart-archive.slnx
dotnet test smart-archive.slnx --no-build
npm --prefix Frontend run lint
npm --prefix Frontend run typecheck
npm --prefix Frontend test
npm --prefix Frontend run build
```

Check the number of tests executed. At the Phase 0 baseline the solution has no backend test project. The frontend tests cover validation and mocked API calls. The sample requests in `smart-archive.http` and documents in `rag-test-files/` support manual checks.

Report changes, checks actually run, failures and remaining risks concisely. Do not claim live integration coverage from a successful build or mocked tests. Leave unrelated failures untouched.
