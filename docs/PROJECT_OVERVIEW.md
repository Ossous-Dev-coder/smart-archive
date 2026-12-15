# Smart Archive

Smart Archive lets people ask questions about uploaded documents and check the passage behind each answer. It uses retrieval-augmented generation (RAG) to find relevant text and ask a language model to select a supporting quote.

**Phase 0 status.** The current prototype has one shared collection. Anyone who can reach the API can upload files and ask questions across that collection. Use only non-confidential documents until authentication and document permissions are in place.

## How it works today

1. **Upload a file.** The React interface accepts UTF-8 text files up to 64 KiB and PDFs up to 5 MiB. PDFs must open without a password and contain selectable text. Extraction is limited to 100,000 characters. Scanned pages require OCR, which is currently unavailable.
2. **Index the text.** The ASP.NET Core API splits the text into overlapping passages. Ollama converts them into numerical vectors called embeddings. PostgreSQL stores the passages and their 768-dimensional vectors together using pgvector. The upload request finishes after indexing.
3. **Ask a question.** The API embeds the question, which can contain up to 1,000 characters. It retrieves up to five passages by cosine similarity, considering only passages indexed with the same embedding model.
4. **Check the answer.** The API checks that the model's proposed quote appears verbatim in the selected passage. It returns the quote, filename and passage number, or a fallback with no citation if verification fails. This check confirms the wording. A passage can still be outdated or irrelevant.

### What persists and what leaves the instance

The browser shows uploads from the current page session. Refreshing the page clears that list, but indexed passages remain searchable in PostgreSQL. The application does not retain original files, PDF page numbers or conversation history.

Ollama is the default answer provider and handles all embeddings. If Groq is configured for answers, the API sends the question and retrieved passage text to Groq. The application currently has no enforced local-only mode.

## Planned capabilities

The goal is an open-source, self-hosted knowledge system. Each organization will operate one independent instance on its own infrastructure. Shared hosting across organizations, subscriptions and billing are outside the project scope.

| Area | Intended behavior |
| --- | --- |
| Accounts and access | Administrators manage accounts, roles and groups. Roles govern application actions. Reading a document requires an explicit grant through a current group, including for administrators. |
| Document lifecycle | Store originals locally, track versions and process uploads in recoverable background jobs. Only the active version of a ready document can appear in retrieval. |
| Search | Parse structured documents with Docling, support English, French and Arabic, and combine semantic and keyword search. Filter both searches by permission in PostgreSQL before ranking or optional local reranking. |
| Conversations | Support streaming answers, follow-up questions and traceable citations. Recheck access before showing previous answers or sending history to a model. |
| Deployment and privacy | Deploy with Docker Compose and run offline after downloading the required models. Default to local processing and block external AI calls in local-only mode. External providers require explicit administrator configuration. |
| Accountability | Record access decisions, administrative changes and source references in restricted, append-only audit logs. |

For example, an employee may have access to a company leave policy while only HR can read a confidential case file. Under the planned access rules, the case file must never enter the employee's search results or model context. If an HR member loses access, the application must also withhold earlier answers that could reveal the file's contents.

## Development status

Phase 0 covers analysis, baseline checks and documentation. The next planned milestones are account and group management, followed by document permissions and access checks across the existing endpoints. Existing documents will remain restricted until permissions are explicitly assigned during migration.

The baseline builds, TypeScript check, lint and five frontend tests passed. The tests cover validation and mocked API calls. There is no backend test project yet. The baseline did not verify the full workflow against live PostgreSQL, Ollama or Groq services.

See the [local setup instructions](../README.md#run-locally), [sample documents](../rag-test-files/) and [example API requests](../smart-archive.http) to explore the prototype.
