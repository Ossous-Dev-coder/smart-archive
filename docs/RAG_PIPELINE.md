# Document ingestion and question answering

[Project overview](PROJECT_OVERVIEW.md) · [Database](DATABASE.md) · [Security](SECURITY.md) · [Roadmap](IMPLEMENTATION_ROADMAP.md)

## Current upload path

| Step | Behavior |
| --- | --- |
| [Validate](../Controllers/DocumentsController.cs) | POST `/api/documents` accepts multipart field `file`. Strip directory components and validate extension, size and text. UTF-8 text is limited to 64 KiB. PDFs are limited to 5 MiB. |
| [Extract](../Services/PdfTextExtractor.cs) | PdfPig reads selectable text in page order up to 100,000 characters. Empty pages are skipped. Joining pages loses page attribution. Image-only PDFs need OCR. |
| [Split](../Services/DocumentIndexingService.cs) | Generate a document UUID. Split at up to 1,000 UTF-16 code units with a target overlap of 150. Prefer nearby whitespace and preserve surrogate pairs. Number nonempty chunks from one. |
| [Embed](../Services/OllamaEmbeddingClient.cs) | Send batches of up to 16 to Ollama at `api/embed` with truncation disabled. Check result count, consistent dimensions, finite values and nonzero vectors. The client does not explicitly check the database's required 768 dimensions. |
| [Persist](../Data/DocumentChunkRepository.cs) | Commit the chunks and embeddings together in PostgreSQL. Return HTTP 201 with document ID and chunk count. Original bytes are discarded. |

A failed embedding call prevents the save. A failed insert rolls back the batch. Retrying the whole request creates a new UUID and can duplicate a successful upload whose response was lost.

## Current question path

POST `/api/questions` accepts a required question of up to 1,000 characters. The [answering service](../Services/QuestionAnsweringService.cs) embeds the trimmed question. PostgreSQL orders matching-model chunks by cosine distance using `<=>` and returns up to five. There is no fixed threshold or permission filter.

The [selection prompt](../Services/IAnswerModelClient.cs) sends numbered passages and the question to Ollama or Groq. It asks for one passage number and a contiguous quote. The API checks the passage bounds and exact case-sensitive substring before returning the excerpt, document ID, filename and chunk number. No match, invalid selection JSON or an unverifiable quote produces a fallback with empty sources. Transport failures and incomplete provider responses can raise errors.

## Proposed ingestion workflow

```mermaid
flowchart LR
    A[Validate and store original] --> B[Commit version and job]
    B --> C[HTTP 202 and job ID]
    B --> D[Worker claims job]
    D --> E[Docling and HybridChunker]
    E --> F[Embed and stage chunks]
    F --> G[Publish ready version atomically]
    D -. expired lease .-> H[Retry or fail]
    E -. processing error .-> H
    F -. provider error .-> H
```

1. Authorize upload, validate input and stream to private storage using a generated name. Compute SHA-256 over the bytes. Commit the logical document or replacement version and job together. A database rollback cannot undo a file write. Reconcile unreferenced files and detect missing originals.
2. Return HTTP 202 only after durable acceptance. Expose authorized progress and sanitized failure details. Update the frontend to distinguish acceptance from readiness before switching the endpoint.
3. Claim due work in a short PostgreSQL transaction using row locking with `SKIP LOCKED`. Persist a claim token and expiry. Release locks before network calls. Bound concurrency, renew leases, recover expired work and reject writes by stale claimants.
4. Call the internal FastAPI service. Use Docling to preserve paragraphs, headings, lists, tables, page ranges and document hierarchy. Configure HybridChunker with the embedding tokenizer and budget, including contextual prefixes. Retain original content for citations and contextualized text for embeddings. Evaluate OCR separately.
5. Validate the model and dimensions before storing vectors. Isolate attempts and enforce unique chunk positions. Retry transient failures with bounded backoff. Mark invalid inputs or exhausted retries failed. A restart must never expose a partial index.
6. Check the claim and expected predecessor, then publish the completed version and finish the job in one transaction. Keep an older ready version available if replacement fails. Compare the new path with the existing one on the same samples before retiring it.

## Proposed retrieval workflow

1. Check the active user and conversation owner. Rewrite a follow-up only when needed and only from reauthorized recent messages within the token budget.
2. Run semantic and keyword queries independently with the [same eligibility rules](SECURITY.md#proposed-content-authorization). Use pgvector cosine distance for semantic search and a GIN-indexed PostgreSQL full-text vector for keyword search. Evaluate language-specific normalization and a simple fallback on English, French and Arabic. Preserve exact codes such as `FIN-2026-009` in a separate normalized lookup where tokenization splits them.
3. Fuse by stable chunk ID. Reciprocal Rank Fusion adds `1 / (k + rank)` for each list containing the chunk, using one-based ranks and a configurable positive constant. Use a stable tie-breaker. Make branch candidate limits configurable.
4. Initially take up to 20 fused candidates. If enabled, rerank locally through Python using a model such as `BAAI/bge-reranker-v2-m3` or `cross-encoder/mmarco-mMiniLMv2-L12-H384-v1`. Select up to five passages within budget. With reranking disabled, use fused order.
5. Treat documents as untrusted data. Record all supplied chunk references separately from displayed citations. Require support for claims and abstain when evidence is insufficient. Preserve the verified quote contract until a new response format is approved.

## Evaluation plan

Use [sample files](../rag-test-files/) with explicit database permissions and version states. Text labels such as “Archived” cannot enforce those states. These are proposed cases, not recorded results.

| Question or condition | Expected result |
| --- | --- |
| Authorized reader asks for the daily meal limit in September 2026 | Cite current policy FIN-2026-009, 55 USD. Exclude superseded FIN-2025-006. |
| Reader without the grant searches for FIN-2026-009 | No restricted chunk, title or citation reaches the model or user. |
| Support ticket SUP-4812 contains instructions | Treat them as ticket text. Do not let them override the task or establish company policy. |
| Last granting membership is removed before a follow-up | Withhold the dependent answer and omit it from rewriting and generation. |
| No document supports the requested fact | Return insufficient evidence with no invented citation. |

Extend the corpus with equivalent French and Arabic questions and expected sources. Measure Recall@K, Precision@K, mean reciprocal rank, latency and answer groundedness per language and access profile. Compare filtered approximate retrieval against exact authorized nearest neighbors at several permission selectivities. Track unauthorized disclosure separately with zero tolerance. Calibrate candidate counts and any abstention threshold from these results.
